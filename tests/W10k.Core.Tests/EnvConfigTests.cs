using W10k;
using W10k.Segments;
using Xunit;

namespace W10k.Core.Tests;

// S19/S20/S21: environment-only configuration, item lists and color overrides.
public class EnvConfigTests
{
    private static W10kConfig From(params (string Key, string Value)[] pairs)
    {
        var map = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in pairs) map[key] = value;
        return W10kConfig.From(k => map.TryGetValue(k, out string? v) ? v : null);
    }

    private static string Plain(string s) =>
        System.Text.RegularExpressions.Regex.Replace(s, "\x1b\\[[0-9;]*m", "");

    private static Engine MakeEngine(W10kConfig cfg, ColorMode? mode = null)
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-env-" + Guid.NewGuid().ToString("N") + ".json");
        return new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg, colorMode: mode);
    }

    [Fact]
    public void Unset_YieldsDefaults()
    {
        var cfg = From();
        Assert.Equal(PromptPreset.Lean, cfg.Preset);
        Assert.Equal(PromptSeparator.Nerd, cfg.Separator);
        Assert.False(cfg.TwoLine);
        Assert.False(cfg.TransientPrompt);
        Assert.False(cfg.RightPrompt);
        Assert.Equal(TimeFormat.None, cfg.TimeFormat);
        Assert.Equal(ColorPreference.Auto, cfg.ColorMode);
        Assert.Equal(2000, cfg.DurationThresholdMs);
        Assert.Equal(50, cfg.WaitBudgetMs);
        Assert.Null(cfg.LeftItems);
        Assert.Null(cfg.RightItems);
        Assert.Empty(cfg.Colors);
        Assert.Empty(cfg.Warnings);
    }

    [Fact]
    public void Reads_AllSettings()
    {
        var cfg = From(
            ("W10K_PRESET", "rainbow"),
            ("W10K_SEPARATOR", "ascii"),
            ("W10K_HEIGHT", "two"),
            ("W10K_TRANSIENT", "true"),
            ("W10K_RIGHT_PROMPT", "yes"),
            ("W10K_TIME", "12"),
            ("W10K_COLOR_MODE", "256"),
            ("W10K_DURATION_THRESHOLD", "3000"),
            ("W10K_WAIT_BUDGET", "80"),
            ("W10K_LEFT_ITEMS", " Git, DIR  time "),
            ("W10K_RIGHT_ITEMS", "duration status"));
        Assert.Equal(PromptPreset.Rainbow, cfg.Preset);
        Assert.Equal(PromptSeparator.Ascii, cfg.Separator);
        Assert.True(cfg.TwoLine);
        Assert.True(cfg.TransientPrompt);
        Assert.True(cfg.RightPrompt);
        Assert.Equal(TimeFormat.Hour12, cfg.TimeFormat);
        Assert.Equal(ColorPreference.Ansi256, cfg.ColorMode);
        Assert.Equal(3000, cfg.DurationThresholdMs);
        Assert.Equal(80, cfg.WaitBudgetMs);
        Assert.Equal(new[] { "git", "dir", "time" }, cfg.LeftItems);
        Assert.Equal(new[] { "duration", "status" }, cfg.RightItems);
        Assert.Empty(cfg.Warnings);
    }

    [Fact]
    public void AltSpellings_AreAccepted()
    {
        Assert.Equal(TimeFormat.Hour24, From(("W10K_TIME", "24h")).TimeFormat);
        Assert.Equal(PromptPreset.Pure, From(("W10K_PRESET", "PURE")).Preset);
        Assert.Equal(ColorPreference.Ansi8, From(("W10K_COLOR_MODE", "8")).ColorMode);
        Assert.Equal(ColorPreference.Auto, From(("W10K_COLOR_MODE", "auto")).ColorMode);
        Assert.Empty(From(("W10K_COLOR_MODE", "auto")).Warnings);
        Assert.True(From(("W10K_TRANSIENT", "on")).TransientPrompt);
        Assert.False(From(("W10K_TRANSIENT", "0")).TransientPrompt);
    }

    [Fact]
    public void InvalidValues_FallBack_AndWarn()
    {
        var cfg = From(
            ("W10K_PRESET", "nope"),
            ("W10K_SEPARATOR", "x"),
            ("W10K_HEIGHT", "three"),
            ("W10K_TRANSIENT", "maybe"),
            ("W10K_RIGHT_PROMPT", "nope"),
            ("W10K_TIME", "99"),
            ("W10K_COLOR_MODE", "999"),
            ("W10K_DURATION_THRESHOLD", "-5"),
            ("W10K_WAIT_BUDGET", "abc"),
            ("W10K_COLOR_DIR", "notacolor"),
            ("W10K_COLOR_CLEAN", "#12345"));

        Assert.Equal(PromptPreset.Lean, cfg.Preset);
        Assert.Equal(PromptSeparator.Nerd, cfg.Separator);
        Assert.False(cfg.TwoLine);
        Assert.False(cfg.TransientPrompt);
        Assert.False(cfg.RightPrompt);
        Assert.Equal(TimeFormat.None, cfg.TimeFormat);
        Assert.Equal(ColorPreference.Auto, cfg.ColorMode);
        Assert.Equal(2000, cfg.DurationThresholdMs);
        Assert.Equal(50, cfg.WaitBudgetMs);
        Assert.Empty(cfg.Colors);

        string all = string.Join("\n", cfg.Warnings);
        foreach (string key in new[]
        {
            "W10K_PRESET", "W10K_SEPARATOR", "W10K_HEIGHT", "W10K_TRANSIENT", "W10K_RIGHT_PROMPT",
            "W10K_TIME", "W10K_COLOR_MODE", "W10K_DURATION_THRESHOLD", "W10K_WAIT_BUDGET",
            "W10K_COLOR_DIR", "W10K_COLOR_CLEAN",
        })
            Assert.Contains(key, all);
    }

    [Fact]
    public void EmptyAndWhitespace_AreTreatedAsUnset_WithoutWarnings()
    {
        var cfg = From(
            ("W10K_PRESET", "   "),
            ("W10K_LEFT_ITEMS", ""),
            ("W10K_COLOR_DIR", "  "));
        Assert.Equal(PromptPreset.Lean, cfg.Preset);
        Assert.Null(cfg.LeftItems);
        Assert.Empty(cfg.Colors);
        Assert.Empty(cfg.Warnings);
    }

    [Fact]
    public void ColorOverrides_ParseEverySyntax()
    {
        var cfg = From(
            ("W10K_COLOR_DIR", "#112233"),
            ("W10K_COLOR_CLEAN", "76"),
            ("W10K_COLOR_DIRTY", "ansi:3"),
            ("W10K_COLOR_CONFLICT", "theme:1"),
            ("W10K_COLOR_STAGED", "240"),
            ("W10K_COLOR_UNSTAGED", "#AABBCC"),
            ("W10K_COLOR_UNTRACKED", "16"),
            ("W10K_COLOR_OK", "255"),
            ("W10K_COLOR_FAIL", "none"),
            ("W10K_COLOR_DURATION", "default"),
            ("W10K_COLOR_TIME", "66"),
            ("W10K_COLOR_RIBBON", "238"),
            ("W10K_COLOR_BLOCK_TEXT", "#FFFFFF"),
            ("W10K_COLOR_DIR_TEXT", "#000000"),
            ("W10K_COLOR_SEPARATOR", "246"));

        Assert.Equal(PromptColor.FromRgb(0x11, 0x22, 0x33), cfg.Colors[ColorRole.Dir]);
        Assert.Equal(PromptColor.Xterm(76), cfg.Colors[ColorRole.Clean]);
        Assert.Equal(PromptColor.Theme(3), cfg.Colors[ColorRole.Dirty]);
        Assert.Equal(PromptColor.Theme(1), cfg.Colors[ColorRole.Conflict]);
        Assert.Equal(PromptColor.Xterm(240), cfg.Colors[ColorRole.Staged]);
        Assert.Equal(PromptColor.FromRgb(0xAA, 0xBB, 0xCC), cfg.Colors[ColorRole.Unstaged]);
        Assert.Equal(PromptColor.Xterm(16), cfg.Colors[ColorRole.Untracked]);
        Assert.Equal(PromptColor.Xterm(255), cfg.Colors[ColorRole.Ok]);
        Assert.False(cfg.Colors.ContainsKey(ColorRole.Fail));
        Assert.False(cfg.Colors.ContainsKey(ColorRole.Duration));
        Assert.Equal(PromptColor.Xterm(66), cfg.Colors[ColorRole.Time]);
        Assert.Equal(PromptColor.Xterm(238), cfg.Colors[ColorRole.Ribbon]);
        Assert.Equal(PromptColor.FromRgb(255, 255, 255), cfg.Colors[ColorRole.BlockText]);
        Assert.Equal(PromptColor.FromRgb(0, 0, 0), cfg.Colors[ColorRole.DirText]);
        Assert.Equal(PromptColor.Xterm(246), cfg.Colors[ColorRole.Separator]);
        Assert.Empty(cfg.Warnings);
    }

    [Fact]
    public void ColorParser_RejectsInvalidAndRangeViolations()
    {
        Assert.False(PromptColor.TryParse("15", out _, out _));
        Assert.False(PromptColor.TryParse("256", out _, out _));
        Assert.False(PromptColor.TryParse("ansi:8", out _, out _));
        Assert.False(PromptColor.TryParse("theme:9", out _, out _));
        Assert.False(PromptColor.TryParse("#12345", out _, out _));
        Assert.False(PromptColor.TryParse("#GGGGGG", out _, out _));
        Assert.False(PromptColor.TryParse("abcdef", out _, out _));
        Assert.False(PromptColor.TryParse(null, out _, out _));

        // Explicit "no override": parsed as ignored, not as an error.
        Assert.False(PromptColor.TryParse("none", out _, out bool noneIgnored));
        Assert.True(noneIgnored);
        Assert.False(PromptColor.TryParse("default", out _, out bool defaultIgnored));
        Assert.True(defaultIgnored);
        Assert.True(PromptColor.TryParse("#A1B2C3", out PromptColor rgb, out _));
        Assert.Equal(PromptColor.FromRgb(0xA1, 0xB2, 0xC3), rgb);
    }

    [Fact]
    public void ColorPreference_Parser()
    {
        Assert.True(ColorSupport.TryParsePreference("truecolor", out ColorPreference tc));
        Assert.Equal(ColorPreference.TrueColor, tc);
        Assert.True(ColorSupport.TryParsePreference("256", out ColorPreference a256));
        Assert.Equal(ColorPreference.Ansi256, a256);
        Assert.True(ColorSupport.TryParsePreference("8", out ColorPreference a8));
        Assert.Equal(ColorPreference.Ansi8, a8);
        Assert.True(ColorSupport.TryParsePreference("auto", out ColorPreference auto));
        Assert.Equal(ColorPreference.Auto, auto);
        Assert.False(ColorSupport.TryParsePreference("bogus", out _));
        Assert.False(ColorSupport.TryParsePreference("", out _));
    }

    [Fact]
    public void Style_WithColors_OverridesRolesRibbonAndSeparator()
    {
        var overrides = new Dictionary<ColorRole, PromptColor>
        {
            [ColorRole.Dir] = PromptColor.FromRgb(1, 2, 3),
            [ColorRole.Ok] = PromptColor.Theme(2),
            [ColorRole.Ribbon] = PromptColor.Xterm(235),
            [ColorRole.BlockText] = PromptColor.Xterm(250),
            [ColorRole.DirText] = PromptColor.Xterm(251),
            [ColorRole.Separator] = PromptColor.Xterm(240),
        };

        var lean = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd).WithColors(overrides);
        Assert.Equal(PromptColor.FromRgb(1, 2, 3), lean.DirFg);
        Assert.Equal(PromptColor.Theme(2), lean.OkFg);
        Assert.Null(lean.SharedBackground); // RIBBON only applies to shared-ribbon presets
        Assert.Equal(PromptColor.Xterm(250), lean.BlockText);
        Assert.Equal(PromptColor.Xterm(251), lean.DirBlockText);
        Assert.Equal(PromptColor.Xterm(66), lean.TimeFg);

        var classic = PromptStyle.ForPreset(PromptPreset.Classic, PromptSeparator.Nerd).WithColors(overrides);
        Assert.Equal(PromptColor.Xterm(235), classic.SharedBackground);
        Assert.Equal(PromptColor.Xterm(240), classic.SeparatorColor);
        string block = classic.Block("x", PromptColor.Xterm(31));
        Assert.Contains(classic.Fg(PromptColor.Xterm(240)) + "\uE0B1", block);
    }

    [Fact]
    public void ColorOverrides_ReachRenderedPromptInActiveColorMode()
    {
        var cfg = new W10kConfig
        {
            Preset = PromptPreset.Lean,
            RightPrompt = false,
            Colors = new Dictionary<ColorRole, PromptColor> { [ColorRole.Dir] = PromptColor.FromRgb(17, 34, 51) },
        };
        using var eng = MakeEngine(cfg, ColorMode.TrueColor);
        string s = eng.RenderPreview(100);
        Assert.Contains("\x1b[38;2;17;34;51m", s);

        // The same override goes through the active color depth (256 and 8 modes).
        using var eng256 = MakeEngine(cfg, ColorMode.Ansi256);
        string s256 = eng256.RenderPreview(100);
        Assert.Contains("\x1b[38;5;", s256);
        Assert.DoesNotContain("\x1b[38;2;", s256, StringComparison.Ordinal);
    }

    [Fact]
    public void Layout_Defaults_FollowRightPromptAndHeight()
    {
        using var plain = MakeEngine(new W10kConfig());
        Assert.Equal(new[] { "dir", "git", "duration", "time", "status" }, plain.GetLeftItems());
        Assert.Empty(plain.GetRightItems());

        using var right = MakeEngine(new W10kConfig { RightPrompt = true });
        Assert.Equal(new[] { "dir", "git", "status" }, right.GetLeftItems());
        Assert.Equal(new[] { "duration", "time" }, right.GetRightItems());

        using var twoLine = MakeEngine(new W10kConfig { TwoLine = true, RightPrompt = true });
        Assert.Equal(new[] { "dir", "git", "duration", "time", "newline", "status" }, twoLine.GetLeftItems());
        Assert.Empty(twoLine.GetRightItems());
    }

    [Fact]
    public void RenderPreview_TwoLine_DefaultBreaksBeforeSign()
    {
        using var eng = MakeEngine(new W10kConfig { TwoLine = true });
        string plain = Plain(eng.RenderPreview(100));
        string[] lines = plain.Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("❯ ", lines[1]);
        Assert.Contains("demo", lines[0]);
    }

    [Fact]
    public void RenderPreview_ExplicitLists_OwnOrderAndShowRightPrompt()
    {
        var cfg = new W10kConfig
        {
            LeftItems = new[] { "time", "dir" },
            RightItems = new[] { "duration" },
            TimeFormat = TimeFormat.Hour24,
            DurationThresholdMs = 1000,
        };
        using var eng = MakeEngine(cfg);
        string plain = Plain(eng.RenderPreview(100));
        int time = plain.IndexOf("16:23:42", StringComparison.Ordinal);
        int dir = plain.IndexOf("demo", StringComparison.Ordinal);
        Assert.True(time >= 0 && dir > time, "explicit left order: time before dir");
        Assert.Contains("3s", plain); // explicit non-empty right list shows the right prompt
        Assert.Equal(new[] { "time", "dir" }, eng.GetLeftItems());
        Assert.Equal(new[] { "duration" }, eng.GetRightItems());
    }

    [Fact]
    public void RenderPreview_UnknownItem_OmittedAndReported()
    {
        var cfg = new W10kConfig
        {
            LeftItems = new[] { "dir", "nope" },
            RightItems = new[] { "mystery" },
        };
        using var eng = MakeEngine(cfg);
        string s = Plain(eng.RenderPreview(100));
        Assert.Contains("demo", s);
        Assert.DoesNotContain("nope", s);
        Assert.DoesNotContain("mystery", s);
        var warnings = eng.GetLayoutWarnings();
        Assert.Contains(warnings, w => w.Contains("W10K_LEFT_ITEMS") && w.Contains("nope"));
        Assert.Contains(warnings, w => w.Contains("W10K_RIGHT_ITEMS") && w.Contains("mystery"));
    }

    [Fact]
    public void RegisteredItems_AreNotReportedAsUnknown()
    {
        var cfg = new W10kConfig { LeftItems = new[] { "syncitem" }, RightItems = new[] { "cmditem" } };
        using var eng = MakeEngine(cfg);
        eng.RegisterCustomItem("syncitem", _ => new CustomItemResult("S"));
        eng.RegisterCommandItem("cmditem", new CommandItemDescriptor { Command = "pwsh", Arguments = "-NoProfile -Command \"Write-Output x\"" });
        Assert.Empty(eng.GetLayoutWarnings());
        Assert.Null(eng.GetCommandItemDiagnostics()[0].LastError);
    }

    [Fact]
    public void FromEnvironment_ProcessValueWinsOverPersistedFallback()
    {
        string? previous = Environment.GetEnvironmentVariable("W10K_PRESET");
        try
        {
            Environment.SetEnvironmentVariable("W10K_PRESET", "classic");
            Assert.Equal(PromptPreset.Classic, W10kConfig.FromEnvironment(k => k == "W10K_PRESET" ? "rainbow" : null).Preset);

            Environment.SetEnvironmentVariable("W10K_PRESET", null);
            Assert.Equal(PromptPreset.Rainbow, W10kConfig.FromEnvironment(k => k == "W10K_PRESET" ? "rainbow" : null).Preset);
        }
        finally { Environment.SetEnvironmentVariable("W10K_PRESET", previous); }
    }
}
