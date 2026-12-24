namespace W10k;

/// <summary>Color depth the prompt emits (S14).</summary>
public enum ColorMode
{
    /// <summary>24-bit SGR: <c>\e[38;2;r;g;b</c>.</summary>
    TrueColor,

    /// <summary>xterm 256-color SGR: <c>\e[38;5;n</c>, for consoles without TrueColor.</summary>
    Ansi256,

    /// <summary>Basic ANSI SGR (30-37/40-47): the terminal theme's 8 colors, p10k's "8 colors".</summary>
    Ansi8,
}

/// <summary>
/// Decides which color depth to emit. TrueColor is only assumed when the terminal says it
/// supports it; 256-color is the safe floor every modern console understands, and 8-color
/// uses the terminal theme's basic ANSI colors (p10k's "8 colors").
/// <c>W10K_COLOR_MODE</c> forces a mode (truecolor | 256 | 8) for terminals that do not advertise it.
/// </summary>
public static class ColorSupport
{
    public const string EnvVar = "W10K_COLOR_MODE";

    /// <summary>
    /// Parses W10K_COLOR_MODE (S19): truecolor, 256, 8 (aliases accepted) or auto.
    /// Invalid values return false so the config can warn and fall back to detection.
    /// </summary>
    public static bool TryParsePreference(string? raw, out ColorPreference preference)
    {
        preference = ColorPreference.Auto;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        switch (raw.Trim().ToLowerInvariant())
        {
            case "auto": preference = ColorPreference.Auto; return true;
            case "truecolor": case "true-color": case "24bit": case "24-bit":
                preference = ColorPreference.TrueColor; return true;
            case "256": case "256color": case "256-color": case "ansi256":
                preference = ColorPreference.Ansi256; return true;
            case "8": case "8color": case "8-color": case "ansi8":
                preference = ColorPreference.Ansi8; return true;
            default: return false;
        }
    }

    /// <summary>Pure resolver: the environment values in, the mode out (testable without env).</summary>
    public static ColorMode Resolve(string? forced, string? colorTerm, string? term, string? termProgram, string? wtSession)
        => TryForced(forced, out ColorMode mode) ? mode : DetectFrom(colorTerm, term, termProgram, wtSession);

    /// <summary>
    /// Resolves with the saved preference (p10k's Prompt Colors): an explicit value in
    /// W10K_COLOR_MODE wins, then a non-Auto configured mode, then terminal detection.
    /// </summary>
    public static ColorMode Resolve(ColorPreference preference, string? forced, string? colorTerm, string? term, string? termProgram, string? wtSession)
    {
        if (TryForced(forced, out ColorMode forcedMode)) return forcedMode;
        return preference switch
        {
            ColorPreference.TrueColor => ColorMode.TrueColor,
            ColorPreference.Ansi256 => ColorMode.Ansi256,
            ColorPreference.Ansi8 => ColorMode.Ansi8,
            _ => DetectFrom(colorTerm, term, termProgram, wtSession),
        };
    }

    private static bool TryForced(string? forced, out ColorMode mode)
    {
        mode = default;
        // Any other value (including auto) is not a forced mode: use preference or detection.
        if (!TryParsePreference(forced, out ColorPreference pref) || pref == ColorPreference.Auto) return false;
        mode = pref switch
        {
            ColorPreference.TrueColor => ColorMode.TrueColor,
            ColorPreference.Ansi256 => ColorMode.Ansi256,
            ColorPreference.Ansi8 => ColorMode.Ansi8,
            _ => ColorMode.TrueColor,
        };
        return true;
    }

    private static ColorMode DetectFrom(string? colorTerm, string? term, string? termProgram, string? wtSession)
    {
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
    public static ColorMode Detect(ColorPreference preference = ColorPreference.Auto) => Resolve(
        preference,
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
