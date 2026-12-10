using System.Text;

namespace W10k.Segments;

/// <summary>Prompt sign colored by the previous command's success (S3/S7).</summary>
public sealed class StatusSegment : IPromptSegment
{
    public string? Render(PromptContext ctx)
    {
        string sign = ctx.Ascii ? "> " : "\u276f ";
        string color = ctx.Success ? Ansi.Fg(0x5f, 0xd7, 0x87) : Ansi.Fg(0xe0, 0x5f, 0x5f);
        var sb = new StringBuilder(24);
        sb.Append(ctx.TwoLine ? '\n' : ' ').Append(color).Append(sign).Append(Ansi.Reset);
        return sb.ToString();
    }
}
