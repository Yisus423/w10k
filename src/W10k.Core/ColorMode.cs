namespace W10k;

/// <summary>Color depth the prompt emits (S14).</summary>
public enum ColorMode
{
    /// <summary>24-bit SGR: <c>\e[38;2;r;g;b</c>.</summary>
    TrueColor,

    /// <summary>xterm 256-color SGR: <c>\e[38;5;n</c>, for consoles without TrueColor.</summary>
    Ansi256,
}

/// <summary>
/// Decides which color depth to emit. TrueColor is only assumed when the terminal says it
/// supports it; 256-color is the safe floor every modern console understands.
/// <c>W10K_COLOR_MODE</c> forces a mode (truecolor | 256) for terminals that do not advertise it.
/// </summary>
public static class ColorSupport
{
    public const string EnvVar = "W10K_COLOR_MODE";

    /// <summary>Pure resolver: the environment values in, the mode out (testable without env).</summary>
    public static ColorMode Resolve(string? forced, string? colorTerm, string? term, string? termProgram, string? wtSession)
    {
        if (!string.IsNullOrWhiteSpace(forced))
        {
            switch (forced.Trim().ToLowerInvariant())
            {
                case "truecolor":
                case "true-color":
                case "24bit":
                case "24-bit":
                    return ColorMode.TrueColor;
                case "256":
                case "256color":
                case "256-color":
                case "ansi256":
                    return ColorMode.Ansi256;
                // Any other value is a typo: fall through to detection instead of failing the prompt.
            }
        }

        if (MentionsTrueColor(colorTerm) || MentionsTrueColor(term)) return ColorMode.TrueColor;
        // Windows Terminal always renders 24-bit color and sets WT_SESSION in every tab.
        if (!string.IsNullOrEmpty(wtSession)) return ColorMode.TrueColor;
        if (!string.IsNullOrEmpty(termProgram))
        {
            switch (termProgram.Trim().ToLowerInvariant())
            {
                case "vscode":
                case "wezterm":
                case "iterm.app":
                case "apple_terminal":
                    return ColorMode.TrueColor;
            }
        }
        return ColorMode.Ansi256;
    }

    /// <summary>Reads the current environment and resolves the color mode.</summary>
    public static ColorMode Detect() => Resolve(
        Environment.GetEnvironmentVariable(EnvVar),
        Environment.GetEnvironmentVariable("COLORTERM"),
        Environment.GetEnvironmentVariable("TERM"),
        Environment.GetEnvironmentVariable("TERM_PROGRAM"),
        Environment.GetEnvironmentVariable("WT_SESSION"));

    private static bool MentionsTrueColor(string? value) =>
        !string.IsNullOrEmpty(value)
        && (value.Contains("truecolor", StringComparison.OrdinalIgnoreCase)
            || value.Contains("24bit", StringComparison.OrdinalIgnoreCase));
}
