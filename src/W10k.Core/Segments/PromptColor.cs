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
}
