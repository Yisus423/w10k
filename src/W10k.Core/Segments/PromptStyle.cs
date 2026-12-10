using System.Text;

namespace W10k.Segments;

public readonly record struct Rgb(byte R, byte G, byte B);

/// <summary>Palette and layout a preset renders with (S8).</summary>
public sealed record PromptStyle(
    Rgb DirFg,
    Rgb CleanFg,
    Rgb DirtyFg,
    Rgb ConflictFg,
    Rgb StagedFg,
    Rgb UnstagedFg,
    Rgb UntrackedFg,
    Rgb OkFg,
    Rgb FailFg,
    Rgb DurationFg,
    bool Powerline,
    string SeparatorGlyph,
    bool ShowDuration)
{
    private static readonly Rgb Dark = new(0x1c, 0x1c, 0x1c);

    public static PromptStyle ForPreset(PromptPreset preset, PromptSeparator sep)
    {
        string glyph = sep == PromptSeparator.Ascii ? ">" : "\uE0B0";
        return preset switch
        {
            PromptPreset.Rainbow => new PromptStyle(
                new(0xaf, 0x5f, 0xd7), new(0x5f, 0xd7, 0x5f), new(0xff, 0xaf, 0x00), new(0xff, 0x00, 0x5f),
                new(0x5f, 0xd7, 0x87), new(0xff, 0x87, 0x00), new(0x5f, 0xaf, 0xff),
                new(0x5f, 0xff, 0x87), new(0xff, 0x5f, 0x5f), new(0xff, 0xaf, 0x00),
                Powerline: true, glyph, ShowDuration: true),
            PromptPreset.Classic => new PromptStyle(
                new(0x87, 0xaf, 0xd7), new(0x87, 0xd7, 0x87), new(0xff, 0xd7, 0x87), new(0xff, 0x87, 0x87),
                new(0x87, 0xd7, 0x87), new(0xff, 0xd7, 0x87), new(0x87, 0xaf, 0xd7),
                new(0x87, 0xd7, 0x87), new(0xff, 0x87, 0x87), new(0xff, 0xd7, 0x87),
                Powerline: false, glyph, ShowDuration: true),
            PromptPreset.Pure => new PromptStyle(
                new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e),
                new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e),
                new(0x9e, 0x9e, 0x9e), new(0xd7, 0x5f, 0x5f), new(0x9e, 0x9e, 0x9e),
                Powerline: false, glyph, ShowDuration: false),
            _ => new PromptStyle(
                new(0x5f, 0xaf, 0xd7), new(0x87, 0xd7, 0x87), new(0xff, 0xd7, 0x87), new(0xff, 0x87, 0x87),
                new(0x87, 0xd7, 0x87), new(0xff, 0xd7, 0x87), new(0x87, 0xaf, 0xd7),
                new(0x5f, 0xd7, 0x87), new(0xe0, 0x5f, 0x5f), new(0xff, 0xd7, 0x87),
                Powerline: false, glyph, ShowDuration: true),
        };
    }

    /// <summary>Renders one powerline block (or a plain colored run when not powerline).</summary>
    public string Block(string text, Rgb role)
    {
        if (!Powerline) return Ansi.Fg(role.R, role.G, role.B) + text + Ansi.Reset;
        var sb = new StringBuilder(text.Length + 32);
        sb.Append(Ansi.Bg(role.R, role.G, role.B)).Append(Ansi.Fg(Dark.R, Dark.G, Dark.B))
          .Append(' ').Append(text).Append(' ').Append(Ansi.Reset)
          .Append(Ansi.Fg(role.R, role.G, role.B)).Append(SeparatorGlyph).Append(Ansi.Reset);
        return sb.ToString();
    }
}
