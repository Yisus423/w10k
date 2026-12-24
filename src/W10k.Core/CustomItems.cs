using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using W10k.Segments;

namespace W10k;

/// <summary>What a synchronous custom item returns (S22): text and optional color strings.</summary>
public sealed class CustomItemResult
{
    public string? Text { get; set; }
    public string? Foreground { get; set; }
    public string? Background { get; set; }

    public CustomItemResult() { }

    public CustomItemResult(string? text, string? foreground = null, string? background = null)
    {
        Text = text;
        Foreground = foreground;
        Background = background;
    }
}

/// <summary>Git facts exposed to custom items as `$Context.Git` (S22); null outside a repo.</summary>
public sealed class CustomItemGit
{
    public string Branch { get; init; } = "";
    public int Ahead { get; init; }
    public int Behind { get; init; }
    public int Staged { get; init; }
    public int Unstaged { get; init; }
    public int Untracked { get; init; }
    public int Conflicted { get; init; }
    public string RepoState { get; init; } = "";
}

/// <summary>Context passed to `w10k_item_<name>` functions (S22).</summary>
public sealed class CustomItemContext
{
    public string Cwd { get; init; } = "";
    public bool Success { get; init; }
    public long DurationMs { get; init; }
    public DateTime Now { get; init; }
    public bool Ascii { get; init; }
    public CustomItemGit? Git { get; init; }
}

/// <summary>
/// Descriptor returned by `w10k_command_<name>` (S23). Evaluated once on import/reload;
/// the engine runs the process in the background and only renders the cached result.
/// </summary>
public sealed class CommandItemDescriptor
{
    public string Command { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string? Pattern { get; set; }
    public string Format { get; set; } = "{value}";
    public string Prefix { get; set; } = "";
    public string Suffix { get; set; } = "";
    public int CacheMs { get; set; } = 30000;
    public int TimeoutMs { get; set; } = 10000;
    public string? Foreground { get; set; }
    public string? Background { get; set; }
}

/// <summary>Observed state of a sync custom item, for w10k doctor/status (S22).</summary>
public sealed record CustomItemDiagnostic(string Name, long LastMs, string? LastError)
{
    public bool Slow => LastMs > 50;
}

/// <summary>Observed state of an async command item, for w10k doctor/status (S23).</summary>
public sealed record CommandItemDiagnostic(string Name, int CachedDirectories, int Pending, string? LastError);

internal static class ItemText
{
    public static bool TryColor(string? raw, out PromptColor color)
    {
        color = default;
        return !string.IsNullOrWhiteSpace(raw) && PromptColor.TryParse(raw, out color, out bool ignored) && !ignored;
    }

    public static string Style(PromptStyle style, string text, string? foreground, string? background)
    {
        bool hasFg = TryColor(foreground, out PromptColor fg);
        bool hasBg = TryColor(background, out PromptColor bg);
        if (!hasFg && !hasBg) return text;
        var sb = new StringBuilder(text.Length + 32);
        if (hasBg) sb.Append(style.Bg(bg));
        if (hasFg) sb.Append(style.Fg(fg));
        sb.Append(text).Append(Ansi.Reset);
        return sb.ToString();
    }
}

/// <summary>
/// Runs async command items (S23): one background refresh per name+directory, a per-cwd
/// formatted cache, TTL refresh, timeout kill, and zero wait while rendering (the cached
/// value only). The first render is empty; the command result shows on the next prompt.
/// </summary>
public sealed class CommandItemManager
{
    private sealed class State
    {
        public required string Name { get; init; }
        public required CommandItemDescriptor Descriptor { get; init; }
        public ConcurrentDictionary<string, Entry> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class Entry
    {
        public string? Value;
        public long NextAttemptTicks;
        public bool InFlight;
        public string? LastError;
    }

    private readonly ConcurrentDictionary<string, State> _items = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _disposed;

    public int CacheEntries
    {
        get
        {
            int n = 0;
            foreach (var state in _items.Values)
                foreach (var entry in state.Entries.Values)
                    if (entry.Value is not null) n++;
            return n;
        }
    }

    public void Register(string name, CommandItemDescriptor descriptor) =>
        _items[name] = new State { Name = name, Descriptor = descriptor };

    public bool Contains(string name) => _items.ContainsKey(name);

    public void Clear() => _items.Clear();

    public string? Render(string name, string cwd, PromptStyle style)
    {
        if (!_items.TryGetValue(name, out State? state)) return null;
        Entry entry = state.Entries.GetOrAdd(cwd, _ => new Entry());
        string? value;
        long now = Environment.TickCount64;
        lock (entry)
        {
            value = entry.Value;
            if (!_disposed && !entry.InFlight && now >= entry.NextAttemptTicks)
            {
                entry.InFlight = true;
                _ = Task.Run(() => Refresh(state, cwd, entry));
            }
        }
        if (string.IsNullOrEmpty(value)) return null;
        return ItemText.Style(style, value, state.Descriptor.Foreground, state.Descriptor.Background);
    }

    private void Refresh(State state, string cwd, Entry entry)
    {
        string? formatted = null;
        string? error = null;
        try
        {
            CommandItemDescriptor d = state.Descriptor;
            if (string.IsNullOrWhiteSpace(d.Command))
            {
                error = "no Command configured";
            }
            else
            {
                var (output, runError) = RunProcess(d.Command, d.Arguments ?? "", d.TimeoutMs, cwd);
                if (runError is not null) error = runError;
                else
                {
                    formatted = FormatOutput(output ?? "", d, out string? fmtError);
                    if (fmtError is not null) error = fmtError;
                }
            }
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
        }

        long now = Environment.TickCount64;
        int cacheMs = Math.Max(0, state.Descriptor.CacheMs);
        lock (entry)
        {
            if (error is null)
            {
                entry.Value = formatted ?? string.Empty;
                entry.LastError = null;
                entry.NextAttemptTicks = now + cacheMs;
            }
            else
            {
                // Timeout/failure keeps the last good value and backs off at least 1 s / one cache window.
                entry.LastError = error;
                entry.NextAttemptTicks = now + Math.Max(1000, cacheMs);
            }
            entry.InFlight = false;
        }
    }

    private static (string? Output, string? Error) RunProcess(string command, string arguments, int timeoutMs, string cwd)
    {
        var psi = new ProcessStartInfo
        {
            FileName = command,
            Arguments = arguments ?? "",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        if (!string.IsNullOrEmpty(cwd) && Directory.Exists(cwd)) psi.WorkingDirectory = cwd;

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start()) return (null, $"could not start '{command}'");
        }
        catch (Exception ex)
        {
            return (null, $"could not start '{command}': {ex.Message}");
        }

        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        int timeout = timeoutMs <= 0 ? 10000 : timeoutMs;
        if (!process.WaitForExit(timeout))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            return (null, $"timed out after {timeout}ms");
        }

        string output = stdout.GetAwaiter().GetResult();
        string errorText = stderr.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
        {
            string detail = errorText.Trim();
            int nl = detail.IndexOfAny(['\r', '\n']);
            if (nl > 0) detail = detail[..nl];
            return (null, $"exit code {process.ExitCode}" + (detail.Length > 0 ? ": " + detail : ""));
        }
        return (output, null);
    }

    /// <summary>
    /// Applies Pattern/Format/Prefix/Suffix to command stdout. Exposed for tests; returns
    /// null with `error` when a Pattern does not match or output is empty.
    /// </summary>
    public static string? FormatOutput(string raw, CommandItemDescriptor d, out string? error)
    {
        error = null;
        string output = (raw ?? string.Empty).Trim();
        string value = output;
        if (!string.IsNullOrEmpty(d.Pattern))
        {
            Match match;
            try { match = Regex.Match(output, d.Pattern, RegexOptions.Multiline); }
            catch (Exception ex) { error = "invalid Pattern: " + ex.Message; return null; }
            if (!match.Success) { error = $"Pattern did not match: {d.Pattern}"; return null; }
            Group named = match.Groups["value"];
            value = named.Success ? named.Value : match.Groups.Count > 1 ? match.Groups[1].Value : match.Value;
        }
        string format = string.IsNullOrEmpty(d.Format) ? "{value}" : d.Format;
        string body = format.Replace("{value}", value, StringComparison.Ordinal);
        string result = (d.Prefix ?? "") + body + (d.Suffix ?? "");
        if (result.Length == 0)
        {
            error = "command produced no output";
            return null;
        }
        return result;
    }

    public IReadOnlyList<CommandItemDiagnostic> GetDiagnostics()
    {
        var list = new List<CommandItemDiagnostic>();
        foreach (State state in _items.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            int cached = 0;
            int pending = 0;
            string? lastError = null;
            foreach (var kv in state.Entries)
            {
                lock (kv.Value)
                {
                    if (kv.Value.Value is not null) cached++;
                    if (kv.Value.InFlight) pending++;
                    if (kv.Value.LastError is not null) lastError = kv.Value.LastError;
                }
            }
            list.Add(new CommandItemDiagnostic(state.Name, cached, pending, lastError));
        }
        return list;
    }

    public void Dispose() => _disposed = true;
}
