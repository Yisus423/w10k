using System.Text.RegularExpressions;
using W10k.Git;
using W10k.Segments;
using Xunit;

namespace W10k.Core.Tests;

// S7: the prompt is built from independent segments (Directory, Git, Duration, Status).
public class SegmentsTests
{
    [Fact]
    public void Directory_ShortensMiddleComponents()
        => Assert.Equal("~/p/w/e2e/pty",
            DirectorySegment.ShortenPath(@"C:\Users\jesus\proyectos\w10k\e2e\pty", @"C:\Users\jesus"));

    [Fact]
    public void Directory_KeepsLastTwoComponents()
        => Assert.Equal("~/proyectos/w10k",
            DirectorySegment.ShortenPath(@"C:\Users\jesus\proyectos\w10k", @"C:\Users\jesus"));

    [Fact]
    public void Directory_OutsideHome_KeepsDrive()
        => Assert.Equal("D:/x/y", DirectorySegment.ShortenPath(@"D:\x\y", @"C:\Users\jesus"));

    [Fact]
    public void Git_ShowsBranchAndRealCounts()
    {
        var ctx = new PromptContext
        {
            Cwd = @"C:\repo",
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumUnstaged = 3, NumUntracked = 5, Ahead = 2, Behind = 1 }
        };
        string text = Plain(new GitSegment().Render(ctx)!);
        Assert.Contains("main", text);
        Assert.Contains("↑2", text);
        Assert.Contains("↓1", text);
        Assert.Contains("!3", text);
        Assert.Contains("?5", text);
    }

    [Fact]
    public void Git_MarksCountAtCapWithPlus()
    {
        var ctx = new PromptContext
        {
            Cwd = @"C:\repo",
            Limits = new GitStatusLimits(99, 99, 99, 99),
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumUntracked = 99 }
        };
        Assert.Contains("?99+", Plain(new GitSegment().Render(ctx)!));
    }

    [Fact]
    public void Git_Rainbow_IsOneSemanticBlock()
    {
        var ctx = new PromptContext
        {
            Cwd = @"C:\repo",
            Style = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd),
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumStaged = 2, NumUnstaged = 3, NumUntracked = 4 }
        };
        string s = new GitSegment().Render(ctx)!;
        string plain = Plain(s);
        Assert.Contains("main", plain);
        Assert.Contains("+2", plain);
        Assert.Contains("!3", plain);
        Assert.Contains("?4", plain);
        // p10k Rainbow: one VCS block, not one block per counter.
        Assert.Single(Regex.Matches(s, "\x1b\\[4[0-7]m").Cast<Match>());
        // Dirty repo uses the theme's yellow background (ANSI 3) and black text (ANSI 0).
        Assert.Contains("\x1b[43m", s);
        Assert.Contains("\x1b[30m", s);
    }

    [Fact]
    public void Git_Rainbow_CleanRepoUsesGreenBlock()
    {
        var ctx = new PromptContext
        {
            Cwd = @"C:\repo",
            Style = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd),
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main" }
        };
        string s = new GitSegment().Render(ctx)!;
        Assert.Contains("\x1b[42m", s); // theme green (ANSI 2)
        Assert.DoesNotContain("\x1b[43m", s);
    }

    [Fact]
    public void Git_Rainbow_UntrackedOnlyKeepsGreenBlock()
    {
        var ctx = new PromptContext
        {
            Cwd = @"C:\repo",
            Style = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd),
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumUntracked = 4 }
        };
        string s = new GitSegment().Render(ctx)!;
        Assert.Contains("\x1b[42m", s); // theme green (ANSI 2)
        Assert.DoesNotContain("\x1b[43m", s);
        Assert.Contains("?4", Plain(s));
    }

    [Fact]
    public void Git_Classic_BranchStaysGreenOnModifiedRepo()
    {
        var ctx = new PromptContext
        {
            Cwd = @"C:\repo",
            Style = PromptStyle.ForPreset(PromptPreset.Classic, PromptSeparator.Nerd),
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumStaged = 2, NumUntracked = 1 }
        };
        string s = new GitSegment().Render(ctx)!;
        int yellow = s.IndexOf("\x1b[38;2;215;175;0m", StringComparison.Ordinal);
        int green = s.IndexOf("\x1b[38;2;95;215;0m", StringComparison.Ordinal); // 76
        int blue = s.IndexOf("\x1b[38;2;0;175;255m", StringComparison.Ordinal);
        int main = s.IndexOf("main", StringComparison.Ordinal);
        Assert.True(green >= 0 && green < main, "branch is green");
        Assert.True(yellow > main, "+2 is yellow");
        Assert.True(blue > yellow, "?1 is blue");
    }

    [Fact]
    public void Git_Classic_UsesSharedRibbonWithColouredText()
    {
        var style = PromptStyle.ForPreset(PromptPreset.Classic, PromptSeparator.Nerd);
        Assert.True(style.Powerline);
        Assert.True(style.SharedBlock);
        var ctx = new PromptContext
        {
            Cwd = @"C:\repo",
            Style = style,
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumStaged = 2 }
        };
        string s = new GitSegment().Render(ctx)!;
        Assert.Contains("\x1b[48;2;68;68;68m", s);
        Assert.Contains("\x1b[38;2;215;175;0m", s); // modified/staged yellow text
        Assert.Contains("\uE0B1", s);                 // thin separator between same-background pieces
    }

    [Fact]
    public void Duration_PowerlineStylesUseBlocks()
    {
        var ctx = new PromptContext
        {
            Cwd = @"C:\repo",
            DurationMs = 3200,
            DurationThresholdMs = 2000,
            Style = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd),
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main" }
        };
        string inline = new DurationSegment().Render(ctx)!;
        Assert.Contains("\x1b[43m", inline); // theme yellow block
        Assert.Contains("3s", Plain(inline));
        string right = new DurationSegment().RenderRight(ctx)!;
        Assert.StartsWith("\x1b[33m\uE0B2", right);
        Assert.Contains("3s", Plain(right));
    }

    [Fact]
    public void Git_NoRepo_RendersNothing()
    {
        var ctx = new PromptContext { Cwd = @"C:\x", Git = new GitStatusResponse { HasRepo = false } };
        Assert.Null(new GitSegment().Render(ctx));
    }

    [Fact]
    public void Duration_OnlyAboveThreshold()
    {
        Assert.Null(new DurationSegment().Render(new PromptContext { Cwd = "x", DurationMs = 1999, DurationThresholdMs = 2000 }));
        Assert.Contains("2s", Plain(new DurationSegment().Render(new PromptContext { Cwd = "x", DurationMs = 2000, DurationThresholdMs = 2000 })!));
    }

    [Fact]
    public void Duration_FormatsLikeP10kAndTide()
    {
        // Rounded whole seconds with the units that carry value; no milliseconds, no parens.
        Assert.Equal("3s", DurationSegment.Format(3200));
        Assert.Equal("2s", DurationSegment.Format(2000));
        Assert.Equal("5s", DurationSegment.Format(4567));
        Assert.Equal("1m 5s", DurationSegment.Format(65000));
        Assert.Equal("7m 37s", DurationSegment.Format(456700));
        Assert.Equal("1h 0m 0s", DurationSegment.Format(3600000));
        Assert.Equal("1h 16m 7s", DurationSegment.Format(4567000));
        Assert.Equal("1d 1h 1m 1s", DurationSegment.Format(90061000));
        string plain = Plain(new DurationSegment().Render(new PromptContext { Cwd = "x", DurationMs = 3200, DurationThresholdMs = 2000 })!);
        Assert.DoesNotContain("ms", plain);
        Assert.DoesNotContain("(", plain);
        Assert.EndsWith(" 3s", plain);
    }

    [Fact]
    public void Time_OnlyWhenEnabled_Formats12And24()
    {
        var at = new DateTime(2026, 12, 17, 16, 23, 42);
        Assert.Null(new TimeSegment().Render(new PromptContext { Cwd = "x", Now = at, TimeFormat = TimeFormat.None }));

        var h24 = new PromptContext { Cwd = "x", Now = at, TimeFormat = TimeFormat.Hour24 };
        Assert.Equal(" 16:23:42", Plain(new TimeSegment().Render(h24)!));

        var h12 = new PromptContext { Cwd = "x", Now = at, TimeFormat = TimeFormat.Hour12 };
        Assert.Equal(" 04:23:42 PM", Plain(new TimeSegment().Render(h12)!));

        // 12-hour clock: midnight is 12 AM, noon is 12 PM.
        Assert.Equal("12:05:09 AM", TimeSegment.Format(new DateTime(2026, 12, 17, 0, 5, 9), TimeFormat.Hour12));
        Assert.Equal("12:05:09 PM", TimeSegment.Format(new DateTime(2026, 12, 17, 12, 5, 9), TimeFormat.Hour12));
        Assert.Equal("00:05:09", TimeSegment.Format(new DateTime(2026, 12, 17, 0, 5, 9), TimeFormat.Hour24));
    }

    [Fact]
    public void Time_PowerlineUsesTimeBlock()
    {
        var ctx = new PromptContext
        {
            Cwd = "x",
            Now = new DateTime(2026, 12, 17, 16, 23, 42),
            TimeFormat = TimeFormat.Hour24,
            Style = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd),
        };
        string inline = new TimeSegment().Render(ctx)!;
        Assert.Contains("\x1b[47m", inline); // theme white block
        Assert.Contains("\x1b[30m", inline);
        Assert.Contains("16:23:42", Plain(inline));
        string right = new TimeSegment().RenderRight(ctx)!;
        Assert.StartsWith("\x1b[37m\uE0B2", right);
    }

    [Fact]
    public void RightPrompt_CombinesDurationAndTimePerStyle()
    {
        // Classic: one shared ribbon, thin left-pointing separator between duration and time.
        var classic = PromptStyle.ForPreset(PromptPreset.Classic, PromptSeparator.Nerd);
        string ribbon = classic.RightBlockRuns([("3s", classic.DurationFg), ("16:23:42", classic.TimeFg)]);
        Assert.Single(Regex.Matches(ribbon, "\x1b\\[48;").Cast<Match>());
        Assert.Contains("\uE0B3", ribbon);
        Assert.Contains("\x1b[38;2;168;168;168m 3s", ribbon); // 248
        Assert.Contains("\x1b[38;2;95;135;135m 16:23:42", ribbon); // 66

        // Rainbow: duration block then time block; the seam arrow is drawn on the previous bg.
        var rainbow = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd);
        string blocks = rainbow.RightBlockRuns([("3s", rainbow.DurationFg), ("16:23:42", rainbow.TimeFg)]);
        Assert.StartsWith("\x1b[33m\uE0B2", blocks);
        Assert.Contains("\x1b[43m", blocks);
        Assert.Contains("\x1b[37m\uE0B2", blocks);
        Assert.Contains("\x1b[47m", blocks);
        Assert.Equal(2, Regex.Matches(blocks, "\uE0B2").Count);
        Assert.Contains("16:23:42", Plain(blocks));

        // Lean: plain coloured runs separated by a space.
        var lean = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd);
        Assert.Equal(" 3s 16:23:42", Plain(lean.RightBlockRuns([("3s", lean.DurationFg), ("16:23:42", lean.TimeFg)])));

        // Pure: plain runs too; duration is theme yellow (p10k pure shows it above the threshold).
        var pure = PromptStyle.ForPreset(PromptPreset.Pure, PromptSeparator.Nerd);
        string pureText = pure.RightBlockRuns([("3s", pure.DurationFg), ("16:23:42", pure.TimeFg)]);
        Assert.Equal(" 3s 16:23:42", Plain(pureText));
        Assert.Contains("\x1b[33m 3s", pureText);
    }

    [Fact]
    public void Duration_PureShowsThemeYellowDuration()
    {
        var ctx = new PromptContext
        {
            Cwd = "x",
            DurationMs = 3200,
            DurationThresholdMs = 2000,
            Style = PromptStyle.ForPreset(PromptPreset.Pure, PromptSeparator.Nerd),
        };
        string d = new DurationSegment().Render(ctx)!;
        Assert.Contains("3s", Plain(d));
        Assert.Contains("\x1b[33m", d); // theme slot 3 (yellow) is basic SGR in every mode
    }

    [Fact]
    public void Engine_SameHistoryEntryClearsDuration()
    {
        // Enter on an empty line adds no history entry: the same id must not replay the time.
        string cache = Path.Combine(Path.GetTempPath(), "w10k-hist-" + Guid.NewGuid().ToString("N") + ".json");
        using var eng = new Engine("unused-root", store: new StatusCacheStore(cache));
        try
        {
            eng.SetHistory(7, 2216);
            Assert.Equal(2216, eng.LastDurationMs);
            eng.SetHistory(7, 2216);
            Assert.Equal(0, eng.LastDurationMs);
            eng.SetHistory(8, 1500);
            Assert.Equal(1500, eng.LastDurationMs);
            eng.SetHistory(0, 0);
            Assert.Equal(0, eng.LastDurationMs);
        }
        finally { if (File.Exists(cache)) File.Delete(cache); }
    }
    [Fact]
    public void Status_OneLineAndAscii_AndNeverInsertsNewline()
    {
        Assert.StartsWith(" ", Plain(new StatusSegment().Render(new PromptContext { Cwd = "x", Success = true })!));
        Assert.Contains("❯ ", Plain(new StatusSegment().Render(new PromptContext { Cwd = "x", Success = true })!));
        // S20: the line break moved to the 'newline' item; the status segment never inserts one.
        string twoLine = new StatusSegment().Render(new PromptContext { Cwd = "x", Success = true, TwoLine = true })!;
        Assert.StartsWith(" ", Plain(twoLine));
        Assert.DoesNotContain("\n", twoLine);
        Assert.Contains("> ", Plain(new StatusSegment().Render(new PromptContext { Cwd = "x", Success = true, Ascii = true })!));
    }

    private static string Plain(string s) => Regex.Replace(s, "\x1b\\[[0-9;]*m", "");
}