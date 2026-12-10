using System.Text;

namespace W10k.Git;

/// <summary>Encodes/decodes the gitstatusd stdio protocol (see S12).</summary>
public static class GitStatusProtocol
{
    public const char FieldSeparator = '\x1f';
    public const char RecordSeparator = '\x1e';

    public static string BuildRequest(string requestId, string directory, bool fromDotGit = false, bool includeDiff = true)
    {
        if (requestId is null) throw new ArgumentNullException(nameof(requestId));
        if (directory is null) throw new ArgumentNullException(nameof(directory));
        if (requestId.IndexOfAny(new[] { FieldSeparator, RecordSeparator }) >= 0)
            throw new ArgumentException("Request id must not contain protocol separators.", nameof(requestId));
        if (directory.IndexOfAny(new[] { FieldSeparator, RecordSeparator }) >= 0)
            throw new ArgumentException("Directory must not contain protocol separators.", nameof(directory));

        var sb = new StringBuilder(requestId.Length + directory.Length + 4);
        sb.Append(requestId).Append(FieldSeparator);
        if (fromDotGit) sb.Append(':');
        sb.Append(directory);
        if (!includeDiff) sb.Append(FieldSeparator).Append('0');
        sb.Append(RecordSeparator);
        return sb.ToString();
    }

    public static GitStatusResponse? Parse(string record)
    {
        if (string.IsNullOrEmpty(record)) return null;

        // A single transport read may contain the record separator; keep only the first record.
        int rec = record.IndexOf(RecordSeparator);
        if (rec >= 0) record = record[..rec];

        var f = record.Split(FieldSeparator);
        if (f.Length < 2) return null;

        string id = f[0];
        string status = f[1].Trim();
        bool hasRepo = status == "1";
        if (!hasRepo) return new GitStatusResponse { RequestId = id, HasRepo = false };

        string At(int i) => i < f.Length ? f[i] : "";
        int Num(int i) => int.TryParse(At(i), out int v) ? v : 0;

        return new GitStatusResponse
        {
            RequestId = id,
            HasRepo = true,
            WorkDir = At(2),
            HeadOid = At(3),
            LocalBranch = At(4),
            RemoteBranch = At(5),
            RemoteName = At(6),
            RemoteUrl = At(7),
            RepoState = At(8),
            IndexSize = Num(9),
            NumStaged = Num(10),
            NumUnstaged = Num(11),
            NumConflicted = Num(12),
            NumUntracked = Num(13),
            Ahead = Num(14),
            Behind = Num(15),
            NumStashes = Num(16),
            Tag = At(17),
            NumUnstagedDeleted = Num(18),
            NumStagedNew = Num(19),
            NumStagedDeleted = Num(20),
            PushRemoteName = At(21),
            PushRemoteUrl = At(22),
            PushAhead = Num(23),
            PushBehind = Num(24),
            NumSkipWorktree = Num(25),
            NumAssumeUnchanged = Num(26),
            CommitEncoding = At(27),
            CommitSummary = At(28),
        };
    }
}