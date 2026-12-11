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
    public void Git_Powerline_PutsEveryPieceInABlock()
    {
        var ctx = new PromptContext
        {
            Cwd = @"C:\repo",
            Style = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd),
            Git = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumStaged = 2, NumUnstaged = 3 }
        };
        string s = new GitSegment().Render(ctx)!;
        string plain = Plain(s);
        Assert.Contains("main", plain);
        Assert.Contains("+2", plain);
        Assert.Contains("!3", plain);
        Assert.True(Regex.Matches(s, "\x1b\\[48;").Count >= 3, "branch and both counters need a background");
        // branchColor is also the dirty color; the branch must not be drawn in the same color as its bg.
        Assert.DoesNotContain("\x1b[48;2;255;175;0m\x1b[38;2;255;175;0m", s);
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
        Assert.Contains("2000ms", Plain(new DurationSegment().Render(new PromptContext { Cwd = "x", DurationMs = 2000, DurationThresholdMs = 2000 })!));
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