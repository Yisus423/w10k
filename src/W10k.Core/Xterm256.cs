using W10k.Segments;

namespace W10k;

/// <summary>
/// The xterm 256-color palette and the nearest-index lookup used in 256-color mode.
///
/// Indices 0-15 are the terminal's own theme colors, so they are never chosen: the 6x6x6 cube
/// (16-231) and the gray ramp (232-255) look the same in every terminal, which keeps the prompt
/// independent of the user's theme. The built-in presets already use cube levels, so Lean and
/// Classic map to their exact indices; arbitrary theme colors (Ayu and friends) land on the
/// closest one.
/// </summary>
public static class Xterm256
{
    private const int FirstIndex = 16;
    private static readonly int[] Levels = [0, 95, 135, 175, 215, 255];
    private static readonly (byte R, byte G, byte B)[] Palette = Build();

    private static (byte R, byte G, byte B)[] Build()
    {
        var palette = new (byte R, byte G, byte B)[256];
        // 0-15 are terminal-defined; keep placeholders so the array is index-addressable.
        for (int i = 0; i < FirstIndex; i++) palette[i] = (0, 0, 0);
        for (int r = 0; r < 6; r++)
        {
            for (int g = 0; g < 6; g++)
            {
                for (int b = 0; b < 6; b++)
                {
                    palette[16 + 36 * r + 6 * g + b] =
                        ((byte)Levels[r], (byte)Levels[g], (byte)Levels[b]);
                }
            }
        }
        for (int i = 0; i < 24; i++)
        {
            byte v = (byte)(8 + 10 * i);
            palette[232 + i] = (v, v, v);
        }
        return palette;
    }

    /// <summary>Closest palette index in 16-255 (plain RGB distance, deterministic).</summary>
    public static int Nearest(Rgb color)
    {
        int best = FirstIndex;
        int bestDistance = int.MaxValue;
        for (int i = FirstIndex; i < Palette.Length; i++)
        {
            var (r, g, b) = Palette[i];
            int dr = r - color.R, dg = g - color.G, db = b - color.B;
            int distance = dr * dr + dg * dg + db * db;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
                if (distance == 0) break;
            }
        }
        return best;
    }

    /// <summary>The RGB value a palette index stands for (indices below 16 are not meaningful).</summary>
    public static Rgb Value(int index) => index is >= FirstIndex and < 256
        ? new Rgb(Palette[index].R, Palette[index].G, Palette[index].B)
        : default;
}
