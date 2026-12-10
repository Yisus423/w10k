using System.Text;

namespace W10k;

/// <summary>Minimal TrueColor SGR helpers. Only SGR (\e[...m) is emitted.</summary>
public static class Ansi
{
    public const char Esc = '\x1b';
    public const string Reset = "\x1b[0m";

    public static string Fg(byte r, byte g, byte b) => $"\x1b[38;2;{r};{g};{b}m";

    public static string Bg(byte r, byte g, byte b) => $"\x1b[48;2;{r};{g};{b}m";

    /// <summary>Visible length: counts printable chars, skipping SGR sequences.</summary>
    public static int VisibleLength(string s)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == Esc && i + 1 < s.Length && s[i + 1] == '[')
            {
                i += 2;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == ';')) i++;
                continue; // skip the final 'm' implicitly by continuing the loop with i at the letter
            }
            n++;
        }
        return n;
    }
}