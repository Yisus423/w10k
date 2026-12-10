using W10k.Git;
using Xunit;

namespace W10k.Core.Tests;

public class GitStatusProtocolTests
{
    // S12: request = <id> \x1f [:] <dir> \x1f [0|1] \x1e
    [Fact]
    public void BuildRequest_Default_HasIdAndDir()
        => Assert.Equal("1\u001fC:\\repo\u001e", GitStatusProtocol.BuildRequest("1", "C:\\repo"));

    [Fact]
    public void BuildRequest_FromDotGit_PrefixesColon()
        => Assert.Equal("1\u001f:.git\u001e", GitStatusProtocol.BuildRequest("1", ".git", fromDotGit: true));

    [Fact]
    public void BuildRequest_WithoutDiff_AppendsZero()
        => Assert.Equal("1\u001fC:\\repo\u001f0\u001e", GitStatusProtocol.BuildRequest("1", "C:\\repo", includeDiff: false));

    // S12: id is an opaque string, echoed verbatim (handshake uses "}hello").
    [Fact]
    public void BuildRequest_KeepsOpaqueId()
        => Assert.StartsWith("}hello\u001f", GitStatusProtocol.BuildRequest("}hello", "/x"));

    [Fact]
    public void Parse_RepositoryResponse_MapsEveryField()
    {
        // 27 fields after status=1, in gitstatus.cc order.
        const string record =
            "7\u001f1\u001f/repo\u001fabc123\u001fmain\u001forigin/main\u001forigin\u001fhttps://x\u001fmerge" +
            "\u001f10\u001f2\u001f1\u001f0\u001f3\u001f4\u001f5\u001f1\u001fv1.0" +
            "\u001f0\u001f1\u001f1\u001forigin\u001fhttps://x\u001f2\u001f1\u001f0\u001f0\u001fUTF-8\u001ffix: thing\u001e";

        var r = GitStatusProtocol.Parse(record);

        Assert.NotNull(r);
        Assert.Equal("7", r!.RequestId);
        Assert.True(r.HasRepo);
        Assert.Equal("/repo", r.WorkDir);
        Assert.Equal("abc123", r.HeadOid);
        Assert.Equal("main", r.LocalBranch);
        Assert.Equal("origin/main", r.RemoteBranch);
        Assert.Equal("merge", r.RepoState);
        Assert.Equal(10, r.IndexSize);
        Assert.Equal(2, r.NumStaged);
        Assert.Equal(1, r.NumUnstaged);
        Assert.Equal(0, r.NumConflicted);
        Assert.Equal(3, r.NumUntracked);
        Assert.Equal(4, r.Ahead);
        Assert.Equal(5, r.Behind);
        Assert.Equal(1, r.NumStashes);
        Assert.Equal("v1.0", r.Tag);
        Assert.Equal(2, r.PushAhead);
        Assert.Equal(1, r.PushBehind);
        Assert.Equal("UTF-8", r.CommitEncoding);
        Assert.Equal("fix: thing", r.CommitSummary);
    }

    // S12: status 0 = not a repository / error.
    [Fact]
    public void Parse_NoRepository_KeepsIdAndFlagsNoRepo()
    {
        var r = GitStatusProtocol.Parse("9\u001f0\u001e");
        Assert.NotNull(r);
        Assert.Equal("9", r!.RequestId);
        Assert.False(r.HasRepo);
    }

    [Fact]
    public void Parse_ToleratesMissingTrailingRecordSeparator()
    {
        var r = GitStatusProtocol.Parse("9\u001f0");
        Assert.NotNull(r);
        Assert.False(r!.HasRepo);
    }
}