using W10k.Git;
using Xunit;

namespace W10k.Core.Tests;

// S7: GitSegment must show real counts, so the daemon has to be told to count
// beyond gitstatusd's icon-only default cap of 1.
public class GitStatusClientTests
{
    [Fact]
    public void BuildArgs_DefaultLimits_RaiseFactoryCapOfOne()
    {
        var args = GitStatusClient.BuildArgs();

        Assert.Contains("--num-threads", args);
        int i = System.Array.IndexOf(args, "--max-num-untracked");
        Assert.True(i >= 0, "expected --max-num-untracked");
        Assert.NotEqual("1", args[i + 1]);
    }

    [Fact]
    public void BuildArgs_PassesEveryLimit()
    {
        var args = GitStatusClient.BuildArgs(4, new GitStatusLimits(11, 22, 33, 44));

        Assert.Equal("4", args[System.Array.IndexOf(args, "--num-threads") + 1]);
        Assert.Equal("11", args[System.Array.IndexOf(args, "--max-num-staged") + 1]);
        Assert.Equal("22", args[System.Array.IndexOf(args, "--max-num-unstaged") + 1]);
        Assert.Equal("33", args[System.Array.IndexOf(args, "--max-num-conflicted") + 1]);
        Assert.Equal("44", args[System.Array.IndexOf(args, "--max-num-untracked") + 1]);
    }
}