using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using W10k.Git;

namespace W10k;

/// <summary>
/// Owns the prompt lifecycle: gitstatusd process, per-directory status cache, and the
/// guarded PSReadLine redraw. Designed so a failed redraw never affects the prompt.
/// </summary>
public sealed class Engine : IDisposable
{
    private readonly string _root;
    private readonly object _gate = new();
    private readonly ConcurrentDictionary<string, CachedStatus> _cache = new(StringComparer.OrdinalIgnoreCase);

    private GitStatusClient? _client;
    private volatile string? _currentDir;

    // Diagnostics (safe to expose: read-only snapshots).
    public string? LastEnsureError { get; private set; }
    public string? LastRefreshError { get; private set; }
    public int CacheCount => _cache.Count;
    public int RefreshAttempts => _refreshAttempts;
    public int RefreshCompleted => _refreshCompleted;
    private int _refreshAttempts;
    private int _refreshCompleted;
    public string LastStep { get; private set; } = "idle";
    private void Step(string s) => LastStep = s + " @" + Environment.TickCount64;
    private bool _clientFailed;
    private int _refreshInFlight;
    private long _generation;
    private bool _disposed;

    private sealed record CachedStatus(GitStatusResponse Response, long Ticks);

    public Engine(string moduleRoot) => _root = moduleRoot;

    /// <summary>Two-line layout is opt-in: PSReadLine flattens a multi-line prompt on InvokePrompt.</summary>
    public bool TwoLine { get; set; }
    public bool Ascii { get; set; }
    public int DurationThresholdMs { get; set; } = 2000;
    public long LastDurationMs { get; set; }

    public static Engine Start(string moduleRoot)
    {
        var engine = new Engine(moduleRoot);
        // Warm the daemon in the background so the first real prompt is already fast.
        _ = Task.Run(engine.EnsureClient);
        return engine;
    }

    private GitStatusClient? EnsureClient()
    {
        Step("ensure-begin");
        lock (_gate)
        {
            Step("ensure-locked");
            if (_client is not null) return _client;
            if (_clientFailed) return null;
            try
            {
                string exe = Path.Combine(_root, "gitstatusd", "usr", "bin", "gitstatusd.exe");
                Step("starting-daemon");
                _client = GitStatusClient.Start(exe);
                Step("daemon-started");
                return _client;
            }
            catch (Exception ex)
            {
                LastEnsureError = ex.GetType().Name + ": " + ex.Message;
                Debug.WriteLine($"w10k: gitstatusd unavailable: {ex.Message}");
                _clientFailed = true;
                return null;
            }
        }
    }

    /// <summary>Warms the cache for the directory PowerShell currently sits in.</summary>
    public void WarmUp(string directory)
    {
        _currentDir = directory;
        Refresh(directory);
    }

    public string Render(bool success, string? directory = null)
    {
        string cwd = string.IsNullOrEmpty(directory) ? Environment.CurrentDirectory : directory;
        _currentDir = cwd;
        GitStatusResponse? git = null;
        if (_cache.TryGetValue(cwd, out var cached)) git = cached.Response;

        var sb = new System.Text.StringBuilder(192);
        sb.Append(Ansi.Fg(0x5f, 0xaf, 0xff)).Append(ShortenPath(cwd)).Append(Ansi.Reset);

        if (git is { HasRepo: true }) AppendGit(sb, git);

        if (LastDurationMs >= DurationThresholdMs)
            sb.Append(Ansi.Fg(0xff, 0xd7, 0x87)).Append(" (").Append(LastDurationMs).Append("ms)").Append(Ansi.Reset);

        string sign = Ascii ? "> " : "❯ ";
        string signColor = Ansi.Fg(
            success ? (byte)0x5f : (byte)0xe0,
            success ? (byte)0xd7 : (byte)0x5f,
            success ? (byte)0x87 : (byte)0x5f);

        if (TwoLine)
        {
            sb.Append('\n').Append(signColor).Append(sign).Append(Ansi.Reset);
        }
        else
        {
            sb.Append(' ').Append(signColor).Append(sign).Append(Ansi.Reset);
        }

        Refresh(cwd);
        return sb.ToString();
    }

    private void AppendGit(System.Text.StringBuilder sb, GitStatusResponse g)
    {
        sb.Append(' ').Append(Ansi.Fg(0x87, 0xd7, 0x87)).Append(g.LocalBranch).Append(Ansi.Reset);
        if (g.Ahead > 0) sb.Append(Ansi.Fg(0x87, 0xd7, 0x87)).Append(" ↑").Append(g.Ahead).Append(Ansi.Reset);
        if (g.Behind > 0) sb.Append(Ansi.Fg(0xd7, 0x87, 0x87)).Append(" ↓").Append(g.Behind).Append(Ansi.Reset);
        if (g.NumConflicted > 0) sb.Append(Ansi.Fg(0xff, 0x87, 0x87)).Append(" ✖").Append(g.NumConflicted).Append(Ansi.Reset);
        if (g.NumStaged > 0) sb.Append(Ansi.Fg(0x87, 0xd7, 0x87)).Append(" +").Append(g.NumStaged).Append(Ansi.Reset);
        if (g.NumUnstaged > 0) sb.Append(Ansi.Fg(0xff, 0xd7, 0x87)).Append(" !").Append(g.NumUnstaged).Append(Ansi.Reset);
        if (g.NumUntracked > 0) sb.Append(Ansi.Fg(0x87, 0xaf, 0xd7)).Append(" ?").Append(g.NumUntracked).Append(Ansi.Reset);
    }

    /// <summary>Fire-and-forget refresh; at most one in flight. Stale results are dropped.</summary>
    private void Refresh(string dir)
    {
        if (_disposed) return;
        if (Interlocked.CompareExchange(ref _refreshInFlight, 1, 0) != 0) return;
        Interlocked.Increment(ref _refreshAttempts);
        long gen = Interlocked.Increment(ref _generation);

        _ = Task.Run(async () =>
        {
            try
            {
                Step("refresh-begin");
                var client = EnsureClient();
                if (client is null) { Step("refresh-no-client"); return; }

                Step("status-begin");
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var response = await client.GetStatusAsync(dir, timeout.Token).ConfigureAwait(false);
                Step("status-done");
                if (response is null) { LastRefreshError = "null response for " + dir; return; }
                Interlocked.Increment(ref _refreshCompleted);
                if (gen != Interlocked.Read(ref _generation)) return; // superseded by a newer request

                _cache[dir] = new CachedStatus(response, Environment.TickCount64);

                if (!string.Equals(dir, _currentDir, StringComparison.OrdinalIgnoreCase)) return;
                TryRedraw();
            }
            catch (OperationCanceledException)
            {
                // The daemon did not answer in time: drop the client so the next
                // prompt rebuilds a clean pipe (a stale half-read would desync it).
                LastRefreshError = "timeout";
                ResetClient();
            }
            catch (Exception ex)
            {
                LastRefreshError = ex.GetType().Name + ": " + ex.Message;
                Debug.WriteLine($"w10k: refresh failed: {ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _refreshInFlight, 0);
            }
        });
    }

    /// <summary>
    /// Best-effort redraw. InvokePrompt requires an active ReadLine; it throws if a command
    /// is running, so every failure is swallowed and the cache covers the next prompt.
    /// </summary>
    private static readonly string? TracePath =
        Environment.GetEnvironmentVariable("W10K_TRACE") == "1"
            ? Path.Combine(Path.GetTempPath(), "w10k-trace.log")
            : null;

    private static void Trace(string s)
    {
        if (TracePath is null) return;
        try { File.AppendAllText(TracePath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + Environment.NewLine); }
        catch { }
    }

    private static string Cursor()
    {
        try { return Console.CursorLeft + "," + Console.CursorTop; }
        catch { return "n/a"; }
    }

    /// <summary>True when the runtime exposes a usable InvokePrompt (headless diagnostic).</summary>
    public static bool CanRedraw => FindInvokePrompt() is not null;

    private static MethodInfo? _invokePrompt;

    private static MethodInfo? FindInvokePrompt()
    {
        if (_invokePrompt is not null) return _invokePrompt;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var type = asm.GetType("Microsoft.PowerShell.PSConsoleReadLine", throwOnError: false);
            if (type is null) continue;
            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                // Real signature is InvokePrompt(Nullable<ConsoleKeyInfo>, object); match by
                // name and arity so a signature change cannot silently disable redraw.
                if (m.Name == "InvokePrompt" && m.GetParameters().Length == 2)
                {
                    _invokePrompt = m;
                    return m;
                }
            }
        }
        return null;
    }

    private static void TryRedraw()
    {
        if (Console.IsOutputRedirected) return; // headless: no console to redraw
        string before = Cursor();
        try
        {
            var method = FindInvokePrompt();
            if (method is null) { Trace("redraw skipped: InvokePrompt not found"); return; }
            method.Invoke(null, new object?[] { null, null });
            Trace("redraw " + before + " -> " + Cursor() + " ok");
        }
        catch (Exception ex)
        {
            Trace("redraw " + before + " -> FAIL " + ex.GetType().Name + ": " + ex.Message);
            // Not at a prompt, or PSReadLine declined: ignore. Cache is already updated.
        }
    }

    private static string ShortenPath(string cwd)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string p = cwd.Replace('\\', '/');
        string h = home.Replace('\\', '/');
        if (!string.IsNullOrEmpty(h) && p.StartsWith(h, StringComparison.OrdinalIgnoreCase))
            p = "~" + p[h.Length..];

        var parts = p.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 2) return p;

        for (int i = 0; i < parts.Length - 2; i++)
        {
            string s = parts[i];
            if (s.Length > 1 && s != "~" && !s.EndsWith(':'))
                parts[i] = s[..1];
        }
        return string.Join('/', parts);
    }

    private void ResetClient()
    {
        GitStatusClient? old;
        lock (_gate) { old = _client; _client = null; }
        if (old is null) return;
        try { old.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(1)); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        GitStatusClient? client;
        lock (_gate) { client = _client; _client = null; }
        if (client is null) return;
        try { client.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2)); } catch { }
    }
}