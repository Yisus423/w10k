using W10k.Segments;

namespace W10k;

/// <summary>
/// Maps prompt palette colors to the terminal's 8 basic ANSI colors (S17). Unlike the xterm
/// 256 palette, indices 0-7 are defined by the user's theme, so "8 colors" looks different
/// from the 24-bit palette just like p10k's 8-color style. Greys become black (0) or white
/// (7); saturated colors pick their ANSI hue (blue dir, green clean, yellow dirty, red
/// conflict, cyan time, magenta).
/// </summary>
public static class Ansi8
{
    public const int Black = 0;
    public const int Red = 1;
    public const int Green = 2;
    public const int Yellow = 3;
    public const int Blue = 4;
    public const int Magenta = 5;
    public const int Cyan = 6;
    public const int White = 7;

    public static int Nearest(Rgb c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B));
        int min = Math.Min(c.R, Math.Min(c.G, c.B));
        int delta = max - min;
        if (delta < 25)
        {
            int lum = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
            return lum < 96 ? Black : White;
        }
        double hue;
        if (max == c.R) hue = 60.0 * (((c.G - c.B) / (double)delta) % 6);
        else if (max == c.G) hue = 60.0 * ((c.B - c.R) / (double)delta + 2);
        else hue = 60.0 * ((c.R - c.G) / (double)delta + 4);
        if (hue < 0) hue += 360;
        return hue switch
        {
            < 20 => Red,
            < 60 => Yellow,
            < 165 => Green,
            < 190 => Cyan,
            < 265 => Blue,
            < 340 => Magenta,
            _ => Red,
        };
    }
}
