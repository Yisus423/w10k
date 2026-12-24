using System.Globalization;
using W10k.Segments;

namespace W10k;

public enum PromptPreset { Lean, Classic, Rainbow, Pure }
public enum PromptSeparator { Nerd, Ascii }

/// <summary>Current time shown in the prompt (S15): off, or 12/24-hour like p10k's ask_time.</summary>
public enum TimeFormat { None, Hour12, Hour24 }

/// <summary>Prompt color depth preference (S16): auto-detect, or force a mode like p10k's Prompt Colors.</summary>
public enum ColorPreference { Auto, TrueColor, Ansi256, Ansi8 }

/// <summary>Named color roles that W10K_COLOR_&lt;ROLE&gt; can override (S21).</summary>
public enum ColorRole
{
    Dir, Clean, Dirty, Conflict, Staged, Unstaged, Untracked, Ok, Fail,
    Duration, Time, Ribbon, BlockText, DirText, Separator,
}

/// <summary>
/// User configuration (S19). There is no config file: every setting comes from a
/// W10K_* environment variable and anything unset keeps its default. Loading is
/// forgiving: an invalid value falls back to the default and records a warning
/// that <c>w10k doctor</c> prints.
/// </summary>
public sealed class W10kConfig
{
    public PromptPreset Preset { get; set; } = PromptPreset.Lean;
    public PromptSeparator Separator { get; set; } = PromptSeparator.Nerd;
    public bool TwoLine { get; set; }
    public bool TransientPrompt { get; set; }
    public bool RightPrompt { get; set; }
    public TimeFormat TimeFormat { get; set; } = TimeFormat.None;
    public ColorPreference ColorMode { get; set; } = ColorPreference.Auto;
    public int DurationThresholdMs { get; set; } = 2000;
    public int WaitBudgetMs { get; set; } = 50;

    /// <summary>W10K_LEFT_ITEMS; null = default layout for the active preset/height (S20).</summary>
    public string[]? LeftItems { get; set; }

    /// <summary>W10K_RIGHT_ITEMS; null = default right prompt (S20).</summary>
    public string[]? RightItems { get; set; }

    /// <summary>W10K_COLOR_&lt;ROLE&gt; overrides applied on top of the preset palette (S21).</summary>
    public Dictionary<ColorRole, PromptColor> Colors { get; set; } = new();

    /// <summary>Invalid environment values, reported by <c>w10k doctor</c>.</summary>
    public List<string> Warnings { get; set; } = new();

    public static W10kConfig FromEnvironment() => From(Environment.GetEnvironmentVariable);

    /// <summary>
    /// Process environment first, then the persisted fallback (the module passes the Windows
    /// User-scope lookup so `w10k reload` sees values written by configure or setx).
    /// </summary>
    public static W10kConfig FromEnvironment(Func<string, string?> persistedFallback) =>
        From(key =>
        {
            string? v = Environment.GetEnvironmentVariable(key);
            return string.IsNullOrEmpty(v) ? persistedFallback(key) : v;
        });

    /// <summary>Pure reader: the environment lookup is injected for tests.</summary>
    public static W10kConfig From(Func<string, string?> get)
    {
        // An unset env var (null) and an empty/whitespace one mean the same: keep the default.
        var rawGet = get;
        get = key => { string? v = rawGet(key); return string.IsNullOrWhiteSpace(v) ? null : v; };
        var cfg = new W10kConfig();

        if (IsSet(get("W10K_PRESET"), out string preset))
        {
            switch (preset.ToLowerInvariant())
            {
                case "lean": cfg.Preset = PromptPreset.Lean; break;
                case "classic": cfg.Preset = PromptPreset.Classic; break;
                case "rainbow": cfg.Preset = PromptPreset.Rainbow; break;
                case "pure": cfg.Preset = PromptPreset.Pure; break;
                default: cfg.Warn($"W10K_PRESET='{preset}' is not lean|classic|rainbow|pure; using lean"); break;
            }
        }

        if (IsSet(get("W10K_SEPARATOR"), out string sep))
        {
            switch (sep.ToLowerInvariant())
            {
                case "nerd": cfg.Separator = PromptSeparator.Nerd; break;
                case "ascii": cfg.Separator = PromptSeparator.Ascii; break;
                default: cfg.Warn($"W10K_SEPARATOR='{sep}' is not nerd|ascii; using nerd"); break;
            }
        }

        if (IsSet(get("W10K_HEIGHT"), out string height))
        {
            switch (height.ToLowerInvariant())
            {
                case "one": case "1": cfg.TwoLine = false; break;
                case "two": case "2": cfg.TwoLine = true; break;
                default: cfg.Warn($"W10K_HEIGHT='{height}' is not one|two; using one"); break;
            }
        }

        if (IsSet(get("W10K_TRANSIENT"), out string trans))
            cfg.TransientPrompt = ParseBool("W10K_TRANSIENT", trans, cfg);

        if (IsSet(get("W10K_RIGHT_PROMPT"), out string right))
            cfg.RightPrompt = ParseBool("W10K_RIGHT_PROMPT", right, cfg);

        if (IsSet(get("W10K_TIME"), out string time))
        {
            switch (time.ToLowerInvariant())
            {
                case "none": case "off": cfg.TimeFormat = TimeFormat.None; break;
                case "12": case "12h": case "hour12": cfg.TimeFormat = TimeFormat.Hour12; break;
                case "24": case "24h": case "hour24": cfg.TimeFormat = TimeFormat.Hour24; break;
                default: cfg.Warn($"W10K_TIME='{time}' is not none|12|24; using none"); break;
            }
        }

        if (IsSet(get("W10K_COLOR_MODE"), out string mode))
        {
            if (ColorSupport.TryParsePreference(mode, out ColorPreference pref))
                cfg.ColorMode = pref;
            else
                cfg.Warn($"W10K_COLOR_MODE='{mode}' is not truecolor|256|8; using terminal detection");
        }

        if (IsSet(get("W10K_DURATION_THRESHOLD"), out string threshold))
        {
            if (TryParseNonNegative(threshold, out int ms)) cfg.DurationThresholdMs = ms;
            else cfg.Warn($"W10K_DURATION_THRESHOLD='{threshold}' is not a non-negative integer (ms); using 2000");
        }

        if (IsSet(get("W10K_WAIT_BUDGET"), out string wait))
        {
            if (TryParseNonNegative(wait, out int ms)) cfg.WaitBudgetMs = ms;
            else cfg.Warn($"W10K_WAIT_BUDGET='{wait}' is not a non-negative integer (ms); using 50");
        }

        cfg.LeftItems = ParseItems(get("W10K_LEFT_ITEMS"));
        cfg.RightItems = ParseItems(get("W10K_RIGHT_ITEMS"));

        foreach (var (role, key) in ColorKeys)
        {
            string? raw = get(key);
            if (string.IsNullOrWhiteSpace(raw)) continue;
            if (PromptColor.TryParse(raw, out PromptColor color, out bool ignored))
                cfg.Colors[role] = color;
            else if (!ignored)
                cfg.Warn($"{key}='{raw}' is not #RRGGBB, 16-255, ansi:0-7 or none; ignored");
        }

        return cfg;
    }

    private static readonly (ColorRole Role, string Key)[] ColorKeys =
    [
        (ColorRole.Dir, "W10K_COLOR_DIR"),
        (ColorRole.Clean, "W10K_COLOR_CLEAN"),
        (ColorRole.Dirty, "W10K_COLOR_DIRTY"),
        (ColorRole.Conflict, "W10K_COLOR_CONFLICT"),
        (ColorRole.Staged, "W10K_COLOR_STAGED"),
        (ColorRole.Unstaged, "W10K_COLOR_UNSTAGED"),
        (ColorRole.Untracked, "W10K_COLOR_UNTRACKED"),
        (ColorRole.Ok, "W10K_COLOR_OK"),
        (ColorRole.Fail, "W10K_COLOR_FAIL"),
        (ColorRole.Duration, "W10K_COLOR_DURATION"),
        (ColorRole.Time, "W10K_COLOR_TIME"),
        (ColorRole.Ribbon, "W10K_COLOR_RIBBON"),
        (ColorRole.BlockText, "W10K_COLOR_BLOCK_TEXT"),
        (ColorRole.DirText, "W10K_COLOR_DIR_TEXT"),
        (ColorRole.Separator, "W10K_COLOR_SEPARATOR"),
    ];

    private static bool IsSet(string? value, out string trimmed)
    {
        trimmed = value?.Trim() ?? string.Empty;
        return trimmed.Length > 0;
    }

    private static bool ParseBool(string key, string value, W10kConfig cfg)
    {
        switch (value.ToLowerInvariant())
        {
            case "true": case "1": case "yes": case "on": return true;
            case "false": case "0": case "no": case "off": return false;
            default:
                cfg.Warn($"{key}='{value}' is not true|false; using false");
                return false;
        }
    }

    private static bool TryParseNonNegative(string value, out int result) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) && result >= 0;

    private static string[]? ParseItems(string? value)
    {
        if (value is null) return null;
        return value
            .Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => part.ToLowerInvariant())
            .ToArray();
    }

    private void Warn(string message) => Warnings.Add(message);

    /// <summary>Deep copy, enough for the wizard's preview clones.</summary>
    public W10kConfig Clone() => new()
    {
        Preset = Preset,
        Separator = Separator,
        TwoLine = TwoLine,
        TransientPrompt = TransientPrompt,
        RightPrompt = RightPrompt,
        TimeFormat = TimeFormat,
        ColorMode = ColorMode,
        DurationThresholdMs = DurationThresholdMs,
        WaitBudgetMs = WaitBudgetMs,
        LeftItems = LeftItems?.ToArray(),
        RightItems = RightItems?.ToArray(),
        Colors = new Dictionary<ColorRole, PromptColor>(Colors),
        Warnings = new List<string>(Warnings),
    };
}
