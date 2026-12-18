using System.Globalization;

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
        return Format(ctx.DurationMs);
    }

    /// <summary>
    /// Human duration the way p10k (prompt_command_execution_time) and tide
    /// (_tide_item_cmd_duration) print it: rounded whole seconds with only the units that carry
    /// value — "3s", "1m 5s", "1h 16m 7s", "1d 2h 3m 4s". No milliseconds and no parentheses;
    /// 3.2 s reads "3s", so the number stays scannable at a glance.
    /// </summary>
    public static string Format(long durationMs)
    {
        double seconds = durationMs / 1000.0;
        if (seconds < 60)
        {
            long s = (long)Math.Round(seconds, MidpointRounding.AwayFromZero);
            return s.ToString(CultureInfo.InvariantCulture) + "s";
        }
        long d = (long)Math.Round(seconds, MidpointRounding.AwayFromZero);
        string text = (d % 60).ToString(CultureInfo.InvariantCulture) + "s";
        if (d >= 60) text = (d / 60 % 60).ToString(CultureInfo.InvariantCulture) + "m " + text;
        if (d >= 3600) text = (d / 3600 % 24).ToString(CultureInfo.InvariantCulture) + "h " + text;
        if (d >= 86400) text = (d / 86400).ToString(CultureInfo.InvariantCulture) + "d " + text;
        return text;
    }
}
