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
    bool ShowDuration,
    Rgb? SharedBackground = null,
    Rgb BlockText = default,
    Rgb DirBlockText = default)
{
    private static readonly Rgb SubSeparator = new(0x94, 0x94, 0x94);
    private static readonly Rgb Dark = new(0x13, 0x17, 0x21);
    private static readonly Rgb Light = new(0xdd, 0xdd, 0xdd);

    public static PromptStyle ForPreset(PromptPreset preset, PromptSeparator sep)
    {
        string glyph = sep == PromptSeparator.Ascii ? ">" : "\uE0B0";
        return preset switch
        {
            // p10k Rainbow: blue directory block, one semantic VCS block (green when clean,
            // yellow when modified), yellow duration block; dark text on coloured blocks.
            PromptPreset.Rainbow => new PromptStyle(
                new(0x59, 0xc2, 0xff), new(0xaa, 0xd9, 0x4c), new(0xe6, 0xb4, 0x50), new(0xff, 0x33, 0x33),
                new(0xe6, 0xb4, 0x50), new(0xe6, 0xb4, 0x50), new(0xaa, 0xd9, 0x4c),
                new(0xaa, 0xd9, 0x4c), new(0xff, 0x33, 0x33), new(0xe6, 0xb4, 0x50),
                Powerline: true, glyph, ShowDuration: true,
                BlockText: Dark, DirBlockText: Light),
            // p10k Classic: one dark-grey ribbon with coloured foreground text.
            PromptPreset.Classic => new PromptStyle(
                new(0x00, 0x87, 0xaf), new(0x5f, 0xd7, 0x00), new(0xd7, 0xaf, 0x00), new(0xff, 0x00, 0x00),
                new(0xd7, 0xaf, 0x00), new(0xd7, 0xaf, 0x00), new(0x00, 0xaf, 0xff),
                new(0x5f, 0xd7, 0x00), new(0xff, 0x00, 0x00), new(0xa8, 0xa8, 0xa8),
                Powerline: true, glyph, ShowDuration: true,
                SharedBackground: new(0x44, 0x44, 0x44), BlockText: Dark, DirBlockText: Light),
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

    /// <summary>True when powerline blocks share one ribbon background (Classic).</summary>
    public bool SharedBlock => SharedBackground.HasValue;

    private string SubGlyph => SeparatorGlyph == ">" ? ">" : "\uE0B1";

    /// <summary>Renders one block: plain run, shared-ribbon block, or role-coloured block.</summary>
    public string Block(string text, Rgb role, Rgb? foreground = null)
    {
        if (!Powerline) return Ansi.Fg(role.R, role.G, role.B) + text + Ansi.Reset;
        if (SharedBackground is Rgb shared)
        {
            return Ansi.Bg(shared.R, shared.G, shared.B)
                 + Ansi.Fg(role.R, role.G, role.B) + " " + text + " "
                 + Ansi.Fg(SubSeparator.R, SubSeparator.G, SubSeparator.B) + SubGlyph + Ansi.Reset;
        }
        Rgb bg = role;
        Rgb fg = foreground ?? BlockText;
        var sb = new StringBuilder(text.Length + 40);
        sb.Append(Ansi.Bg(bg.R, bg.G, bg.B)).Append(Ansi.Fg(fg.R, fg.G, fg.B))
          .Append(' ').Append(text).Append(' ').Append(Ansi.Reset)
          .Append(Ansi.Fg(bg.R, bg.G, bg.B)).Append(SeparatorGlyph).Append(Ansi.Reset);
        return sb.ToString();
    }

    /// <summary>One powerline block whose text carries several foreground runs (Git status).</summary>
    public string BlockRuns(IReadOnlyList<(string Text, Rgb Fg)> runs, Rgb backgroundRole)
    {
        if (runs.Count == 0) return "";
        if (!Powerline)
        {
            var plain = new StringBuilder();
            foreach (var run in runs)
                plain.Append(Ansi.Fg(run.Fg.R, run.Fg.G, run.Fg.B)).Append(run.Text).Append(Ansi.Reset);
            return plain.ToString();
        }
        if (SharedBackground is Rgb shared)
        {
            var sharedSb = new StringBuilder(128);
            sharedSb.Append(Ansi.Bg(shared.R, shared.G, shared.B)).Append(' ');
            foreach (var run in runs)
                sharedSb.Append(Ansi.Fg(run.Fg.R, run.Fg.G, run.Fg.B)).Append(run.Text);
            sharedSb.Append(' ').Append(Ansi.Fg(SubSeparator.R, SubSeparator.G, SubSeparator.B))
                    .Append(SubGlyph).Append(Ansi.Reset);
            return sharedSb.ToString();
        }
        Rgb bg = backgroundRole;
        var sb = new StringBuilder(128);
        sb.Append(Ansi.Bg(bg.R, bg.G, bg.B)).Append(' ');
        foreach (var run in runs)
            sb.Append(Ansi.Fg(run.Fg.R, run.Fg.G, run.Fg.B)).Append(run.Text);
        sb.Append(' ').Append(Ansi.Reset)
          .Append(Ansi.Fg(bg.R, bg.G, bg.B)).Append(SeparatorGlyph).Append(Ansi.Reset);
        return sb.ToString();
    }

    /// <summary>
    /// p10k-style seamless transitions: draw each left separator arrow on the next
    /// block's background instead of the terminal background, so adjacent colour blocks
    /// meet without a one-cell gap. Shared-background ribbons already carry their bg.
    /// </summary>
    public string JoinTransitions(string prompt)
    {
        if (!Powerline || SharedBackground.HasValue) return prompt;
        string reset = Ansi.Reset;
        var sb = new StringBuilder(prompt.Length + 32);
        int i = 0;
        while (i < prompt.Length)
        {
            int resetAt = prompt.IndexOf(reset, i, StringComparison.Ordinal);
            if (resetAt < 0) { sb.Append(prompt, i, prompt.Length - i); break; }
            sb.Append(prompt, i, resetAt - i);
            int p = resetAt + reset.Length;
            int fgEnd = SgrEnd(prompt, p, "\x1b[38;2;");
            bool arrow = fgEnd > 0 && fgEnd < prompt.Length && prompt[fgEnd] == SeparatorGlyph[0]
                && string.CompareOrdinal(prompt, fgEnd + 1, reset, 0, reset.Length) == 0;
            int bgStart = fgEnd + 1 + reset.Length;
            int bgEnd = arrow ? SgrEnd(prompt, bgStart, "\x1b[48;2;") : -1;
            if (bgEnd > 0)
            {
                // reset + fg(prev) + arrow + reset + bg(next)  ->  reset + bg(next) + fg(prev) + arrow + reset + bg(next)
                sb.Append(reset).Append(prompt, bgStart, bgEnd - bgStart);
                sb.Append(prompt, p, fgEnd - p);
                sb.Append(SeparatorGlyph).Append(reset);
                sb.Append(prompt, bgStart, bgEnd - bgStart);
                i = bgEnd;
                continue;
            }
            sb.Append(reset);
            i = p;
        }
        return sb.ToString();
    }

    private static int SgrEnd(string text, int start, string prefix)
    {
        if (start < 0 || start + prefix.Length > text.Length ||
            string.CompareOrdinal(text, start, prefix, 0, prefix.Length) != 0) return -1;
        int end = text.IndexOf('m', start + prefix.Length);
        return end >= 0 ? end + 1 : -1;
    }

    /// <summary>Closes a shared-background left ribbon with a real powerline end arrow.</summary>
    public string FinishLeftShared(string prompt)
    {
        if (SharedBackground is not Rgb shared) return prompt;
        string tail = Ansi.Fg(SubSeparator.R, SubSeparator.G, SubSeparator.B) + SubGlyph + Ansi.Reset;
        int at = prompt.LastIndexOf(tail, StringComparison.Ordinal);
        if (at < 0) return prompt;
        string end = Ansi.Reset + Ansi.Fg(shared.R, shared.G, shared.B) + SeparatorGlyph + Ansi.Reset;
        return prompt[..at] + end + prompt[(at + tail.Length)..];
    }

    /// <summary>A right-aligned block: left-pointing cap instead of a trailing separator.</summary>
    public string RightBlock(string text, Rgb role)
    {
        if (!Powerline) return Ansi.Fg(role.R, role.G, role.B) + " " + text + Ansi.Reset;
        Rgb bg = SharedBackground ?? role;
        Rgb fg = SharedBackground.HasValue ? role : BlockText;
        string cap = SeparatorGlyph == ">" ? "<" : "\uE0B2";
        var sb = new StringBuilder(text.Length + 40);
        sb.Append(Ansi.Fg(bg.R, bg.G, bg.B)).Append(cap).Append(Ansi.Reset)
          .Append(Ansi.Bg(bg.R, bg.G, bg.B)).Append(Ansi.Fg(fg.R, fg.G, fg.B))
          .Append(' ').Append(text).Append(' ').Append(Ansi.Reset);
        return sb.ToString();
    }
}
