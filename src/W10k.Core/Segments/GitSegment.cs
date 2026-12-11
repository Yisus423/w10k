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
        bool dirty = g.NumStaged + g.NumUnstaged + g.NumUntracked + g.NumConflicted > 0;
        Rgb branchColor = g.NumConflicted > 0 ? s.ConflictFg : dirty ? s.DirtyFg : s.CleanFg;

        // ASCII mode is a promise: a console that cannot carry Unicode still gets a usable prompt.
        string up = ctx.Ascii ? "^" : "\u2191";
        string down = ctx.Ascii ? "v" : "\u2193";
        string branchText = g.LocalBranch;
        if (g.Ahead > 0) branchText += " " + up + g.Ahead;
        if (g.Behind > 0) branchText += " " + down + g.Behind;
        if (g.RepoState.Length > 0) branchText += " " + g.RepoState;

        var sb = new StringBuilder(96);
        if (s.Powerline)
        {
            // One block per piece: the text is dark on the block color (never fg == bg) and
            // the background covers the counters instead of ending before them.
            sb.Append(s.Block(branchText, branchColor));
        }
        else
        {
            sb.Append(' ').Append(Ansi.Fg(branchColor.R, branchColor.G, branchColor.B))
              .Append(branchText).Append(Ansi.Reset);
        }

        if (g.NumConflicted > 0) Count(sb, s, s.ConflictFg, ctx.Ascii ? "x" : "\u2716", g.NumConflicted, ctx.Limits.MaxConflicted);
        if (g.NumStaged > 0) Count(sb, s, s.StagedFg, "+", g.NumStaged, ctx.Limits.MaxStaged);
        if (g.NumUnstaged > 0) Count(sb, s, s.UnstagedFg, "!", g.NumUnstaged, ctx.Limits.MaxUnstaged);
        if (g.NumUntracked > 0) Count(sb, s, s.UntrackedFg, "?", g.NumUntracked, ctx.Limits.MaxUntracked);
        return sb.ToString();
    }

    private static void Count(StringBuilder sb, PromptStyle style, Rgb color, string sign, int count, int cap)
    {
        string text = sign + count + (count >= cap ? "+" : "");
        if (style.Powerline) sb.Append(style.Block(text, color));
        else sb.Append(Ansi.Fg(color.R, color.G, color.B)).Append(' ').Append(text).Append(Ansi.Reset);
    }
}
