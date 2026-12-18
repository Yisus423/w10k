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
        Assert.Single(Regex.Matches(s, "\x1b\\[48;").Cast<Match>());
        // Dirty repo uses the modified yellow background and dark text inside the block.
        Assert.Contains("\x1b[48;2;230;180;80m", s);
        Assert.Contains("\x1b[38;2;19;23;33m", s);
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
        Assert.Contains("\x1b[48;2;170;217;76m", s);
        Assert.DoesNotContain("\x1b[48;2;230;180;80m", s);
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
        Assert.Contains("\x1b[48;2;170;217;76m", s);
        Assert.DoesNotContain("\x1b[48;2;230;180;80m", s);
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
        int green = s.IndexOf("\x1b[38;2;95;215;0m", StringComparison.Ordinal);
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
        Assert.Contains("\x1b[48;2;230;180;80m", inline);
        Assert.Contains("3s", Plain(inline));
        string right = new DurationSegment().RenderRight(ctx)!;
        Assert.StartsWith("\x1b[38;2;230;180;80m\uE0B2", right);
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
    public void Status_OneLineTwoLineAndAscii()
    {
        Assert.StartsWith(" ", Plain(new StatusSegment().Render(new PromptContext { Cwd = "x", Success = true })!));
        Assert.Contains("❯ ", Plain(new StatusSegment().Render(new PromptContext { Cwd = "x", Success = true })!));
        Assert.StartsWith("\n", Plain(new StatusSegment().Render(new PromptContext { Cwd = "x", Success = true, TwoLine = true })!));
        Assert.Contains("> ", Plain(new StatusSegment().Render(new PromptContext { Cwd = "x", Success = true, Ascii = true })!));
    }

    private static string Plain(string s) => Regex.Replace(s, "\x1b\\[[0-9;]*m", "");
}