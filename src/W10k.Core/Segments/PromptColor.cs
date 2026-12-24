namespace W10k.Segments;

/// <summary>How a prompt color is defined (S18).</summary>
public enum PromptColorKind
{
    /// <summary>Literal 24-bit RGB.</summary>
    Rgb,

    /// <summary>Fixed xterm 256 palette index (16-255); the same value in every terminal.</summary>
    Xterm,

    /// <summary>Terminal theme ANSI slot (0-7), like p10k's %4F/%2F; the user's theme picks the RGB.</summary>
    Theme,
}

/// <summary>
/// A prompt color (S18). p10k mixes two spaces: roles written as 256-color indices
/// (%31F, %76F, %178F, %101F, %66F) are fixed, while basic ANSI slots (%4F, %2F, %0F,
/// %7F) come from the terminal theme. That is why its Rainbow and Pure styles adapt to
/// any color scheme and its 8-color style differs from 256. w10k keeps both spaces.
/// </summary>
public readonly record struct PromptColor(PromptColorKind Kind, byte R, byte G, byte B)
{
    public static PromptColor FromRgb(byte r, byte g, byte b) => new(PromptColorKind.Rgb, r, g, b);

    public static PromptColor Xterm(int index) =>
        index is >= 16 and <= 255
            ? new(PromptColorKind.Xterm, (byte)index, 0, 0)
            : throw new ArgumentOutOfRangeException(nameof(index), index, "xterm index must be 16-255");

    public static PromptColor Theme(int index) =>
        index is >= 0 and <= 7
            ? new(PromptColorKind.Theme, (byte)index, 0, 0)
            : throw new ArgumentOutOfRangeException(nameof(index), index, "theme slot must be 0-7");

    /// <summary>Palette index for Xterm and Theme colors.</summary>
    public int Index => R;

    /// <summary>
    /// Parses a W10K_COLOR_&lt;ROLE&gt; / custom item color string (S21): `#RRGGBB`,
    /// xterm index 16-255, `ansi:0-7` / `theme:0-7`, or `none`/`default` (explicitly no override).
    /// Returns false for invalid input; `ignored` is true for the explicit no-override words.
    /// </summary>
    public static bool TryParse(string? raw, out PromptColor color, out bool ignored)
    {
        color = default;
        ignored = false;
        string s = raw?.Trim() ?? string.Empty;
        if (s.Length == 0) return false;
        string low = s.ToLowerInvariant();
        if (low is "none" or "default") { ignored = true; return false; }

        if (low.StartsWith('#'))
        {
            if (s.Length == 7
                && byte.TryParse(s.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out byte r)
                && byte.TryParse(s.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out byte g)
                && byte.TryParse(s.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out byte b))
            {
                color = FromRgb(r, g, b);
                return true;
            }
            return false;
        }

        if (low.StartsWith("ansi:", StringComparison.Ordinal) || low.StartsWith("theme:", StringComparison.Ordinal))
        {
            string slot = low[(low.IndexOf(':') + 1)..];
            if (int.TryParse(slot, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int idx)
                && idx is >= 0 and <= 7)
            {
                color = Theme(idx);
                return true;
            }
            return false;
        }

        if (int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int x)
            && x is >= 16 and <= 255)
        {
            color = Xterm(x);
            return true;
        }
        return false;
    }
}
