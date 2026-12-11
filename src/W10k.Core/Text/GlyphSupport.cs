using System.Text;
using W10k.Segments;

namespace W10k.Text;

/// <summary>
/// Detects whether the console encoding can carry the prompt glyphs untouched.
/// An encoder that cannot represent a character substitutes '?' — exactly the corruption users
/// report as "the separator shows a question mark". The round trip is deterministic and does not
/// depend on the font, the terminal or the locale, so it is safe to run at module load.
/// </summary>
public static class GlyphSupport
{
    /// <summary>Non-ASCII glyphs the prompt draws: powerline separator, sign, sync arrows, conflict mark.</summary>
    public static readonly string[] PromptGlyphs = { "\uE0B0", "\u276F", "\u2191", "\u2193", "\u2716" };

    /// <summary>True when every character survives <paramref name="encoding"/> unchanged.</summary>
    public static bool CanRoundTrip(Encoding encoding, string text)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        if (string.IsNullOrEmpty(text)) return true;
        foreach (char ch in text)
        {
            string one = ch.ToString();
            if (encoding.GetString(encoding.GetBytes(one)) != one) return false;
        }
        return true;
    }

    /// <summary>
    /// True when the encoding can render every glyph the style actually emits. The powerline
    /// separator is only checked for powerline styles, so a Lean prompt never demands it.
    /// </summary>
    public static bool CanRender(PromptStyle style, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(encoding);
        foreach (string glyph in PromptGlyphs)
        {
            bool drawsSeparator = style.Powerline && style.SeparatorGlyph == "\uE0B0";
            if (glyph == "\uE0B0" && !drawsSeparator) continue;
            if (!CanRoundTrip(encoding, glyph)) return false;
        }
        return true;
    }
}