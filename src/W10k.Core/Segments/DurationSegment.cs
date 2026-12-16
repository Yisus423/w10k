namespace W10k.Segments;

/// <summary>Previous command duration, only above the threshold (S7: &gt; 2000ms).</summary>
public sealed class DurationSegment : IPromptSegment
{
    public string? Render(PromptContext ctx)
    {
        string? text = DurationText(ctx);
        if (text is null) return null;
        var s = ctx.Style;
        if (s.Powerline) return s.Block(text, s.DurationFg);
        var c = s.DurationFg;
        return Ansi.Fg(c.R, c.G, c.B) + " " + text + Ansi.Reset;
    }

    /// <summary>Duration drawn as the right prompt (left-pointing block in powerline styles).</summary>
    public string? RenderRight(PromptContext ctx)
    {
        string? text = DurationText(ctx);
        if (text is null) return null;
        var s = ctx.Style;
        if (s.Powerline) return s.RightBlock(text, s.DurationFg);
        var c = s.DurationFg;
        return Ansi.Fg(c.R, c.G, c.B) + " " + text + Ansi.Reset;
    }

    private static string? DurationText(PromptContext ctx)
    {
        if (!ctx.Style.ShowDuration) return null;
        if (ctx.DurationMs < ctx.DurationThresholdMs) return null;
        return "(" + ctx.DurationMs.ToString() + "ms)";
    }
}
