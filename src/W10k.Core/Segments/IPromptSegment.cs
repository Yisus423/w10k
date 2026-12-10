namespace W10k.Segments;

/// <summary>A prompt building block. Returns null when it has nothing to show.</summary>
public interface IPromptSegment
{
    string? Render(PromptContext ctx);
}
