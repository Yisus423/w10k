using W10k;
using W10k.Segments;
using Xunit;

namespace W10k.Core.Tests;

// S8: configure writes ~/.config/w10k/w10k.json and the prompt honors it.
public class ConfigTests
{
    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "w10k-config-" + Guid.NewGuid().ToString("N") + ".json");

    [Fact]
    public void Load_MissingFile_YieldsDefaults()
    {
        var cfg = W10kConfig.Load(TempPath());
        Assert.Equal(PromptPreset.Lean, cfg.Preset);
        Assert.Equal(PromptSeparator.Nerd, cfg.Separator);
        Assert.False(cfg.TwoLine);
        Assert.False(cfg.TransientPrompt);
        Assert.False(cfg.RightPrompt);
        Assert.Equal(TimeFormat.None, cfg.TimeFormat);
        Assert.Equal(ColorPreference.Auto, cfg.ColorMode);
        Assert.Equal(2000, cfg.DurationThresholdMs);
        Assert.Equal(50, cfg.WaitBudgetMs);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsEveryField()
    {
        string path = TempPath();
        try
        {
            var cfg = new W10kConfig
            {
                Preset = PromptPreset.Rainbow,
                Separator = PromptSeparator.Ascii,
                TwoLine = true,
                TransientPrompt = true,
                RightPrompt = true,
                TimeFormat = TimeFormat.Hour12,
                ColorMode = ColorPreference.Ansi256,
                DurationThresholdMs = 3000,
                WaitBudgetMs = 80,
            };
            cfg.Save(path);

            var loaded = W10kConfig.Load(path);

            Assert.Equal(PromptPreset.Rainbow, loaded.Preset);
            Assert.Equal(PromptSeparator.Ascii, loaded.Separator);
            Assert.True(loaded.TwoLine);
            Assert.True(loaded.TransientPrompt);
            Assert.True(loaded.RightPrompt);
            Assert.Equal(TimeFormat.Hour12, loaded.TimeFormat);
            Assert.Equal(ColorPreference.Ansi256, loaded.ColorMode);
            Assert.Equal(3000, loaded.DurationThresholdMs);
            Assert.Equal(80, loaded.WaitBudgetMs);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Save_WritesEnumsAsNames_NotNumbers()
    {
        string path = TempPath();
        try
        {
            new W10kConfig { Preset = PromptPreset.Rainbow }.Save(path);
            string json = File.ReadAllText(path);
            Assert.Contains("\"Rainbow\"", json);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Theory]
    [InlineData(ColorPreference.TrueColor)]
    [InlineData(ColorPreference.Ansi256)]
    [InlineData(ColorPreference.Ansi8)]
    public void ColorMode_RoundTripsAndWritesName(ColorPreference pref)
    {
        string path = TempPath();
        try
        {
            new W10kConfig { ColorMode = pref }.Save(path);
            Assert.Contains("\"ColorMode\": \"" + pref + "\"", File.ReadAllText(path));
            Assert.Equal(pref, W10kConfig.Load(path).ColorMode);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void RenderPreview_Ansi8Mode_EmitsBasicSgrOnly()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-8c-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { Preset = PromptPreset.Rainbow, RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg, colorMode: ColorMode.Ansi8);
        try
        {
            string s = eng.RenderPreview(100);
            Assert.Matches("\x1b\\[3[0-7]m", s);
            Assert.Matches("\x1b\\[4[0-7]m", s);
            Assert.DoesNotContain("\x1b[38;", s, StringComparison.Ordinal);
            Assert.DoesNotContain("\x1b[48;", s, StringComparison.Ordinal);
            Assert.Contains("3s", s);
            Assert.True(Ansi.VisibleLength(s) <= 100, $"visible {Ansi.VisibleLength(s)} > 100");
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void TimeFormat_RoundTripsAndWritesName()
    {
        string path = TempPath();
        try
        {
            new W10kConfig { TimeFormat = TimeFormat.Hour24 }.Save(path);
            Assert.Contains("\"Hour24\"", File.ReadAllText(path));
            Assert.Equal(TimeFormat.Hour24, W10kConfig.Load(path).TimeFormat);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void RenderPreview_ShowsCurrentTimeInP10kFormat()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-time-" + Guid.NewGuid().ToString("N") + ".json");
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: new W10kConfig());
        try
        {
            Assert.DoesNotContain("16:23:42", Plain(eng.RenderPreview(100)));

            // The wizard preview pins p10k's sample time: 16:23:42 / 04:23:42 PM.
            eng.ApplyConfig(new W10kConfig { TimeFormat = TimeFormat.Hour24 });
            Assert.Contains("16:23:42", Plain(eng.RenderPreview(100)));

            eng.ApplyConfig(new W10kConfig { TimeFormat = TimeFormat.Hour12 });
            Assert.Contains("04:23:42 PM", Plain(eng.RenderPreview(100)));
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderPreview_TimeFollowsRightPromptOrStaysInline()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-tpos-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000, TimeFormat = TimeFormat.Hour24 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            string s = eng.RenderPreview(100);
            string plain = Plain(s);
            int dur = plain.IndexOf("3s", StringComparison.Ordinal);
            int time = plain.IndexOf("16:23:42", StringComparison.Ordinal);
            Assert.True(dur >= 0 && time > dur, "right prompt shows duration then time");
            Assert.True(Ansi.VisibleLength(s) <= 100, $"visible {Ansi.VisibleLength(s)} > 100");

            // No right prompt: the time stays inline, before the prompt sign.
            eng.ApplyConfig(new W10kConfig { RightPrompt = false, TimeFormat = TimeFormat.Hour24 });
            string inline = Plain(eng.RenderPreview(100));
            int inlineTime = inline.IndexOf("16:23:42", StringComparison.Ordinal);
            Assert.True(inlineTime > 0 && inlineTime < inline.IndexOf('\u276f'), "inline time comes before the sign");
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    private static string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s, "\x1b\\[[0-9;]*m", "");

    [Fact]
    public void Load_UnknownPreset_FallsBackToDefaults_WithoutThrowing()
    {
        string path = TempPath();
        try
        {
            File.WriteAllText(path, "{ \"Version\": 1, \"Preset\": \"Nope\", \"Separator\": \"Nerd\" }");
            var cfg = W10kConfig.Load(path);
            Assert.Equal(PromptPreset.Lean, cfg.Preset);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Save_CreatesParentDirectory()
    {
        string dir = Path.Combine(Path.GetTempPath(), "w10k-cfg-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "sub", "w10k.json");
        try
        {
            new W10kConfig().Save(path);
            Assert.True(File.Exists(path));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void RenderConsole_ShowsProviderPath()
    {
        var cache = Path.Combine(Path.GetTempPath(), "w10k-rc-" + Guid.NewGuid().ToString("N") + ".json");
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: new W10kConfig());
        try
        {
            string s = eng.RenderConsole("Env:");
            Assert.Contains("Env:", s);
            Assert.DoesNotContain("unused-root", s);
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderPreview_HidesRightPromptWhenTooNarrow()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-nr-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            string s = eng.RenderPreview(20);
            Assert.DoesNotContain("3s", s);
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderPreview_CommandAfterSign_RightPromptAtEdge()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-pc-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            string s = eng.RenderPreview(100, "git status --short");
            string plain = System.Text.RegularExpressions.Regex.Replace(s, "\x1b\\[[0-9;]*m", "");
            // The command follows the sign, not the right prompt.
            int sign = plain.IndexOf('\u276f');
            int cmd = plain.IndexOf("git status --short");
            int dur = plain.IndexOf("3s");
            Assert.True(sign >= 0 && cmd > sign, "command must come after the sign");
            Assert.True(dur > cmd, "right prompt must come after the command");
            Assert.True(Ansi.VisibleLength(s) <= 100, $"visible {Ansi.VisibleLength(s)} > 100");
            Assert.DoesNotContain("3s)", plain.Substring(cmd, dur - cmd));
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderPreview_WithWidth_KeepsRightPromptInside()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-pw-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            string s = eng.RenderPreview(80);
            Assert.Contains("3s", s);
            Assert.True(Ansi.VisibleLength(s) <= 80, $"visible {Ansi.VisibleLength(s)} > 80");
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderTransient_IsJustTheSign()
    {
        var cache = Path.Combine(Path.GetTempPath(), "w10k-tr-" + Guid.NewGuid().ToString("N") + ".json");
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: new W10kConfig());
        try
        {
            string s = eng.RenderTransient();
            Assert.Contains("\u276f ", s);
            Assert.DoesNotContain("demo", s);
            Assert.DoesNotContain("main", s);
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RightPrompt_RendersDurationExactlyOnce()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-rp-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            // The right prompt only exists when there is room for it.
            string s = eng.RenderPreview(80);
            Assert.Contains("3s", s);
            int count = s.Split("3s").Length - 1;
            Assert.Equal(1, count);
        }
        finally
        {
            eng.Dispose();
            if (File.Exists(cache)) File.Delete(cache);
        }
    }

    [Fact]
    public void RenderPreview_RainbowUsesP10kBlocksAndStyledRightPrompt()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-rb-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { Preset = PromptPreset.Rainbow, RightPrompt = true, DurationThresholdMs = 1000 };
        // Explicit TrueColor: the assertions below read TrueColor SGR bytes, independent of the console.
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg, colorMode: ColorMode.TrueColor);
        try
        {
            string s = eng.RenderPreview(100);
            string plain = System.Text.RegularExpressions.Regex.Replace(s, "\x1b\\[[0-9;]*m", "");
            Assert.Contains("\x1b[44m", s);  // blue theme directory block (ANSI 4, adapts to scheme)
            Assert.Contains("\x1b[38;2;228;228;228m", s); // light path text (xterm 254)
            Assert.Contains("3s", plain);
            Assert.Contains("\x1b[33m\uE0B2", s); // right duration block with left cap (theme yellow 3)
            // Seamless transition: the directory arrow is drawn on the next block's yellow bg.
            Assert.Contains("\x1b[43m\x1b[34m\uE0B0", s);
            Assert.True(Ansi.VisibleLength(s) <= 100, $"visible {Ansi.VisibleLength(s)} > 100");
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderPreview_ClassicClosesTheSharedRibbon()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-cl-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { Preset = PromptPreset.Classic, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg, colorMode: ColorMode.TrueColor);
        try
        {
            string s = eng.RenderPreview(100, "git status --short");
            Assert.Contains("\x1b[48;2;68;68;68m", s);
            Assert.Contains("\uE0B1", s); // separator between same-background blocks
            // Exactly one closing powerline arrow survives after fixing the last block.
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(s, "\uE0B0").Cast<System.Text.RegularExpressions.Match>());
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderPreview_Ansi256Mode_Emits256SgrOnly()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-256-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { Preset = PromptPreset.Rainbow, RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg, colorMode: ColorMode.Ansi256);
        try
        {
            string s = eng.RenderPreview(100);
            // Rainbow's blocks are theme ANSI slots (basic SGR); its fixed roles use 256 indices.
            Assert.Contains("\x1b[44m", s);
            Assert.Contains("\x1b[38;5;254m", s);
            Assert.DoesNotContain(";2;", s, StringComparison.Ordinal);
            Assert.Contains("3s", s);
            Assert.True(Ansi.VisibleLength(s) <= 100, $"visible {Ansi.VisibleLength(s)} > 100");
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void Style_RainbowUsesPowerlineAndNerdGlyph()
    {
        var nerd = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd);
        Assert.True(nerd.Powerline);
        Assert.Equal("\uE0B0", nerd.SeparatorGlyph);

        var ascii = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Ascii);
        Assert.Equal(">", ascii.SeparatorGlyph);
    }

    [Fact]
    public void Style_ClassicUsesExactP10kPalette()
    {
        var c = PromptStyle.ForPreset(PromptPreset.Classic, PromptSeparator.Nerd);
        Assert.Equal("\uE0B0", c.SeparatorGlyph);
        Assert.Equal(PromptColor.Xterm(31), c.DirFg);
        Assert.Equal(PromptColor.Xterm(76), c.CleanFg);
        Assert.Equal(PromptColor.Xterm(178), c.DirtyFg);
        Assert.Equal(PromptColor.Xterm(196), c.ConflictFg);
        Assert.Equal(PromptColor.Xterm(39), c.UntrackedFg);
        Assert.Equal(PromptColor.Xterm(248), c.DurationFg);      // p10k-classic.zsh COMMAND_EXECUTION_TIME_FOREGROUND=248
        Assert.Equal(PromptColor.Xterm(66), c.TimeFg);
        Assert.Equal(PromptColor.Xterm(238), c.SharedBackground!.Value); // 238
    }

    [Fact]
    public void Style_LeanClassicRainbowPure_MatchP10kRoles()
    {
        // p10k wizard templates: lean/classic use fixed 256 indices; rainbow/pure use the
        // terminal theme's ANSI slots (so they adapt to the user's scheme instead of baking one).
        var lean = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd);
        Assert.Equal(PromptColor.Xterm(31), lean.DirFg);
        Assert.Equal(PromptColor.Xterm(76), lean.CleanFg);
        Assert.Equal(PromptColor.Xterm(178), lean.DirtyFg);
        Assert.Equal(PromptColor.Xterm(196), lean.ConflictFg);
        Assert.Equal(PromptColor.Xterm(178), lean.StagedFg);
        Assert.Equal(PromptColor.Xterm(178), lean.UnstagedFg);
        Assert.Equal(PromptColor.Xterm(39), lean.UntrackedFg);
        Assert.Equal(PromptColor.Xterm(76), lean.OkFg);
        Assert.Equal(PromptColor.Xterm(196), lean.FailFg);
        Assert.Equal(PromptColor.Xterm(101), lean.DurationFg);
        Assert.Equal(PromptColor.Xterm(66), lean.TimeFg);

        var rainbow = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd);
        Assert.Equal(PromptColor.Theme(4), rainbow.DirFg);        // blue dir block
        Assert.Equal(PromptColor.Theme(2), rainbow.CleanFg);      // green clean/untracked block
        Assert.Equal(PromptColor.Theme(3), rainbow.DirtyFg);      // yellow modified block
        Assert.Equal(PromptColor.Theme(1), rainbow.ConflictFg);   // red conflict count
        Assert.Equal(PromptColor.Theme(3), rainbow.DurationFg);   // yellow duration block
        Assert.Equal(PromptColor.Theme(7), rainbow.TimeFg);       // white time block
        Assert.Equal(PromptColor.Theme(0), rainbow.BlockText);    // black text on blocks
        Assert.Equal(PromptColor.Xterm(254), rainbow.DirBlockText);

        var pure = PromptStyle.ForPreset(PromptPreset.Pure, PromptSeparator.Nerd);
        Assert.Equal(PromptColor.Theme(4), pure.DirFg);
        Assert.Equal(PromptColor.Xterm(242), pure.CleanFg);       // grey=242
        Assert.Equal(PromptColor.Theme(5), pure.OkFg);            // magenta prompt char
        Assert.Equal(PromptColor.Theme(1), pure.FailFg);          // red prompt char
        Assert.Equal(PromptColor.Theme(3), pure.DurationFg);
        Assert.Equal(PromptColor.Xterm(242), pure.TimeFg);
        Assert.True(pure.ShowDuration);                            // p10k pure shows command_execution_time
    }

    [Fact]
    public void Style_LeanIsPlainAndPresetColorsDiffer()
    {
        var lean = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd);
        var rainbow = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd);
        Assert.False(lean.Powerline);
        Assert.NotEqual(lean.DirFg, rainbow.DirFg);
    }

    [Fact]
    public void Compose_RightPromptSavesAndRestoresCursorInRealPrompt()
    {
        string cache = TempPath();
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            var ctx = new PromptContext
            {
                Cwd = "C:\\work\\demo",
                Success = true,
                DurationMs = 3200,
                DurationThresholdMs = 1000,
                Style = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd),
            };
            // Real prompt: PSReadLine takes the cursor position after the prompt as the input
            // origin, so the right block must be drawn with the cursor saved and restored.
            string real = eng.Compose(ctx, 100, null, rightAtEdge: true);
            Assert.Contains(Ansi.SaveCursor, real, StringComparison.Ordinal);
            Assert.EndsWith(Ansi.RestoreCursor, real, StringComparison.Ordinal);
            Assert.Contains("3s", real);
            Assert.Equal(100, Ansi.VisibleLength(real));
            int save = real.IndexOf(Ansi.SaveCursor, StringComparison.Ordinal);
            int dur = real.IndexOf("3s", StringComparison.Ordinal);
            Assert.True(save >= 0 && dur > save, "right prompt must be drawn after the saved cursor");

            // Preview lays the right block out inline, without cursor movement.
            string preview = eng.Compose(ctx, 100, "git status");
            Assert.DoesNotContain(Ansi.SaveCursor, preview, StringComparison.Ordinal);
            Assert.DoesNotContain(Ansi.RestoreCursor, preview, StringComparison.Ordinal);
            Assert.Contains("3s", preview);
            Assert.True(Ansi.VisibleLength(preview) <= 100);
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }
}
