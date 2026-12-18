using W10k.Git;

namespace W10k.Segments;

/// <summary>Everything a segment needs to render one prompt.</summary>
public sealed class PromptContext
{
    public required string Cwd { get; init; }
    public bool Success { get; init; }
    public long DurationMs { get; init; }
    public GitStatusResponse? Git { get; init; }
    public bool TwoLine { get; init; }
    public bool Ascii { get; init; }
    public int DurationThresholdMs { get; init; } = 2000;
    public TimeFormat TimeFormat { get; init; } = TimeFormat.None;
    /// <summary>Clock override for previews and tests; DateTime.Now when null.</summary>
    public DateTime? Now { get; init; }
    public GitStatusLimits Limits { get; init; } = new();
    public PromptStyle Style { get; init; } = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd);
}
