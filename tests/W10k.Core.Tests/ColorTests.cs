using W10k;
using W10k.Git;
using W10k.Segments;
using Xunit;

namespace W10k.Core.Tests;

// S14/S17/S18: color depth and p10k palette roles. Theme slots are always basic SGR;
// xterm indices become RGB in TrueColor, their index in Ansi256 and nearest basic in Ansi8.
public class ColorTests
{
    [Fact]
    public void Xterm256_MatchesCubeLevelsExactly()
    {
        // Lean/Classic colors sit on the 6x6x6 cube; they must map to their own index.
        Assert.Equal(74, Xterm256.Nearest(new Rgb(0x5f, 0xaf, 0xd7)));   // 0x5f,0xaf,0xd7
        Assert.Equal(16 + 36 * 2 + 6 * 4 + 2, Xterm256.Nearest(new Rgb(0x87, 0xd7, 0x87)));
        Assert.Equal(16 + 36 * 5 + 6 * 0 + 0, Xterm256.Nearest(new Rgb(0xff, 0x00, 0x00)));
        Assert.Equal(31, Xterm256.Nearest(new Rgb(0x00, 0x87, 0xaf)));   // Classic dir
    }

    [Fact]
    public void Xterm256_MatchesGrayRamp()
    {
        Assert.Equal(232, Xterm256.Nearest(new Rgb(0x08, 0x08, 0x08)));
        Assert.Equal(247, Xterm256.Nearest(new Rgb(0x9e, 0x9e, 0x9e)));
        Assert.Equal(255, Xterm256.Nearest(new Rgb(0xee, 0xee, 0xee)));
    }

    [Fact]
    public void Xterm256_NeverReturnsSystemColors()
    {
        // 0-15 are the user's terminal theme; the prompt must look the same everywhere.
        foreach (var c in new[] { new Rgb(0, 0, 0), new Rgb(255, 255, 255), new Rgb(0x88, 0x22, 0x11), new Rgb(0x59, 0xc2, 0xff) })
        {
            int i = Xterm256.Nearest(c);
            Assert.InRange(i, 16, 255);
        }
    }

    [Fact]
    public void Ansi256_EmitsIndexedSgr()
    {
        Assert.Equal("\x1b[38;5;74m", Ansi.Fg256(74));
        Assert.Equal("\x1b[48;5;234m", Ansi.Bg256(234));
        Assert.Equal(3, Ansi.VisibleLength("\x1b[38;5;74mabc\x1b[48;5;234m"));
    }

    [Fact]
    public void Ansi8_EmitsBasicSgr()
    {
        Assert.Equal("\x1b[34m", Ansi.Fg8(4));
        Assert.Equal("\x1b[42m", Ansi.Bg8(2));
        Assert.Equal(4, Ansi8.Nearest(Xterm256.Value(31)));  // Lean dir (31) -> blue
        Assert.Equal(2, Ansi8.Nearest(Xterm256.Value(76)));  // Lean clean (76) -> green
        Assert.Equal(3, Ansi8.Nearest(Xterm256.Value(178))); // Lean dirty/duration (178) -> yellow
        Assert.Equal(1, Ansi8.Nearest(Xterm256.Value(196))); // conflict (196) -> red
        Assert.Equal(6, Ansi8.Nearest(Xterm256.Value(66)));  // time (66) -> cyan
        Assert.Equal(7, Ansi8.Nearest(Xterm256.Value(242))); // Pure grey (242) -> white
        Assert.Equal(0, Ansi8.Nearest(new Rgb(0x13, 0x17, 0x21)));  // dark block text -> black
        Assert.Equal(2, Ansi8.Nearest(new Rgb(0xaa, 0xd9, 0x4c)));  // Rainbow lime -> green
    }

    [Fact]
    public void PromptStyle_Ansi8_UsesBasicSgrForEveryRole()
    {
        var style = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd, ColorMode.Ansi8);
        Assert.Equal(ColorMode.Ansi8, style.Mode);
        string block = style.Block("~/x", style.DirFg);
        Assert.Contains("\x1b[34m", block);
        Assert.DoesNotContain("\x1b[38;", block, StringComparison.Ordinal);
        Assert.DoesNotContain("\x1b[48;", block, StringComparison.Ordinal);
    }

    [Fact]
    public void PromptStyle_Ansi256_UsesIndicesForEveryRole()
    {
        var style = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd, ColorMode.Ansi256);
        Assert.Equal(ColorMode.Ansi256, style.Mode);
        string block = style.Block("~/x", style.DirFg);
        Assert.Contains("\x1b[38;5;31m", block);
        Assert.DoesNotContain(";2;", block, StringComparison.Ordinal);
        Assert.Equal(ColorMode.TrueColor, PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd).Mode);
        // Theme colors emit basic SGR in every mode: only the terminal knows their RGB.
        var rainbow = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd, ColorMode.Ansi256);
        Assert.Equal("\x1b[34m", rainbow.Fg(PromptColor.Theme(4)));
        Assert.Equal("\x1b[44m", rainbow.Bg(PromptColor.Theme(4)));
        Assert.Equal("\x1b[38;2;0;135;175m", PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd).Fg(PromptColor.Xterm(31)));
    }

    [Fact]
    public void Render_In256Mode_EmitsNoTrueColorAcrossSegments()
    {
        var git = new GitStatusResponse
        {
            HasRepo = true,
            LocalBranch = "main",
            Ahead = 1,
            NumStaged = 2,
            NumUnstaged = 3,
            NumUntracked = 4,
            NumConflicted = 1,
        };
        foreach (var preset in new[] { PromptPreset.Lean, PromptPreset.Classic, PromptPreset.Rainbow, PromptPreset.Pure })
        {
            var style = PromptStyle.ForPreset(preset, PromptSeparator.Nerd, ColorMode.Ansi256);
            var ctx = new PromptContext
            {
                Cwd = @"C:\work\demo",
                Success = false,
                DurationMs = 65000,
                DurationThresholdMs = 2000,
                TimeFormat = TimeFormat.Hour24,
                Now = new DateTime(2026, 12, 17, 16, 23, 42),
                Git = git,
                Style = style,
                Limits = new GitStatusLimits(),
            };
            string prompt = new DirectorySegment().Render(ctx)!
                + new GitSegment().Render(ctx)!
                + new DurationSegment().Render(ctx)!
                + new TimeSegment().Render(ctx)!
                + new StatusSegment().Render(ctx)!
                + style.RightBlockRuns([("5s", style.DurationFg), ("16:23:42", style.TimeFg)]);
            prompt = style.FinishLeftShared(style.JoinTransitions(prompt));
            Assert.Contains("\x1b[38;5;", prompt);
            Assert.DoesNotContain(";2;", prompt, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void JoinTransitions_WorksIn256Mode()
    {
        var style = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd, ColorMode.Ansi256);
        var ctx = new PromptContext
        {
            Cwd = @"C:\work\demo",
            DurationMs = 3200,
            DurationThresholdMs = 2000,
            Style = style,
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumStaged = 1 },
        };
        string dir = new DirectorySegment().Render(ctx)!;
        string git = new GitSegment().Render(ctx)!;
        string joined = style.JoinTransitions(dir + git);

        static string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s, "\x1b\\[[0-9;]*m", "");
        // The arrow moved but no text did; Rainbow's next block uses the theme slot (3 = yellow)
        // and the dir block's arrow is drawn on that bg with the theme blue foreground.
        Assert.Equal(Plain(dir + git), Plain(joined));
        Assert.Contains("\x1b[0m\x1b[43m\x1b[34m", joined);
        Assert.DoesNotContain(";2;", joined, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_In8ColorMode_EmitsOnlyBasicSgrAcrossPresets()
    {
        var git = new GitStatusResponse
        {
            HasRepo = true,
            LocalBranch = "main",
            Ahead = 1,
            NumStaged = 2,
            NumUnstaged = 3,
            NumUntracked = 4,
            NumConflicted = 1,
        };
        foreach (var preset in new[] { PromptPreset.Lean, PromptPreset.Classic, PromptPreset.Rainbow, PromptPreset.Pure })
        {
            var style = PromptStyle.ForPreset(preset, PromptSeparator.Nerd, ColorMode.Ansi8);
            var ctx = new PromptContext
            {
                Cwd = @"C:\work\demo",
                Success = false,
                DurationMs = 65000,
                DurationThresholdMs = 2000,
                TimeFormat = TimeFormat.Hour24,
                Now = new DateTime(2026, 12, 17, 16, 23, 42),
                Git = git,
                Style = style,
                Limits = new GitStatusLimits(),
            };
            string prompt = new DirectorySegment().Render(ctx)!
                + new GitSegment().Render(ctx)!
                + new DurationSegment().Render(ctx)!
                + new TimeSegment().Render(ctx)!
                + new StatusSegment().Render(ctx)!
                + style.RightBlockRuns([("5s", style.DurationFg), ("16:23:42", style.TimeFg)]);
            prompt = style.FinishLeftShared(style.JoinTransitions(prompt));
            Assert.Matches("\x1b\\[3[0-7]m", prompt);
            Assert.DoesNotContain("\x1b[38;", prompt, StringComparison.Ordinal);
            Assert.DoesNotContain("\x1b[48;", prompt, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void JoinTransitions_WorksIn8ColorMode()
    {
        var style = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd, ColorMode.Ansi8);
        var ctx = new PromptContext
        {
            Cwd = @"C:\work\demo",
            DurationMs = 3200,
            DurationThresholdMs = 2000,
            Style = style,
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumStaged = 1 },
        };
        string dir = new DirectorySegment().Render(ctx)!;
        string git = new GitSegment().Render(ctx)!;
        string joined = style.JoinTransitions(dir + git);

        static string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s, "\x1b\\[[0-9;]*m", "");
        Assert.Equal(Plain(dir + git), Plain(joined));
        Assert.Contains("\x1b[0m\x1b[43m\x1b[34m\uE0B0", joined); // arrow on modified (yellow) block bg
    }

    [Fact]
    public void Render_ThemePresetsKeepBasicThemeSgrInTrueColor()
    {
        var style = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd, ColorMode.TrueColor);
        var ctx = new PromptContext
        {
            Cwd = @"C:\work\demo",
            Success = true,
            DurationMs = 3200,
            DurationThresholdMs = 2000,
            Style = style,
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumStaged = 1 },
        };
        string dir = new DirectorySegment().Render(ctx)!;
        Assert.Contains("\x1b[44m", dir);          // theme blue bg (ANSI 4)
        Assert.Contains("\x1b[34m", dir);          // theme blue arrow after the block
        Assert.Contains("\x1b[38;2;228;228;228m", dir); // xterm 254 text stays 24-bit
        string git = new GitSegment().Render(ctx)!;
        Assert.Contains("\x1b[43m", git);          // dirty block uses theme yellow bg (ANSI 3)
        Assert.Contains("\x1b[30m", git);          // block text is theme black (ANSI 0)
        Assert.DoesNotContain("\x1b[38;5;", dir + git, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_LeanIn256_EmitsOnlyIndexedSgr()
    {
        var style = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd, ColorMode.Ansi256);
        var ctx = new PromptContext
        {
            Cwd = @"C:\work\demo",
            Success = true,
            DurationMs = 3200,
            DurationThresholdMs = 2000,
            TimeFormat = TimeFormat.Hour24,
            Now = new DateTime(2026, 12, 17, 16, 23, 42),
            Style = style,
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumStaged = 1 },
        };
        string prompt = new DirectorySegment().Render(ctx)!
            + new GitSegment().Render(ctx)!
            + new DurationSegment().Render(ctx)!
            + new TimeSegment().Render(ctx)!
            + new StatusSegment().Render(ctx)!;
        Assert.Contains("\x1b[38;5;31m", prompt);  // dir 31
        Assert.DoesNotMatch(@"\x1b\[(3[0-7]|4[0-7])m", prompt);
        Assert.DoesNotContain(";2;", prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("256", "truecolor", null, null, "wt", ColorMode.Ansi256)]
    [InlineData("256color", null, "xterm-256color", null, null, ColorMode.Ansi256)]
    [InlineData("8", null, "xterm-256color", null, "wt-session", ColorMode.Ansi8)]
    [InlineData("truecolor", null, "xterm-256color", null, null, ColorMode.TrueColor)]
    [InlineData(null, "truecolor", null, null, null, ColorMode.TrueColor)]
    [InlineData(null, "24bit", null, null, null, ColorMode.TrueColor)]
    [InlineData(null, null, "xterm-256color", null, "wt-session", ColorMode.TrueColor)]
    [InlineData(null, null, "xterm-256color", "vscode", null, ColorMode.TrueColor)]
    [InlineData(null, null, "xterm-256color", null, null, ColorMode.Ansi256)]
    [InlineData(null, null, null, null, null, ColorMode.Ansi256)]
    [InlineData("bogus", null, null, null, "wt-session", ColorMode.TrueColor)]
    public void ColorSupport_ResolvesFromEnvironment(string? forced, string? colorTerm, string? term, string? termProgram, string? wtSession, ColorMode expected)
        => Assert.Equal(expected, ColorSupport.Resolve(forced, colorTerm, term, termProgram, wtSession));

    [Theory]
    [InlineData(ColorPreference.TrueColor, null, null, "xterm-256color", null, null, ColorMode.TrueColor)]
    [InlineData(ColorPreference.Ansi256, null, null, "xterm-256color", null, "wt-session", ColorMode.Ansi256)]
    [InlineData(ColorPreference.Auto, null, null, "xterm-256color", null, "wt-session", ColorMode.TrueColor)]
    [InlineData(ColorPreference.Ansi256, "truecolor", null, "xterm-256color", null, null, ColorMode.TrueColor)]
    [InlineData(ColorPreference.TrueColor, "256", null, "xterm-256color", null, null, ColorMode.Ansi256)]
    [InlineData(ColorPreference.Ansi8, null, null, "xterm-256color", null, "wt-session", ColorMode.Ansi8)]
    [InlineData(ColorPreference.TrueColor, "8", null, "xterm-256color", null, null, ColorMode.Ansi8)]
    public void ColorSupport_PromptColorsPreference_ThenEnvForces(ColorPreference pref, string? forced, string? colorTerm, string? term, string? termProgram, string? wtSession, ColorMode expected)
        => Assert.Equal(expected, ColorSupport.Resolve(pref, forced, colorTerm, term, termProgram, wtSession));
}
