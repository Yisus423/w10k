using System.Collections.Concurrent;
using System.Diagnostics;
using W10k.Git;

namespace W10k;

/// <summary>
/// Owns the prompt lifecycle: the gitstatusd process and a per-directory status cache.
///
/// Render asks for a fresh status and waits a short bounded time (see WaitBudgetMs) for it.
/// If the daemon answers in time the prompt shows current state; otherwise it falls back to
/// the previous cached status, so the prompt never blocks on a slow/cold daemon.
///
/// Why not InvokePrompt redraw: on Windows, InvokePrompt called from a background thread
/// renders PSReadLine's startup-default prompt ("PS&gt;") because the calling thread has no
/// PowerShell runspace and therefore no `prompt` function; it also moves the cursor. The
/// reliable model is to compute the status while the prompt is being built.
/// </summary>
public sealed class Engine : IDisposable
{
    private readonly string _root;
    private readonly object _gate = new();
    private readonly ConcurrentDictionary<string, CachedStatus> _cache = new(StringComparer.OrdinalIgnoreCase);

    private readonly GitStatusLimits _limits;
    private GitStatusClient? _client;
    private volatile string? _currentDir;
    private bool _clientFailed;
    private int _refreshInFlight;
    private bool _disposed;

    public string? LastEnsureError { get; private set; }
    public string? LastRefreshError { get; private set; }
    public int CacheCount => _cache.Count;
    public int RefreshCompleted => _refreshCompleted;
    private int _refreshCompleted;

    private sealed record CachedStatus(GitStatusResponse Response, long Ticks);

    public Engine(string moduleRoot, GitStatusLimits? limits = null)
    {
        _root = moduleRoot;
        _limits = limits ?? new GitStatusLimits();
    }

    /// <summary>How long Render may block waiting for a fresh status before using the cache.</summary>
    public int WaitBudgetMs { get; set; } = 50;

    /// <summary>Two-line layout. Safe now that the prompt is only rendered by PowerShell itself.</summary>
    public bool TwoLine { get; set; }
    public bool Ascii { get; set; }
    public int DurationThresholdMs { get; set; } = 2000;
    public long LastDurationMs { get; set; }

    public static Engine Start(string moduleRoot)
    {
        var engine = new Engine(moduleRoot);
        // Start the daemon in the background so the very first real prompt is already warm.
        _ = Task.Run(engine.EnsureClient);
        return engine;
    }

    private GitStatusClient? EnsureClient()
    {
        lock (_gate)
        {
            if (_client is not null) return _client;
            if (_clientFailed) return null;
            try
            {
                string exe = Path.Combine(_root, "gitstatusd", "usr", "bin", "gitstatusd.exe");
                _client = GitStatusClient.Start(exe, limits: _limits);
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

        GitStatusResponse? git = _cache.TryGetValue(cwd, out var cached) ? cached.Response : null;

        // Ask for a fresh status and wait a bounded time. Ticks act as a freshness marker so a
        // previous entry is never mistaken for this request's result.
        long requestTick = Environment.TickCount64;
        if (Refresh(cwd))
        {
            long deadline = requestTick + WaitBudgetMs;
            while (Environment.TickCount64 < deadline)
            {
                if (_cache.TryGetValue(cwd, out var fresh) && fresh.Ticks >= requestTick)
                {
                    git = fresh.Response;
                    break;
                }
                Thread.Sleep(1);
            }
        }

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
            sb.Append('\n').Append(signColor).Append(sign).Append(Ansi.Reset);
        else
            sb.Append(' ').Append(signColor).Append(sign).Append(Ansi.Reset);

        return sb.ToString();
    }

    private void AppendGit(System.Text.StringBuilder sb, GitStatusResponse g)
    {
        sb.Append(' ').Append(Ansi.Fg(0x87, 0xd7, 0x87)).Append(g.LocalBranch).Append(Ansi.Reset);
        if (g.Ahead > 0) sb.Append(Ansi.Fg(0x87, 0xd7, 0x87)).Append(" ↑").Append(g.Ahead).Append(Ansi.Reset);
        if (g.Behind > 0) sb.Append(Ansi.Fg(0xd7, 0x87, 0x87)).Append(" ↓").Append(g.Behind).Append(Ansi.Reset);
        if (g.NumConflicted > 0) AppendCount(sb, 0xff, 0x87, 0x87, '✖', g.NumConflicted, _limits.MaxConflicted);
        if (g.NumStaged > 0) AppendCount(sb, 0x87, 0xd7, 0x87, '+', g.NumStaged, _limits.MaxStaged);
        if (g.NumUnstaged > 0) AppendCount(sb, 0xff, 0xd7, 0x87, '!', g.NumUnstaged, _limits.MaxUnstaged);
        if (g.NumUntracked > 0) AppendCount(sb, 0x87, 0xaf, 0xd7, '?', g.NumUntracked, _limits.MaxUntracked);
    }

    private static void AppendCount(System.Text.StringBuilder sb, byte r, byte g, byte b, char sign, int count, int cap)
    {
        sb.Append(Ansi.Fg(r, g, b)).Append(' ').Append(sign).Append(count);
        if (count >= cap) sb.Append('+');
        sb.Append(Ansi.Reset);
    }

    /// <summary>Starts one background status request. Returns false when one is already in flight.</summary>
    private bool Refresh(string dir)
    {
        if (_disposed) return false;
        if (Interlocked.CompareExchange(ref _refreshInFlight, 1, 0) != 0) return false;

        _ = Task.Run(async () =>
        {
            try
            {
                var client = EnsureClient();
                if (client is null) return;
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var response = await client.GetStatusAsync(dir, timeout.Token).ConfigureAwait(false);
                if (response is null) { LastRefreshError = "null response for " + dir; return; }
                _cache[dir] = new CachedStatus(response, Environment.TickCount64);
                Interlocked.Increment(ref _refreshCompleted);
            }
            catch (OperationCanceledException)
            {
                LastRefreshError = "timeout";
                ResetClient(); // a half-read pipe would desync the next request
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
        return true;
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