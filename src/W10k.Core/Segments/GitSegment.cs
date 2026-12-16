using System.Text;
using W10k.Git;

namespace W10k.Segments;

/// <summary>Branch, ahead/behind, repo state and dirty counts (S7).</summary>
public sealed class GitSegment : IPromptSegment
{
    public string? Render(PromptContext ctx)
    {
        var g = ctx.Git;
        // Never render another directory's state: no repo means no segment.
        if (g is not { HasRepo: true }) return null;

        var s = ctx.Style;
        bool modified = g.NumStaged + g.NumUnstaged + g.NumConflicted > 0;
        bool anyChange = modified || g.NumUntracked > 0;
        Rgb branchColor = g.NumConflicted > 0 ? s.ConflictFg : anyChange ? s.DirtyFg : s.CleanFg;

        // ASCII mode is a promise: a console that cannot carry Unicode still gets a usable prompt.
        string up = ctx.Ascii ? "^" : "\u2191";
        string down = ctx.Ascii ? "v" : "\u2193";
        string branchText = g.LocalBranch;
        if (g.Ahead > 0) branchText += " " + up + g.Ahead;
        if (g.Behind > 0) branchText += " " + down + g.Behind;
        if (g.RepoState.Length > 0) branchText += " " + g.RepoState;

        if (s.Powerline)
        {
            // p10k: the VCS segment is ONE block; its background carries the repo state
            // (green clean, yellow modified) and the counters live inside it.
            // p10k Rainbow: branch text is black; p10k Classic: branch text is always green.
            Rgb branchFg = s.SharedBlock ? s.CleanFg : s.BlockText;
            var runs = new List<(string Text, Rgb Fg)> { (branchText, branchFg) };
            AddRun(runs, s, g.NumConflicted, s.ConflictFg, ctx.Ascii ? "x" : "\u2716", ctx.Limits.MaxConflicted);
            AddRun(runs, s, g.NumStaged, s.StagedFg, "+", ctx.Limits.MaxStaged);
            AddRun(runs, s, g.NumUnstaged, s.UnstagedFg, "!", ctx.Limits.MaxUnstaged);
            AddRun(runs, s, g.NumUntracked, s.UntrackedFg, "?", ctx.Limits.MaxUntracked);
            // Only staged/unstaged/conflicted changes switch the block to modified yellow;
            // an untracked-only repo stays on the clean/untracked green background (p10k).
            return s.BlockRuns(runs, modified ? s.DirtyFg : s.CleanFg);
        }

        var sb = new StringBuilder(96);
        sb.Append(' ').Append(Ansi.Fg(branchColor.R, branchColor.G, branchColor.B))
          .Append(branchText).Append(Ansi.Reset);
        AddPlain(sb, g.NumConflicted, s.ConflictFg, ctx.Ascii ? "x" : "\u2716", ctx.Limits.MaxConflicted);
        AddPlain(sb, g.NumStaged, s.StagedFg, "+", ctx.Limits.MaxStaged);
        AddPlain(sb, g.NumUnstaged, s.UnstagedFg, "!", ctx.Limits.MaxUnstaged);
        AddPlain(sb, g.NumUntracked, s.UntrackedFg, "?", ctx.Limits.MaxUntracked);
        return sb.ToString();
    }

    private static void AddRun(List<(string Text, Rgb Fg)> runs, PromptStyle s, int count, Rgb color, string sign, int cap)
    {
        if (count <= 0) return;
        string text = sign + count + (count >= cap ? "+" : "");
        bool conflict = sign == "x" || sign == "\u2716";
        Rgb fg = s.SharedBlock ? color : (conflict ? s.ConflictFg : s.BlockText);
        runs.Add((" " + text, fg));
    }

    private static void AddPlain(StringBuilder sb, int count, Rgb color, string sign, int cap)
    {
        if (count <= 0) return;
        string text = sign + count + (count >= cap ? "+" : "");
        sb.Append(Ansi.Fg(color.R, color.G, color.B)).Append(' ').Append(text).Append(Ansi.Reset);
    }
}
