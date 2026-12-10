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

        bool dirty = g.NumStaged + g.NumUnstaged + g.NumUntracked + g.NumConflicted > 0;
        (byte r, byte gr, byte b) color =
            g.NumConflicted > 0 ? ((byte)0xff, (byte)0x87, (byte)0x87)
            : dirty ? ((byte)0xff, (byte)0xd7, (byte)0x87)
            : ((byte)0x87, (byte)0xd7, (byte)0x87);

        var sb = new StringBuilder(64);
        sb.Append(' ').Append(Ansi.Fg(color.r, color.gr, color.b)).Append(g.LocalBranch).Append(Ansi.Reset);
        if (g.Ahead > 0) sb.Append(Ansi.Fg(0x87, 0xd7, 0x87)).Append(" \u2191").Append(g.Ahead).Append(Ansi.Reset);
        if (g.Behind > 0) sb.Append(Ansi.Fg(0xd7, 0x87, 0x87)).Append(" \u2193").Append(g.Behind).Append(Ansi.Reset);
        if (g.RepoState.Length > 0) sb.Append(Ansi.Fg(0xff, 0x87, 0x87)).Append(' ').Append(g.RepoState).Append(Ansi.Reset);
        if (g.NumConflicted > 0) Count(sb, 0xff, 0x87, 0x87, '\u2716', g.NumConflicted, ctx.Limits.MaxConflicted);
        if (g.NumStaged > 0) Count(sb, 0x87, 0xd7, 0x87, '+', g.NumStaged, ctx.Limits.MaxStaged);
        if (g.NumUnstaged > 0) Count(sb, 0xff, 0xd7, 0x87, '!', g.NumUnstaged, ctx.Limits.MaxUnstaged);
        if (g.NumUntracked > 0) Count(sb, 0x87, 0xaf, 0xd7, '?', g.NumUntracked, ctx.Limits.MaxUntracked);
        return sb.ToString();
    }

    private static void Count(StringBuilder sb, byte r, byte g, byte b, char sign, int count, int cap)
    {
        sb.Append(Ansi.Fg(r, g, b)).Append(' ').Append(sign).Append(count);
        if (count >= cap) sb.Append('+');
        sb.Append(Ansi.Reset);
    }
}
