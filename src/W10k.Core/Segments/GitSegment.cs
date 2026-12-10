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

        var sb = new StringBuilder(64);
        if (s.Powerline) sb.Append(Ansi.Bg(branchColor.R, branchColor.G, branchColor.B)).Append(Ansi.Fg(0x1c, 0x1c, 0x1c));
        sb.Append(' ').Append(Ansi.Fg(branchColor.R, branchColor.G, branchColor.B)).Append(g.LocalBranch).Append(Ansi.Reset);
        if (g.Ahead > 0) sb.Append(Ansi.Fg(s.CleanFg.R, s.CleanFg.G, s.CleanFg.B)).Append(" \u2191").Append(g.Ahead).Append(Ansi.Reset);
        if (g.Behind > 0) sb.Append(Ansi.Fg(s.FailFg.R, s.FailFg.G, s.FailFg.B)).Append(" \u2193").Append(g.Behind).Append(Ansi.Reset);
        if (g.RepoState.Length > 0) sb.Append(Ansi.Fg(s.FailFg.R, s.FailFg.G, s.FailFg.B)).Append(' ').Append(g.RepoState).Append(Ansi.Reset);
        if (g.NumConflicted > 0) Count(sb, s.ConflictFg, '\u2716', g.NumConflicted, ctx.Limits.MaxConflicted);
        if (g.NumStaged > 0) Count(sb, s.StagedFg, '+', g.NumStaged, ctx.Limits.MaxStaged);
        if (g.NumUnstaged > 0) Count(sb, s.UnstagedFg, '!', g.NumUnstaged, ctx.Limits.MaxUnstaged);
        if (g.NumUntracked > 0) Count(sb, s.UntrackedFg, '?', g.NumUntracked, ctx.Limits.MaxUntracked);
        if (s.Powerline)
            sb.Append(Ansi.Reset).Append(Ansi.Fg(branchColor.R, branchColor.G, branchColor.B)).Append(s.SeparatorGlyph).Append(Ansi.Reset);
        return sb.ToString();
    }

    private static void Count(StringBuilder sb, Rgb color, char sign, int count, int cap)
    {
        sb.Append(Ansi.Fg(color.R, color.G, color.B)).Append(' ').Append(sign).Append(count);
        if (count >= cap) sb.Append('+');
        sb.Append(Ansi.Reset);
    }
}
