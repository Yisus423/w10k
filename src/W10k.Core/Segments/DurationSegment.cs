namespace W10k.Segments;

/// <summary>Previous command duration, only above the threshold (S7: &gt; 2000ms).</summary>
public sealed class DurationSegment : IPromptSegment
{
    public string? Render(PromptContext ctx) =>
        ctx.DurationMs >= ctx.DurationThresholdMs
            ? Ansi.Fg(0xff, 0xd7, 0x87) + " (" + ctx.DurationMs.ToString() + "ms)" + Ansi.Reset
            : null;
}
