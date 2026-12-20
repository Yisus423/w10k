using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using W10k.Git;
using W10k.Segments;
using W10k.Text;

namespace W10k;

/// <summary>
/// Owns the prompt lifecycle: the gitstatusd process and a per-directory status cache.
///
/// Render asks for a fresh status and waits a short bounded time (WaitBudgetMs). If the
/// daemon answers in time the prompt shows current state; otherwise it falls back to the
/// cached status of THAT directory, so the prompt never blocks on a slow/cold daemon and
/// never shows another directory's branch.
///
/// Why not InvokePrompt redraw: on Windows, InvokePrompt called from a background thread
/// renders PSReadLine's startup-default prompt ("PS>") because the calling thread has no
/// PowerShell runspace; it also moves the cursor. The reliable model is to compute the
/// status while PowerShell itself builds the prompt.
/// </summary>
public sealed class Engine : IDisposable
{
    private readonly string _root;
    private readonly object _gate = new();
    private readonly ConcurrentDictionary<string, CachedStatus> _cache = new(StringComparer.OrdinalIgnoreCase);
    // Queried directory -> Windows repo root ("" when not a repo). Lets a cd within the
    // same repository reuse its warm status, while a different repo never matches.
    private readonly ConcurrentDictionary<string, string> _repoRoot = new(StringComparer.OrdinalIgnoreCase);
    private readonly GitStatusLimits _limits;
    private readonly StatusCacheStore _store;
    private PromptStyle _style = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd);
    private long _lastFlush;
    private int _flushGate;
    private readonly IPromptSegment[] _segments =
    [
        new DirectorySegment(),
        new GitSegment(),
        new DurationSegment(),
        new TimeSegment(),
        new StatusSegment(),
    ];

    private GitStatusClient? _client;
    private volatile string? _wantedDir;
    private bool _clientFailed;
    private int _refreshInFlight;
    private bool _disposed;

    public string? LastEnsureError { get; private set; }
    public string? LastRefreshError { get; private set; }
    public int CacheCount => _cache.Count;
    public int RefreshCompleted => _refreshCompleted;
    private int _refreshCompleted;

    private sealed record CachedStatus(GitStatusResponse Response, long Ticks);

    private readonly ColorMode? _colorMode;

    public Engine(string moduleRoot, GitStatusLimits? limits = null, StatusCacheStore? store = null, W10kConfig? config = null, ColorMode? colorMode = null)
    {
        _root = moduleRoot;
        _limits = limits ?? new GitStatusLimits();
        _store = store ?? new StatusCacheStore();
        _colorMode = colorMode;
        ApplyConfig(config ?? new W10kConfig());
        SeedFromStore();
    }

    /// <summary>Active configuration; preset, separator and toggles drive the render.</summary>
    public W10kConfig Config { get; private set; } = new();

    /// <summary>Applies a configuration (S8) to the live engine.</summary>
    public void ApplyConfig(W10kConfig config)
    {
        Config = config ?? new W10kConfig();
        TwoLine = Config.TwoLine;
        Ascii = Config.Separator == PromptSeparator.Ascii;
        DurationThresholdMs = Config.DurationThresholdMs;
        WaitBudgetMs = Config.WaitBudgetMs;
        // An explicit mode (tests, embedders) wins; otherwise W10K_COLOR_MODE is read on every
        // apply, so a configuration change picks up an enabled override.
        _style = PromptStyle.ForPreset(Config.Preset, Config.Separator, _colorMode ?? ColorSupport.Detect(Config.ColorMode));
    }

    /// <summary>Seeds the in-memory cache with the persisted status (stale, fallback only).</summary>
    private void SeedFromStore()
    {
        foreach (var entry in _store.Load())
        {
            // Ticks = 0: never mistaken for this request's fresh result, only a fallback.
            _cache[entry.Dir] = new CachedStatus(entry.Response, 0);
            _repoRoot[entry.Dir] = entry.Root;
        }
    }

    /// <summary>True when the console encoding can carry the glyphs the active style emits.</summary>
    public bool CanRenderGlyphs(Encoding encoding) =>
        Ascii
            ? GlyphSupport.CanRoundTrip(encoding, ">")
            : GlyphSupport.CanRender(_style, encoding);

    /// <summary>How long Render may block waiting for a fresh status before using the cache.</summary>
    public int WaitBudgetMs { get; set; } = 50;

    /// <summary>Two-line layout (opt-in; one line is the safe redraw base).</summary>
    /// <summary>Color depth the active style emits (S14).</summary>
    public ColorMode ColorMode => _style.Mode;

    public bool TwoLine { get; set; }
    public bool Ascii { get; set; }
    public int DurationThresholdMs { get; set; } = 2000;

    /// <summary>Duration of the command that just ran; set through <see cref="SetHistory"/>.</summary>
    public long LastDurationMs { get; private set; }

    private long _lastHistoryId;

    /// <summary>
    /// Records the last PowerShell history entry. Pressing Enter on an empty line adds no entry,
    /// so a repeated id means no command ran and the previous duration must not be shown again.
    /// </summary>
    public void SetHistory(long historyId, long durationMs)
    {
        if (historyId > 0 && historyId == _lastHistoryId)
        {
            LastDurationMs = 0;
            return;
        }
        if (historyId > 0) _lastHistoryId = historyId;
        LastDurationMs = durationMs;
    }

    public static Engine Start(string moduleRoot)
    {
        var engine = new Engine(moduleRoot);
        // Start the daemon in the background so the first real prompt is already warm.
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
        _wantedDir = directory;
        Refresh(directory);
    }

    public string Render(bool success, string? directory = null)
    {
        string cwd = string.IsNullOrEmpty(directory) ? Environment.CurrentDirectory : directory;
        _wantedDir = cwd;

        // Exact-cache hit, else the warm status of the repository that contains cwd.
        // A different repo's workdir is not an ancestor, so its branch is never reused.
        GitStatusResponse? git = LookupCached(cwd);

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

        var ctx = new PromptContext
        {
            Cwd = cwd,
            Success = success,
            DurationMs = LastDurationMs,
            Git = git,
            TwoLine = TwoLine,
            Ascii = Ascii,
            DurationThresholdMs = DurationThresholdMs,
            TimeFormat = Config.TimeFormat,
            Limits = _limits,
            Style = _style,
        };

        return Compose(ctx, rightAtEdge: true);
    }

    /// <summary>Minimal prompt used to collapse the previous command line (S5 transient prompt).</summary>
    public string RenderTransient()
    {
        string sign = Ascii ? "> " : "\u276f ";
        var c = _style.OkFg;
        return _style.Fg(c) + sign + Ansi.Reset;
    }

    /// <summary>Prompt for a non-filesystem provider: show the provider path, no git (S7).</summary>
    public string RenderConsole(string displayPath)
    {
        var d = _style.DirFg;
        var s = _style.OkFg;
        string sign = Ascii ? "> " : "\u276f ";
        return _style.Fg(d) + displayPath + Ansi.Reset
             + " " + _style.Fg(s) + sign + Ansi.Reset;
    }

    /// <summary>Left prompt plus an optional right-aligned segment (S8 right prompt).</summary>
    /// <param name="rightAtEdge">True for the real prompt: the right block is drawn with the
    /// cursor saved and restored, because PSReadLine takes the cursor position after the prompt as
    /// the input origin; without it typing would start at the right edge. Previews lay the right
    /// block out inline instead.</param>
    internal string Compose(PromptContext ctx, int? width = null, string? suffix = null, bool rightAtEdge = false)
    {
        var sb = new StringBuilder(192);
        foreach (var segment in _segments)
        {
            // With a right prompt the duration and time live on the right edge, not inline.
            if (Config.RightPrompt && !ctx.TwoLine && segment is DurationSegment or TimeSegment) continue;
            sb.Append(segment.Render(ctx));
        }

        string closed = _style.FinishLeftShared(_style.JoinTransitions(sb.ToString()));
        sb.Clear().Append(closed);

        if (!string.IsNullOrEmpty(suffix)) sb.Append(suffix);

        if (Config.RightPrompt && !ctx.TwoLine)
        {
            string? right = RenderRightPrompt(ctx);
            if (!string.IsNullOrEmpty(right))
            {
                int leftLen = Ansi.VisibleLength(sb.ToString());
                int rightLen = Ansi.VisibleLength(right);
                int pad = (width ?? SafeWidth()) - leftLen - rightLen;
                // A narrow terminal cannot fit the right prompt; dropping it beats wrapping.
                if (pad > 0)
                {
                    if (rightAtEdge) sb.Append(Ansi.SaveCursor).Append(new string(' ', pad)).Append(right).Append(Ansi.RestoreCursor);
                    else sb.Append(new string(' ', pad)).Append(right);
                }
            }
        }
        return sb.ToString();
    }

    /// <summary>Console width, or 0 when the output is redirected (headless/tests).</summary>
    private static int SafeWidth()
    {
        try { return Console.WindowWidth; } catch { return 0; }
    }

    /// <summary>Exact directory hit, otherwise the warm status of the enclosing repository.</summary>
    private GitStatusResponse? LookupCached(string cwd)
    {
        if (_cache.TryGetValue(cwd, out var exact)) return exact.Response;

        GitStatusResponse? best = null;
        int bestLen = -1;
        foreach (var kv in _repoRoot)
        {
            string root = kv.Value;
            if (root.Length == 0 || root.Length <= bestLen) continue;
            if (!IsUnder(cwd, root)) continue;
            if (!_cache.TryGetValue(kv.Key, out var entry) || !entry.Response.HasRepo) continue;
            best = entry.Response;
            bestLen = root.Length;
        }
        return best;
    }

    private static bool IsUnder(string path, string root)
    {
        string r = root.TrimEnd('\\', '/');
        if (r.Length == 0) return false;
        if (path.Equals(r, StringComparison.OrdinalIgnoreCase)) return true;
        return path.Length > r.Length
            && path.StartsWith(r, StringComparison.OrdinalIgnoreCase)
            && (path[r.Length] == '\\' || path[r.Length] == '/');
    }

    /// <summary>Renders a representative prompt without touching the daemon (S8 live preview).</summary>
    public string RenderPreview(int? width = null, string? command = null)
    {
        var git = new GitStatusResponse
        {
            HasRepo = true,
            LocalBranch = "main",
            Ahead = 1,
            NumStaged = 2,
            NumUnstaged = 3,
            NumUntracked = 4,
        };
        var ctx = new PromptContext
        {
            Cwd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "projects", "demo"),
            Success = true,
            DurationMs = 3200,
            Git = git,
            TwoLine = TwoLine,
            Ascii = Ascii,
            DurationThresholdMs = DurationThresholdMs,
            // p10k's wizard previews the time option with a fixed sample clock.
            TimeFormat = Config.TimeFormat,
            Now = PreviewNow,
            Limits = _limits,
            Style = _style,
        };
        return Compose(ctx, width, command);
    }

    private static readonly DateTime PreviewNow = new(2000, 1, 1, 16, 23, 42);

    /// <summary>Right prompt content: duration then current time, styled as one right block.</summary>
    private static string? RenderRightPrompt(PromptContext ctx)
    {
        var runs = new List<(string Text, PromptColor Role)>();
        if (DurationSegment.DurationText(ctx) is string duration)
            runs.Add((duration, ctx.Style.DurationFg));
        if (TimeSegment.Text(ctx) is string time)
            runs.Add((time, ctx.Style.TimeFg));
        return runs.Count == 0 ? null : ctx.Style.RightBlockRuns(runs);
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
                _repoRoot[dir] = response.HasRepo ? MsysPath.FromPosix(response.WorkDir) : string.Empty;
                Interlocked.Increment(ref _refreshCompleted);
                MaybeFlush();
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
                // Rapid cd: the in-flight request may have been for a directory we already left.
                // Immediately fetch the current one so the next prompt is correct.
                string? wanted = _wantedDir;
                if (!_disposed && wanted is not null && !string.Equals(wanted, dir, StringComparison.OrdinalIgnoreCase))
                    Refresh(wanted);
            }
        });
        return true;
    }

    /// <summary>Writes the current cache to disk at most twice a second (best effort).</summary>
    private void MaybeFlush(bool force = false)
    {
        long now = Environment.TickCount64;
        if (!force && now - Interlocked.Read(ref _lastFlush) < 500) return;
        if (Interlocked.CompareExchange(ref _flushGate, 1, 0) != 0) return;
        try
        {
            Interlocked.Exchange(ref _lastFlush, now);
            var entries = new List<StatusCacheStore.Entry>(_cache.Count);
            long savedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var kv in _cache)
            {
                _repoRoot.TryGetValue(kv.Key, out string? root);
                entries.Add(new StatusCacheStore.Entry
                {
                    Dir = kv.Key,
                    Root = root ?? string.Empty,
                    SavedAtUnix = savedAt,
                    Response = kv.Value.Response,
                });
            }
            _store.Save(entries);
        }
        finally { Interlocked.Exchange(ref _flushGate, 0); }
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
        try { MaybeFlush(force: true); } catch { }
        GitStatusClient? client;
        lock (_gate) { client = _client; _client = null; }
        if (client is null) return;
        try { client.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2)); } catch { }
    }
}