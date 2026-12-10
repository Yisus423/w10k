using System.Text;
using W10k.Git;

namespace W10k;

/// <summary>
/// Spike renderer: async-safe snapshot of git status + a p10k-style prompt.
/// The Git snapshot is a plain reference assignment, which is atomic on .NET,
/// so the background writer and the prompt thread never need a lock.
/// </summary>
public static class PromptEngine
{
    private static GitStatusResponse? _git;
    public static GitStatusResponse? Git
    {
        get => _git;
        set => _git = value;
    }

    public static long LastDurationMs { get; set; }

    /// <summary>Visible width of the rendered first line (for width/redraw diagnostics).</summary>
    public static int LastLine1Visible { get; private set; }

    /// <summary>Number of physical lines in the last render.</summary>
    public static int LastLineCount { get; private set; }

    public static string Render(bool success)
    {
        var sb = new StringBuilder(256);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var cwd = Environment.CurrentDirectory;

        sb.Append(Ansi.Fg(0x5f, 0xaf, 0xff)).Append(ShortenPath(home, cwd)).Append(Ansi.Reset);

        var git = Git;
        if (git is { HasRepo: true })
        {
            sb.Append(' ');
            sb.Append(Ansi.Fg(0x87, 0xd7, 0x87)).Append(git.LocalBranch).Append(Ansi.Reset);
            if (git.Ahead > 0) sb.Append(Ansi.Fg(0x87, 0xd7, 0x87)).Append(" ↑").Append(git.Ahead).Append(Ansi.Reset);
            if (git.Behind > 0) sb.Append(Ansi.Fg(0xd7, 0x87, 0x87)).Append(" ↓").Append(git.Behind).Append(Ansi.Reset);
            AppendDirty(sb, git);
        }

        long threshold = 2000;
        if (long.TryParse(Environment.GetEnvironmentVariable("W10K_SPIKE_DURATION"), out long d)) LastDurationMs = d;
        if (LastDurationMs >= threshold)
            sb.Append(Ansi.Fg(0xff, 0xd7, 0x87)).Append(" (").Append(LastDurationMs).Append("ms)").Append(Ansi.Reset);

        if (Environment.GetEnvironmentVariable("W10K_SPIKE_RIGHT") == "1")
        {
            string right = git is { HasRepo: true }
                ? Ansi.Fg(0x87, 0xaf, 0xd7) + (git.NumStaged > 0 ? "+" : "") + (git.NumUnstaged > 0 ? "!" : "") + (git.NumUntracked > 0 ? "?" : "") + Ansi.Reset
                : Ansi.Fg(0x80, 0x80, 0x80) + "~" + Ansi.Reset;

            int width = SafeWidth();
            int left = Ansi.VisibleLength(sb.ToString());
            int rlen = Ansi.VisibleLength(right);
            int pad = width - left - rlen;
            if (pad > 0) sb.Append(' ', pad).Append(right);
        }

        string sign = Environment.GetEnvironmentVariable("W10K_SPIKE_ASCII") == "1" ? "> " : "❯ ";
        string signColor = Ansi.Fg(
            success ? (byte)0x5f : (byte)0xe0,
            success ? (byte)0xd7 : (byte)0x5f,
            success ? (byte)0x87 : (byte)0x5f);

        if (Environment.GetEnvironmentVariable("W10K_SPIKE_SINGLE") == "1")
        {
            sb.Append(' ').Append(signColor).Append(sign).Append(Ansi.Reset);
            LastLine1Visible = Ansi.VisibleLength(sb.ToString());
            LastLineCount = 1;
            return sb.ToString();
        }

        LastLine1Visible = Ansi.VisibleLength(sb.ToString());
        sb.Append('\n').Append(signColor).Append(sign).Append(Ansi.Reset);
        LastLineCount = 2;
        return sb.ToString();
    }

    private static void AppendDirty(StringBuilder sb, GitStatusResponse g)
    {
        if (g.NumConflicted > 0) sb.Append(Ansi.Fg(0xff, 0x87, 0x87)).Append(" ✖").Append(g.NumConflicted).Append(Ansi.Reset);
        if (g.NumStaged > 0) sb.Append(Ansi.Fg(0x87, 0xd7, 0x87)).Append(" +").Append(g.NumStaged).Append(Ansi.Reset);
        if (g.NumUnstaged > 0) sb.Append(Ansi.Fg(0xff, 0xd7, 0x87)).Append(" !").Append(g.NumUnstaged).Append(Ansi.Reset);
        if (g.NumUntracked > 0) sb.Append(Ansi.Fg(0x87, 0xaf, 0xd7)).Append(" ?").Append(g.NumUntracked).Append(Ansi.Reset);
    }

    private static int SafeWidth()
    {
        try
        {
            int w = Console.WindowWidth;
            return w > 1 ? w : 80;
        }
        catch { return 80; }
    }

    private static string ShortenPath(string home, string cwd)
    {
        string p = cwd.Replace('\\', '/');
        string h = home.Replace('\\', '/');
        if (!string.IsNullOrEmpty(h) && p.StartsWith(h, StringComparison.OrdinalIgnoreCase))
            p = "~" + p[h.Length..];

        var parts = p.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 2) return p;

        for (int i = 0; i < parts.Length - 2; i++)
        {
            string s = parts[i];
            if (s.Length > 1 && s != "~" && !s.EndsWith(':'))
                parts[i] = s[..1];
        }
        return string.Join('/', parts);
    }
}