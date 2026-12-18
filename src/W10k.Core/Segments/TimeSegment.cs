using System.Globalization;

namespace W10k.Segments;

/// <summary>
/// Current time when enabled (S15): p10k's time segment, 12-hour or 24-hour.
/// Right prompt (after the duration) when it is on, otherwise inline after the duration.
/// </summary>
public sealed class TimeSegment : IPromptSegment
{
    public string? Render(PromptContext ctx)
    {
        string? text = Text(ctx);
        if (text is null) return null;
        var s = ctx.Style;
        if (s.Powerline) return s.Block(text, s.TimeFg);
        return s.Fg(s.TimeFg) + " " + text + Ansi.Reset;
    }

    /// <summary>Time drawn in the right prompt after the duration.</summary>
    public string? RenderRight(PromptContext ctx)
    {
        string? text = Text(ctx);
        if (text is null) return null;
        return ctx.Style.RightBlock(text, ctx.Style.TimeFg);
    }

    internal static string? Text(PromptContext ctx) =>
        ctx.TimeFormat == TimeFormat.None
            ? null
            : Format(ctx.Now ?? DateTime.Now, ctx.TimeFormat);

    /// <summary>p10k's TIME_FORMAT: %H:%M:%S (16:23:42) or %I:%M:%S %p (04:23:42 PM).</summary>
    public static string Format(DateTime time, TimeFormat format) => format switch
    {
        TimeFormat.Hour12 => time.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture),
        TimeFormat.Hour24 => time.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
        _ => string.Empty,
    };
}
