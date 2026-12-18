using System.Text;

namespace W10k;

/// <summary>Minimal SGR helpers (TrueColor and xterm 256-color), plus DECSC/DECRC for the right prompt.</summary>
public static class Ansi
{
    public const char Esc = '\x1b';
    public const string Reset = "\x1b[0m";
    public const string SaveCursor = "\u001b7";
    public const string RestoreCursor = "\u001b8";

    public static string Fg(byte r, byte g, byte b) => $"\x1b[38;2;{r};{g};{b}m";

    public static string Bg(byte r, byte g, byte b) => $"\x1b[48;2;{r};{g};{b}m";

    /// <summary>Basic ANSI foreground (30-37): one of the terminal theme's 8 colors.</summary>
    public static string Fg8(int index) => $"\x1b[{30 + index}m";

    /// <summary>Basic ANSI background (40-47): one of the terminal theme's 8 colors.</summary>
    public static string Bg8(int index) => $"\x1b[{40 + index}m";

    /// <summary>256-color foreground: an xterm palette index (0-255).</summary>
    public static string Fg256(int index) => $"\x1b[38;5;{index}m";

    /// <summary>256-color background: an xterm palette index (0-255).</summary>
    public static string Bg256(int index) => $"\x1b[48;5;{index}m";

    /// <summary>Visible length: counts printable chars, skipping SGR and DECSC/DECRC sequences.</summary>
    public static int VisibleLength(string s)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == Esc && i + 1 < s.Length)
            {
                if (s[i + 1] == '[')
                {
                    i += 2;
                    while (i < s.Length && (char.IsDigit(s[i]) || s[i] == ';')) i++;
                    continue; // skip the final 'm' implicitly by continuing the loop with i at the letter
                }
                if (s[i + 1] == '7' || s[i + 1] == '8') { i++; continue; }
            }
            n++;
        }
        return n;
    }
}