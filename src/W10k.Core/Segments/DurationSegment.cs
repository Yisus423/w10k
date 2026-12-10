namespace W10k.Segments;

/// <summary>Previous command duration, only above the threshold (S7: &gt; 2000ms).</summary>
public sealed class DurationSegment : IPromptSegment
{
    public string? Render(PromptContext ctx)
    {
        if (!ctx.Style.ShowDuration) return null;
        if (ctx.DurationMs < ctx.DurationThresholdMs) return null;
        var c = ctx.Style.DurationFg;
        return Ansi.Fg(c.R, c.G, c.B) + " (" + ctx.DurationMs.ToString() + "ms)" + Ansi.Reset;
    }
}
