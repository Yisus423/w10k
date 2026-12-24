using System.Text;

namespace W10k.Segments;

/// <summary>Prompt sign colored by the previous command's success (S3/S7).</summary>
public sealed class StatusSegment : IPromptSegment
{
    public string? Render(PromptContext ctx)
    {
        string sign = ctx.Ascii ? "> " : "\u276f ";
        var c = ctx.Success ? ctx.Style.OkFg : ctx.Style.FailFg;
        var sb = new StringBuilder(24);
        // The line break belongs to the 'newline' item (S20), not to the status segment.
        sb.Append(' ').Append(ctx.Style.Fg(c)).Append(sign).Append(Ansi.Reset);
        return sb.ToString();
    }
}
