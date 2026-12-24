using System.Text;

namespace W10k.Segments;

public readonly record struct Rgb(byte R, byte G, byte B);

/// <summary>Palette and layout a preset renders with (S8, S18).</summary>
public sealed record PromptStyle(
    PromptColor DirFg,
    PromptColor CleanFg,
    PromptColor DirtyFg,
    PromptColor ConflictFg,
    PromptColor StagedFg,
    PromptColor UnstagedFg,
    PromptColor UntrackedFg,
    PromptColor OkFg,
    PromptColor FailFg,
    PromptColor DurationFg,
    PromptColor TimeFg,
    bool Powerline,
    string SeparatorGlyph,
    bool ShowDuration,
    PromptColor? SharedBackground = null,
    PromptColor BlockText = default,
    PromptColor DirBlockText = default,
    PromptColor? SeparatorColor = null)
{
    /// <summary>Color depth this style emits (S14/S17): TrueColor, xterm 256 indices or basic ANSI 8.</summary>
    public ColorMode Mode { get; init; } = ColorMode.TrueColor;

    private PromptColor SubSeparator => SeparatorColor ?? PromptColor.Xterm(246);

    /// <summary>
    /// Applies W10K_COLOR_&lt;ROLE&gt; overrides (S21) on top of the preset palette. RIBBON only
    /// overrides shared-ribbon presets (Classic); other roles map straight to their field.
    /// </summary>
    public PromptStyle WithColors(IReadOnlyDictionary<ColorRole, PromptColor>? overrides)
    {
        if (overrides is null || overrides.Count == 0) return this;
        PromptColor Pick(ColorRole role, PromptColor current) =>
            overrides.TryGetValue(role, out PromptColor c) ? c : current;
        return this with
        {
            DirFg = Pick(ColorRole.Dir, DirFg),
            CleanFg = Pick(ColorRole.Clean, CleanFg),
            DirtyFg = Pick(ColorRole.Dirty, DirtyFg),
            ConflictFg = Pick(ColorRole.Conflict, ConflictFg),
            StagedFg = Pick(ColorRole.Staged, StagedFg),
            UnstagedFg = Pick(ColorRole.Unstaged, UnstagedFg),
            UntrackedFg = Pick(ColorRole.Untracked, UntrackedFg),
            OkFg = Pick(ColorRole.Ok, OkFg),
            FailFg = Pick(ColorRole.Fail, FailFg),
            DurationFg = Pick(ColorRole.Duration, DurationFg),
            TimeFg = Pick(ColorRole.Time, TimeFg),
            SharedBackground = SharedBackground is PromptColor ribbon && overrides.TryGetValue(ColorRole.Ribbon, out PromptColor newRibbon)
                ? newRibbon
                : SharedBackground,
            BlockText = Pick(ColorRole.BlockText, BlockText),
            DirBlockText = Pick(ColorRole.DirText, DirBlockText),
            SeparatorColor = overrides.TryGetValue(ColorRole.Separator, out PromptColor sep) ? sep : SeparatorColor,
        };
    }

    /// <summary>
    /// Palettes mirror p10k's wizard templates (internal/wizard.zsh lean/classic/rainbow/pure
    /// and their git formatters). Roles are the exact values p10k writes: fixed xterm indices
    /// (Lean 31 dir, 76 clean, 178 modified, 39 untracked, 196 conflict, 101 duration, 66 time;
    /// Classic same roles on ribbon 238 with 248 text and duration) and, for Rainbow/Pure, the
    /// terminal theme's own ANSI slots (4 blue, 2 green, 3 yellow, 1 red, 0 black, 7 white,
    /// 5 magenta) so the look adapts to the user's color scheme instead of baking one theme in.
    /// </summary>
    public static PromptStyle ForPreset(PromptPreset preset, PromptSeparator sep, ColorMode mode = ColorMode.TrueColor)
    {
        string glyph = sep == PromptSeparator.Ascii ? ">" : "\uE0B0";
        var style = preset switch
        {
            // p10k Rainbow: theme blue dir block (%4F bg, %254F text), one semantic VCS block
            // on theme blue/green/yellow (clean 2, modified 3, untracked 2) with black text and
            // red conflicts, yellow duration block, white theme time block; black text on blocks.
            PromptPreset.Rainbow => new PromptStyle(
                PromptColor.Theme(4), PromptColor.Theme(2), PromptColor.Theme(3), PromptColor.Theme(1),
                PromptColor.Theme(0), PromptColor.Theme(0), PromptColor.Theme(0),
                PromptColor.Xterm(76), PromptColor.Xterm(196), PromptColor.Theme(3),
                PromptColor.Theme(7),
                Powerline: true, glyph, ShowDuration: true,
                BlockText: PromptColor.Theme(0), DirBlockText: PromptColor.Xterm(254)),
            // p10k Classic: one dark-gray ribbon (bg 238) with fixed 256-color text:
            // dir 31, clean 76, modified 178, untracked 39, conflict 196, duration 248, time 66.
            PromptPreset.Classic => new PromptStyle(
                PromptColor.Xterm(31), PromptColor.Xterm(76), PromptColor.Xterm(178), PromptColor.Xterm(196),
                PromptColor.Xterm(178), PromptColor.Xterm(178), PromptColor.Xterm(39),
                PromptColor.Xterm(76), PromptColor.Xterm(196), PromptColor.Xterm(248),
                PromptColor.Xterm(66),
                Powerline: true, glyph, ShowDuration: true,
                SharedBackground: PromptColor.Xterm(238), BlockText: PromptColor.Xterm(248),
                DirBlockText: PromptColor.Xterm(248)),
            // p10k Pure: theme blue dir, theme magenta prompt char (red on failure), gray 242
            // for vcs and time, theme yellow duration (shown above the threshold).
            PromptPreset.Pure => new PromptStyle(
                PromptColor.Theme(4), PromptColor.Xterm(242), PromptColor.Xterm(242), PromptColor.Xterm(242),
                PromptColor.Xterm(242), PromptColor.Xterm(242), PromptColor.Xterm(242),
                PromptColor.Theme(5), PromptColor.Theme(1), PromptColor.Theme(3),
                PromptColor.Xterm(242),
                Powerline: false, glyph, ShowDuration: true),
            // p10k Lean: fixed 256 colors: dir 31, clean 76, modified 178, untracked 39,
            // conflict 196, duration 101, time 66, prompt char 76/196.
            _ => new PromptStyle(
                PromptColor.Xterm(31), PromptColor.Xterm(76), PromptColor.Xterm(178), PromptColor.Xterm(196),
                PromptColor.Xterm(178), PromptColor.Xterm(178), PromptColor.Xterm(39),
                PromptColor.Xterm(76), PromptColor.Xterm(196), PromptColor.Xterm(101),
                PromptColor.Xterm(66),
                Powerline: false, glyph, ShowDuration: true),
        };
        return style with { Mode = mode };
    }

    /// <summary>
    /// Foreground SGR for a color in this style's color depth (S14/S18). Theme colors always
    /// emit basic ANSI SGR (30-37) because only the terminal knows their RGB; xterm indices
    /// emit their index in 256 mode and their palette RGB in TrueColor.
    /// </summary>
    public string Fg(PromptColor c)
    {
        if (c.Kind == PromptColorKind.Theme) return Ansi.Fg8(c.Index);
        if (c.Kind == PromptColorKind.Xterm && Mode == ColorMode.Ansi256) return Ansi.Fg256(c.Index);
        Rgb rgb = ResolveRgb(c);
        return Mode switch
        {
            ColorMode.Ansi256 => Ansi.Fg256(Xterm256.Nearest(rgb)),
            ColorMode.Ansi8 => Ansi.Fg8(Ansi8.Nearest(rgb)),
            _ => Ansi.Fg(rgb.R, rgb.G, rgb.B),
        };
    }

    /// <summary>Background SGR for a color in this style's color depth.</summary>
    public string Bg(PromptColor c)
    {
        if (c.Kind == PromptColorKind.Theme) return Ansi.Bg8(c.Index);
        if (c.Kind == PromptColorKind.Xterm && Mode == ColorMode.Ansi256) return Ansi.Bg256(c.Index);
        Rgb rgb = ResolveRgb(c);
        return Mode switch
        {
            ColorMode.Ansi256 => Ansi.Bg256(Xterm256.Nearest(rgb)),
            ColorMode.Ansi8 => Ansi.Bg8(Ansi8.Nearest(rgb)),
            _ => Ansi.Bg(rgb.R, rgb.G, rgb.B),
        };
    }

    private static Rgb ResolveRgb(PromptColor c) =>
        c.Kind == PromptColorKind.Xterm ? Xterm256.Value(c.Index) : new Rgb(c.R, c.G, c.B);

    /// <summary>True when powerline blocks share one ribbon background (Classic).</summary>
    public bool SharedBlock => SharedBackground.HasValue;

    private string SubGlyph => SeparatorGlyph == ">" ? ">" : "\uE0B1";

    /// <summary>Renders one block: plain run, shared-ribbon block, or role-coloured block.</summary>
    public string Block(string text, PromptColor role, PromptColor? foreground = null)
    {
        if (!Powerline) return Fg(role) + text + Ansi.Reset;
        if (SharedBackground is PromptColor shared)
        {
            return Bg(shared)
                 + Fg(role) + " " + text + " "
                 + Fg(SubSeparator) + SubGlyph + Ansi.Reset;
        }
        PromptColor bg = role;
        PromptColor fg = foreground ?? BlockText;
        var sb = new StringBuilder(text.Length + 40);
        sb.Append(Bg(bg)).Append(Fg(fg))
          .Append(' ').Append(text).Append(' ').Append(Ansi.Reset)
          .Append(Fg(bg)).Append(SeparatorGlyph).Append(Ansi.Reset);
        return sb.ToString();
    }

    /// <summary>One powerline block whose text carries several foreground runs (Git status).</summary>
    public string BlockRuns(IReadOnlyList<(string Text, PromptColor Fg)> runs, PromptColor backgroundRole)
    {
        if (runs.Count == 0) return "";
        if (!Powerline)
        {
            var plain = new StringBuilder();
            foreach (var run in runs)
                plain.Append(Fg(run.Fg)).Append(run.Text).Append(Ansi.Reset);
            return plain.ToString();
        }
        if (SharedBackground is PromptColor shared)
        {
            var sharedSb = new StringBuilder(128);
            sharedSb.Append(Bg(shared)).Append(' ');
            foreach (var run in runs)
                sharedSb.Append(Fg(run.Fg)).Append(run.Text);
            sharedSb.Append(' ').Append(Fg(SubSeparator))
                    .Append(SubGlyph).Append(Ansi.Reset);
            return sharedSb.ToString();
        }
        PromptColor bg = backgroundRole;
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
        if (SharedBackground is not PromptColor shared) return prompt;
        string tail = Fg(SubSeparator) + SubGlyph + Ansi.Reset;
        int at = prompt.LastIndexOf(tail, StringComparison.Ordinal);
        if (at < 0) return prompt;
        string end = Ansi.Reset + Fg(shared) + SeparatorGlyph + Ansi.Reset;
        return prompt[..at] + end + prompt[(at + tail.Length)..];
    }

    /// <summary>A right-aligned block: left-pointing cap instead of a trailing separator.</summary>
    public string RightBlock(string text, PromptColor role) => RightBlockRuns([(text, role)]);

    /// <summary>
    /// Right prompt content: one or more runs after a left-pointing cap (p10k draws the
    /// duration there, then the current time). Plain styles emit coloured runs; Classic keeps
    /// every run on its shared ribbon with a thin left-pointing separator; Rainbow gives each
    /// run its own block, with the next block's background shaping the seam arrow.
    /// </summary>
    public string RightBlockRuns(IReadOnlyList<(string Text, PromptColor Role)> runs)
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
        if (SharedBackground is PromptColor shared)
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
            PromptColor bg = runs[i].Role;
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
