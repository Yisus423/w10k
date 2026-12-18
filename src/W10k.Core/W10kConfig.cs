using System.Text.Json;
using System.Text.Json.Serialization;

namespace W10k;

public enum PromptPreset { Lean, Classic, Rainbow, Pure }
public enum PromptSeparator { Nerd, Ascii }

/// <summary>Current time shown in the prompt (S15): off, or 12/24-hour like p10k's ask_time.</summary>
public enum TimeFormat { None, Hour12, Hour24 }

/// <summary>Prompt color depth preference (S16): auto-detect, or force a mode like p10k's Prompt Colors.</summary>
public enum ColorPreference { Auto, TrueColor, Ansi256, Ansi8 }

/// <summary>
/// User configuration (S8). Persisted as JSON at ~/.config/w10k/w10k.json.
/// Loading is forgiving: a missing or malformed file yields the defaults.
/// </summary>
public sealed class W10kConfig
{
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public int Version { get; set; } = CurrentVersion;
    public PromptPreset Preset { get; set; } = PromptPreset.Lean;
    public PromptSeparator Separator { get; set; } = PromptSeparator.Nerd;
    public bool TwoLine { get; set; }
    public bool TransientPrompt { get; set; }
    public bool RightPrompt { get; set; }
    public TimeFormat TimeFormat { get; set; } = TimeFormat.None;
    public ColorPreference ColorMode { get; set; } = ColorPreference.Auto;
    public int DurationThresholdMs { get; set; } = 2000;
    public int WaitBudgetMs { get; set; } = 50;

    public static string DefaultPath()
    {
        string? env = Environment.GetEnvironmentVariable("W10K_CONFIG_PATH");
        if (!string.IsNullOrEmpty(env)) return env;
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".config", "w10k", "w10k.json");
    }

    public static W10kConfig Load(string? path = null)
    {
        try
        {
            string p = path ?? DefaultPath();
            if (!File.Exists(p)) return new W10kConfig();
            var cfg = JsonSerializer.Deserialize<W10kConfig>(File.ReadAllText(p), JsonOptions);
            return cfg ?? new W10kConfig();
        }
        catch
        {
            // Unknown enum value, bad JSON, unreadable file: fall back to defaults.
            return new W10kConfig();
        }
    }

    /// <summary>Shallow copy, enough for the immutable scalar settings.</summary>
    public W10kConfig Clone() => (W10kConfig)MemberwiseClone();

    public void Save(string? path = null)
    {
        string p = path ?? DefaultPath();
        string? dir = Path.GetDirectoryName(p);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = p + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tmp, p, overwrite: true);
    }
}
