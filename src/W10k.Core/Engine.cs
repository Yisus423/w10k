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
/// Since S20 the prompt is assembled from the item lists (W10K_LEFT_ITEMS/W10K_RIGHT_ITEMS)
/// plus user extensions: synchronous `w10k_item_*` functions and async `w10k_command_*`
/// process items whose output is cached in the background (zero prompt wait).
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
    private readonly ColorMode? _colorMode;
    private readonly CommandItemManager _commands = new();

    private static readonly IReadOnlyDictionary<string, IPromptSegment> BuiltIns =
        new Dictionary<string, IPromptSegment>(StringComparer.OrdinalIgnoreCase)
        {
            ["dir"] = new DirectorySegment(),
            ["git"] = new GitSegment(),
            ["duration"] = new DurationSegment(),
            ["time"] = new TimeSegment(),
            ["status"] = new StatusSegment(),
        };

    private static readonly HashSet<string> BuiltInNames = new(BuiltIns.Keys, StringComparer.OrdinalIgnoreCase);
    public const string NewlineItem = "newline";

    private static readonly Dictionary<ColorRole, PromptColor> NoColors = new();

    /// <summary>A synchronous custom item (S22): delegate plus its last observed health.</summary>
    private sealed class CustomItem
    {
        public required Func<CustomItemContext, CustomItemResult?> Renderer { get; init; }
        private long _lastMs;
        private volatile string? _lastError;
        public long LastMs => Interlocked.Read(ref _lastMs);
        public string? LastError => _lastError;
        public void SetMeasured(long ms) => Interlocked.Exchange(ref _lastMs, ms);
        public void SetError(string? error) => _lastError = error;
    }

    private readonly ConcurrentDictionary<string, CustomItem> _customItems = new(StringComparer.OrdinalIgnoreCase);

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
    private sealed record PromptLayout(string[] Left, string[] Right);

    public Engine(string moduleRoot, GitStatusLimits? limits = null, StatusCacheStore? store = null, W10kConfig? config = null, ColorMode? colorMode = null)
    {
        _root = moduleRoot;
        _limits = limits ?? new GitStatusLimits();
        _store = store ?? new StatusCacheStore();
        _colorMode = colorMode;
        ApplyConfig(config ?? new W10kConfig());
        SeedFromStore();
    }

    /// <summary>Active configuration; preset, separator, toggles, items and colors drive the render.</summary>
    public W10kConfig Config { get; private set; } = new();

    /// <summary>Applies a configuration (S8/S19/S20/S21) to the live engine.</summary>
    public void ApplyConfig(W10kConfig config)
    {
        Config = config ?? new W10kConfig();
        TwoLine = Config.TwoLine;
        Ascii = Config.Separator == PromptSeparator.Ascii;
        DurationThresholdMs = Config.DurationThresholdMs;
        WaitBudgetMs = Config.WaitBudgetMs;
        // An explicit mode (tests, embedders) wins; otherwise W10K_COLOR_MODE is read on every
        // apply, so a configuration change picks up an enabled override.
        _style = PromptStyle.ForPreset(Config.Preset, Config.Separator, _colorMode ?? ColorSupport.Detect(Config.ColorMode))
            .WithColors(Config.Colors);
    }

    // ---- Extensions (S22/S23) -------------------------------------------------------------

    /// <summary>Registers (or replaces) a synchronous custom item renderer.</summary>
    public void RegisterCustomItem(string name, Func<CustomItemContext, CustomItemResult?> renderer)
    {
        if (string.IsNullOrWhiteSpace(name) || renderer is null) return;
        _customItems[NormalizeName(name)] = new CustomItem { Renderer = renderer };
    }

    public void ClearCustomItems() => _customItems.Clear();

    /// <summary>Registers (or replaces) an async command item descriptor.</summary>
    public void RegisterCommandItem(string name, CommandItemDescriptor descriptor)
    {
        if (string.IsNullOrWhiteSpace(name) || descriptor is null) return;
        _commands.Register(NormalizeName(name), descriptor);
    }

    public void ClearCommandItems() => _commands.Clear();

    public IReadOnlyList<CustomItemDiagnostic> GetCustomItemDiagnostics() =>
        _customItems.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv => new CustomItemDiagnostic(kv.Key, kv.Value.LastMs, kv.Value.LastError))
            .ToList();

    public IReadOnlyList<CommandItemDiagnostic> GetCommandItemDiagnostics() => _commands.GetDiagnostics();

    public int CommandCacheEntries => _commands.CacheEntries;

    /// <summary>Unknown item names in the active lists (custom/command/builtin are known).</summary>
    public IReadOnlyList<string> GetLayoutWarnings()
    {
        PromptLayout layout = ResolveLayout();
        var warnings = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Check(string[] items, string key)
        {
            foreach (string raw in items)
            {
                string item = NormalizeName(raw);
                if (item.Length == 0) continue;
                if (BuiltInNames.Contains(item) || item == NewlineItem) continue;
                if (_customItems.ContainsKey(item) || _commands.Contains(item)) continue;
                if (seen.Add(key + ":" + item))
                    warnings.Add($"{key}: unknown item '{item}'");
            }
        }
        Check(layout.Left, "W10K_LEFT_ITEMS");
        Check(layout.Right, "W10K_RIGHT_ITEMS");
        return warnings;
    }

    /// <summary>Effective left item list for the active configuration (defaults included).</summary>
    public IReadOnlyList<string> GetLeftItems() => ResolveLayout().Left;

    /// <summary>Effective right item list for the active configuration (defaults included).</summary>
    public IReadOnlyList<string> GetRightItems() => ResolveLayout().Right;

    private PromptLayout ResolveLayout()
    {
        W10kConfig cfg = Config;
        string[] left;
        if (cfg.LeftItems is not null) left = cfg.LeftItems;
        else if (cfg.TwoLine) left = ["dir", "git", "duration", "time", NewlineItem, "status"];
        else if (cfg.RightPrompt) left = ["dir", "git", "status"];
        else left = ["dir", "git", "duration", "time", "status"];

        string[] right;
        if (cfg.RightItems is not null) right = cfg.RightItems;
        else if (cfg.TwoLine) right = [];
        else if (cfg.RightPrompt) right = ["duration", "time"];
        else right = [];
        return new PromptLayout(left, right);
    }

    private static string NormalizeName(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant();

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

    /// <summary>Left item list plus an optional right-aligned segment (S8/S20 right prompt).</summary>
    /// <param name="rightAtEdge">True for the real prompt: the right block is drawn with the
    /// cursor saved and restored, because PSReadLine takes the cursor position after the prompt as
    /// the input origin; without it typing would start at the right edge. Previews lay the right
    /// block out inline instead.</param>
    internal string Compose(PromptContext ctx, int? width = null, string? suffix = null, bool rightAtEdge = false)
    {
        PromptLayout layout = ResolveLayout();
        CustomItemContext? itemCtx = null;
        var sb = new StringBuilder(192);
        foreach (string raw in layout.Left)
        {
            string item = NormalizeName(raw);
            if (item.Length == 0) continue;
            if (item == NewlineItem) { sb.Append('\n'); continue; }
            string? piece = RenderItem(item, ctx, ref itemCtx);
            if (string.IsNullOrEmpty(piece)) continue;
            // The newline item owns the break: no extra space between it and the prompt sign.
            if (item == "status" && piece[0] == ' ' && (sb.Length == 0 || sb[^1] == '\n'))
                piece = piece[1..];
            sb.Append(piece);
        }

        string closed = _style.FinishLeftShared(_style.JoinTransitions(sb.ToString()));
        sb.Clear().Append(closed);

        if (!string.IsNullOrEmpty(suffix)) sb.Append(suffix);

        bool showRight = layout.Right.Length > 0 && (!ctx.TwoLine || Config.RightItems is { Length: > 0 });
        if (showRight)
        {
            string? right = RenderRight(ctx, layout.Right, ref itemCtx);
            if (!string.IsNullOrEmpty(right))
            {
                string leftText = sb.ToString();
                int lineStart = leftText.LastIndexOf('\n');
                int leftLen = Ansi.VisibleLength(lineStart >= 0 ? leftText[(lineStart + 1)..] : leftText);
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

    private string? RenderItem(string item, PromptContext ctx, ref CustomItemContext? itemCtx)
    {
        if (BuiltIns.TryGetValue(item, out IPromptSegment? segment))
            return segment.Render(ctx);

        if (_customItems.TryGetValue(item, out CustomItem? custom))
        {
            itemCtx ??= BuildItemContext(ctx);
            long start = Stopwatch.GetTimestamp();
            try
            {
                CustomItemResult? result = custom.Renderer(itemCtx);
                long elapsed = (long)((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
                custom.SetMeasured(elapsed);
                custom.SetError(null);
                if (result is null || string.IsNullOrEmpty(result.Text)) return null;
                return ItemText.Style(ctx.Style, result.Text, result.Foreground, result.Background);
            }
            catch (Exception ex)
            {
                long elapsed = (long)((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
                custom.SetMeasured(elapsed);
                custom.SetError(ex.GetType().Name + ": " + ex.Message);
                Debug.WriteLine($"w10k: custom item '{item}' failed: {ex.Message}");
                return null;
            }
        }

        return _commands.Render(item, ctx.Cwd, ctx.Style);
    }

    private static CustomItemContext BuildItemContext(PromptContext ctx) => new()
    {
        Cwd = ctx.Cwd,
        Success = ctx.Success,
        DurationMs = ctx.DurationMs,
        Now = ctx.Now ?? DateTime.Now,
        Ascii = ctx.Ascii,
        Git = ctx.Git is { HasRepo: true } g
            ? new CustomItemGit
            {
                Branch = g.LocalBranch,
                Ahead = g.Ahead,
                Behind = g.Behind,
                Staged = g.NumStaged,
                Unstaged = g.NumUnstaged,
                Untracked = g.NumUntracked,
                Conflicted = g.NumConflicted,
                RepoState = g.RepoState ?? "",
            }
            : null,
    };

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

    /// <summary>
    /// Right prompt content: duration and time become shared-ribbon/block runs (the right
    /// renderer); any other right item renders inline (S20/S22/S23).
    /// </summary>
    private string? RenderRight(PromptContext ctx, string[] items, ref CustomItemContext? itemCtx)
    {
        var sb = new StringBuilder(128);
        var runs = new List<(string Text, PromptColor Role)>();
        void FlushRuns()
        {
            if (runs.Count == 0) return;
            sb.Append(ctx.Style.RightBlockRuns(runs));
            runs.Clear();
        }

        foreach (string raw in items)
        {
            string item = NormalizeName(raw);
            if (item.Length == 0 || item == NewlineItem) continue;
            if (item == "duration")
            {
                if (DurationSegment.DurationText(ctx) is string duration)
                    runs.Add((duration, ctx.Style.DurationFg));
                continue;
            }
            if (item == "time")
            {
                if (TimeSegment.Text(ctx) is string time)
                    runs.Add((time, ctx.Style.TimeFg));
                continue;
            }
            string? piece = RenderItem(item, ctx, ref itemCtx);
            if (string.IsNullOrEmpty(piece)) continue;
            FlushRuns();
            if (sb.Length > 0 && sb[^1] != ' ' && piece[0] != ' ') sb.Append(' ');
            sb.Append(piece);
        }
        FlushRuns();
        return sb.Length == 0 ? null : sb.ToString();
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
        _commands.Dispose();
        try { MaybeFlush(force: true); } catch { }
        GitStatusClient? client;
        lock (_gate) { client = _client; _client = null; }
        if (client is null) return;
        try { client.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2)); } catch { }
    }
}
