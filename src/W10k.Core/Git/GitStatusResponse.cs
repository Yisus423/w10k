namespace W10k.Git;

/// <summary>
/// One gitstatusd response. Field order mirrors gitstatus.cc:96-177.
/// </summary>
public sealed record GitStatusResponse
{
    public string RequestId { get; init; } = "";
    public bool HasRepo { get; init; }
    public string WorkDir { get; init; } = "";
    public string HeadOid { get; init; } = "";
    public string LocalBranch { get; init; } = "";
    public string RemoteBranch { get; init; } = "";
    public string RemoteName { get; init; } = "";
    public string RemoteUrl { get; init; } = "";
    public string RepoState { get; init; } = "";
    public int IndexSize { get; init; }
    public int NumStaged { get; init; }
    public int NumUnstaged { get; init; }
    public int NumConflicted { get; init; }
    public int NumUntracked { get; init; }
    public int Ahead { get; init; }
    public int Behind { get; init; }
    public int NumStashes { get; init; }
    public string Tag { get; init; } = "";
    public int NumUnstagedDeleted { get; init; }
    public int NumStagedNew { get; init; }
    public int NumStagedDeleted { get; init; }
    public string PushRemoteName { get; init; } = "";
    public string PushRemoteUrl { get; init; } = "";
    public int PushAhead { get; init; }
    public int PushBehind { get; init; }
    public int NumSkipWorktree { get; init; }
    public int NumAssumeUnchanged { get; init; }
    public string CommitEncoding { get; init; } = "";
    public string CommitSummary { get; init; } = "";
}