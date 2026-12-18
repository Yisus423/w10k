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
    Rgb TimeFg,
    bool Powerline,
    string SeparatorGlyph,
    bool ShowDuration,
    Rgb? SharedBackground = null,
    Rgb BlockText = default,
    Rgb DirBlockText = default)
{
    /// <summary>Color depth this style emits (S14/S17): TrueColor, xterm 256 indices or basic ANSI 8.</summary>
    public ColorMode Mode { get; init; } = ColorMode.TrueColor;

    private static readonly Rgb SubSeparator = new(0x94, 0x94, 0x94);
    private static readonly Rgb Dark = new(0x13, 0x17, 0x21);
    private static readonly Rgb Light = new(0xdd, 0xdd, 0xdd);

    public static PromptStyle ForPreset(PromptPreset preset, PromptSeparator sep, ColorMode mode = ColorMode.TrueColor)
    {
        string glyph = sep == PromptSeparator.Ascii ? ">" : "\uE0B0";
        var style = preset switch
        {
            // p10k Rainbow: blue directory block, one semantic VCS block (green when clean,
            // yellow when modified), yellow duration block; dark text on coloured blocks.
            PromptPreset.Rainbow => new PromptStyle(
                new(0x59, 0xc2, 0xff), new(0xaa, 0xd9, 0x4c), new(0xe6, 0xb4, 0x50), new(0xff, 0x33, 0x33),
                new(0xe6, 0xb4, 0x50), new(0xe6, 0xb4, 0x50), new(0xaa, 0xd9, 0x4c),
                new(0xaa, 0xd9, 0x4c), new(0xff, 0x33, 0x33), new(0xe6, 0xb4, 0x50),
                new(0xdd, 0xdd, 0xdd), // time block: light bg, dark text (p10k Rainbow 7/0)
                Powerline: true, glyph, ShowDuration: true,
                BlockText: Dark, DirBlockText: Light),
            // p10k Classic: one dark-grey ribbon with coloured foreground text.
            PromptPreset.Classic => new PromptStyle(
                new(0x00, 0x87, 0xaf), new(0x5f, 0xd7, 0x00), new(0xd7, 0xaf, 0x00), new(0xff, 0x00, 0x00),
                new(0xd7, 0xaf, 0x00), new(0xd7, 0xaf, 0x00), new(0x00, 0xaf, 0xff),
                new(0x5f, 0xd7, 0x00), new(0xff, 0x00, 0x00), new(0xa8, 0xa8, 0xa8),
                new(0x5f, 0x87, 0x87), // p10k TIME_FOREGROUND=66
                Powerline: true, glyph, ShowDuration: true,
                SharedBackground: new(0x44, 0x44, 0x44), BlockText: Dark, DirBlockText: Light),
            PromptPreset.Pure => new PromptStyle(
                new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e),
                new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e), new(0x9e, 0x9e, 0x9e),
                new(0x9e, 0x9e, 0x9e), new(0xd7, 0x5f, 0x5f), new(0x9e, 0x9e, 0x9e),
                new(0x9e, 0x9e, 0x9e), // same grey as the rest of Pure
                Powerline: false, glyph, ShowDuration: false),
            _ => new PromptStyle(
                new(0x5f, 0xaf, 0xd7), new(0x87, 0xd7, 0x87), new(0xff, 0xd7, 0x87), new(0xff, 0x87, 0x87),
                new(0x87, 0xd7, 0x87), new(0xff, 0xd7, 0x87), new(0x87, 0xaf, 0xd7),
                new(0x5f, 0xd7, 0x87), new(0xe0, 0x5f, 0x5f), new(0xff, 0xd7, 0x87),
                new(0x5f, 0x87, 0x87), // p10k TIME_FOREGROUND=66
                Powerline: false, glyph, ShowDuration: true),
        };
        return style with { Mode = mode };
    }

    /// <summary>Foreground SGR for a color in this style's color depth.</summary>
    public string Fg(Rgb c) => Mode switch
    {
        ColorMode.Ansi256 => Ansi.Fg256(Xterm256.Nearest(c)),
        ColorMode.Ansi8 => Ansi.Fg8(Ansi8.Nearest(c)),
        _ => Ansi.Fg(c.R, c.G, c.B),
    };

    /// <summary>Background SGR for a color in this style's color depth.</summary>
    public string Bg(Rgb c) => Mode switch
    {
        ColorMode.Ansi256 => Ansi.Bg256(Xterm256.Nearest(c)),
        ColorMode.Ansi8 => Ansi.Bg8(Ansi8.Nearest(c)),
        _ => Ansi.Bg(c.R, c.G, c.B),
    };

    /// <summary>True when powerline blocks share one ribbon background (Classic).</summary>
    public bool SharedBlock => SharedBackground.HasValue;

    private string SubGlyph => SeparatorGlyph == ">" ? ">" : "\uE0B1";

    /// <summary>Renders one block: plain run, shared-ribbon block, or role-coloured block.</summary>
    public string Block(string text, Rgb role, Rgb? foreground = null)
    {
        if (!Powerline) return Fg(role) + text + Ansi.Reset;
        if (SharedBackground is Rgb shared)
        {
            return Bg(shared)
                 + Fg(role) + " " + text + " "
                 + Fg(SubSeparator) + SubGlyph + Ansi.Reset;
        }
        Rgb bg = role;
        Rgb fg = foreground ?? BlockText;
        var sb = new StringBuilder(text.Length + 40);
        sb.Append(Bg(bg)).Append(Fg(fg))
          .Append(' ').Append(text).Append(' ').Append(Ansi.Reset)
          .Append(Fg(bg)).Append(SeparatorGlyph).Append(Ansi.Reset);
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
                plain.Append(Fg(run.Fg)).Append(run.Text).Append(Ansi.Reset);
            return plain.ToString();
        }
        if (SharedBackground is Rgb shared)
        {
            var sharedSb = new StringBuilder(128);
            sharedSb.Append(Bg(shared)).Append(' ');
            foreach (var run in runs)
                sharedSb.Append(Fg(run.Fg)).Append(run.Text);
            sharedSb.Append(' ').Append(Fg(SubSeparator))
                    .Append(SubGlyph).Append(Ansi.Reset);
            return sharedSb.ToString();
        }
        Rgb bg = backgroundRole;
        var sb = new StringBuilder(128);
        sb.Append(Bg(bg)).Append(' ');
        foreach (var run in runs)
            sb.Append(Fg(run.Fg)).Append(run.Text);
        sb.Append(' ').Append(Ansi.Reset)
          .Append(Fg(bg)).Append(SeparatorGlyph).Append(Ansi.Reset);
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
            int fgEnd = SgrEnd(prompt, p, foreground: true);
            bool arrow = fgEnd > 0 && fgEnd < prompt.Length && prompt[fgEnd] == SeparatorGlyph[0]
                && string.CompareOrdinal(prompt, fgEnd + 1, reset, 0, reset.Length) == 0;
            int bgStart = fgEnd + 1 + reset.Length;
            int bgEnd = arrow ? SgrEnd(prompt, bgStart, foreground: false) : -1;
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

    /// <summary>
    /// End (exclusive) of a foreground or background SGR, or -1. Recognizes TrueColor/256
    /// (<c>\e[38;...m</c>, <c>\e[48;...m</c>) and basic 8-color (<c>\e[3Xm</c>, <c>\e[4Xm</c>).
    /// </summary>
    private static int SgrEnd(string text, int start, bool foreground)
    {
        if (start < 0 || start + 5 > text.Length) return -1;
        if (text[start] != Ansi.Esc || text[start + 1] != '[') return -1;
        if (text[start + 2] != (foreground ? '3' : '4')) return -1;
        if (text[start + 3] == '8' && text[start + 4] == ';')
        {
            int end = text.IndexOf('m', start + 5);
            return end >= 0 ? end + 1 : -1;
        }
        if (text[start + 3] >= '0' && text[start + 3] <= '7' && text[start + 4] == 'm')
            return start + 5;
        return -1;
    }

    /// <summary>Closes a shared-background left ribbon with a real powerline end arrow.</summary>
    public string FinishLeftShared(string prompt)
    {
        if (SharedBackground is not Rgb shared) return prompt;
        string tail = Fg(SubSeparator) + SubGlyph + Ansi.Reset;
        int at = prompt.LastIndexOf(tail, StringComparison.Ordinal);
        if (at < 0) return prompt;
        string end = Ansi.Reset + Fg(shared) + SeparatorGlyph + Ansi.Reset;
        return prompt[..at] + end + prompt[(at + tail.Length)..];
    }

    /// <summary>A right-aligned block: left-pointing cap instead of a trailing separator.</summary>
    public string RightBlock(string text, Rgb role) => RightBlockRuns([(text, role)]);

    /// <summary>
    /// Right prompt content: one or more runs after a left-pointing cap (p10k draws the
    /// duration there, then the current time). Plain styles emit coloured runs; Classic keeps
    /// every run on its shared ribbon with a thin left-pointing separator; Rainbow gives each
    /// run its own block, with the next block's background shaping the seam arrow.
    /// </summary>
    public string RightBlockRuns(IReadOnlyList<(string Text, Rgb Role)> runs)
    {
        if (runs.Count == 0) return "";
        if (!Powerline)
        {
            var plain = new StringBuilder();
            foreach (var run in runs)
                plain.Append(Fg(run.Role)).Append(' ').Append(run.Text).Append(Ansi.Reset);
            return plain.ToString();
        }
        string cap = SeparatorGlyph == ">" ? "<" : "\uE0B2";
        if (SharedBackground is Rgb shared)
        {
            var sb = new StringBuilder(128);
            sb.Append(Fg(shared)).Append(cap).Append(Ansi.Reset).Append(Bg(shared));
            for (int i = 0; i < runs.Count; i++)
            {
                if (i > 0)
                    sb.Append(' ').Append(Fg(SubSeparator)).Append(RightSubGlyph).Append(' ');
                sb.Append(Fg(runs[i].Role)).Append(' ').Append(runs[i].Text);
            }
            sb.Append(' ').Append(Ansi.Reset);
            return sb.ToString();
        }
        var blocks = new StringBuilder(160);
        for (int i = 0; i < runs.Count; i++)
        {
            Rgb bg = runs[i].Role;
            if (i == 0)
                blocks.Append(Fg(bg)).Append(cap).Append(Ansi.Reset);
            else
                blocks.Append(Fg(bg)).Append(cap); // seam: drawn on the previous block's background
            blocks.Append(Bg(bg)).Append(Fg(BlockText)).Append(' ').Append(runs[i].Text).Append(' ');
        }
        blocks.Append(Ansi.Reset);
        return blocks.ToString();
    }

    private string RightSubGlyph => SeparatorGlyph == ">" ? "<" : "\uE0B3";
}
