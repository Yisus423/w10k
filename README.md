# w10k

A fast, native prompt for PowerShell 7.4+ — the p10k/Tide feel on Windows,
without a scripting language in the hot path.

- **In-memory C# engine** (`net9.0`): the prompt is composed in microseconds.
- **Async git status** via `gitstatusd`, a persistent daemon started once per
  shell and asked over pipes. Warm requests beat `git status` by ~2x.
- **Never blocks**: `Render` waits at most 50 ms for a fresh status, otherwise
  it uses the last cached status of the same repository.
- **Per-directory cache persisted to disk**, so a new shell shows git on its
  first prompt.
- **One line by default**, two-line opt-in; presets Lean, Classic, Rainbow
  (powerline), Pure.

## Install

```pwsh
./scripts/install.ps1
```

The installer checks PowerShell 7.4+, the CurrentUser ExecutionPolicy and the
Nerd Font that Windows Terminal is actually configured with, builds the module,
copies it to `<Documents>\PowerShell\Modules\W10k\<version>` and offers to add
`Import-Module W10k` to the file that actually starts your shell.

That is not always `$PROFILE`. A Windows Terminal profile that runs
`pwsh -NoProfile` and dot-sources its own file never loads `$PROFILE`, so the
installer reads the terminal's profile command lines and edits the script that
defines `prompt`, appending the import after it because the last definition
wins.

Then verify the machine:

```pwsh
w10k doctor        # startup file, prompt ownership, encoding, glyphs, fonts, gitstatusd
w10k doctor -Fix   # add the missing startup import and set UTF-8 output
```

## Configure

```pwsh
w10k configure   # wizard: font/glyphs, style, height, transient, right prompt
w10k status      # current settings and cache size
```

Each step shows every option with its own live preview, like `p10k configure`
and `tide configure`:

| step | question |
| --- | --- |
| 1 | does this look like a diamond? (no -> ASCII) |
| 2 | Lean / Classic / Rainbow / Pure |
| 3 | one line / two lines |
| 4 | transient prompt |
| 5 | duration at the right edge |
| 6 | overwrite the config or print it |

Keys: `1..4` pick, `y`/`n` answer, `r` restarts, `q` quits, `Esc` quits.
Settings live in `~/.config/w10k/w10k.json` (override with `W10K_CONFIG_PATH`).

## Glyphs show as `?`

Two different causes, both checked by `w10k doctor`:

- **Encoding**: when the console output encoding cannot carry `❯ ↑ ↓ ✖` or the
  powerline separator, the encoder substitutes `?`. w10k detects this at import,
  switches to UTF-8, and falls back to ASCII if UTF-8 is not possible.
- **Font**: Windows Terminal silently falls back when `font.face` is not an
  installed family. A Nerd Font exposes two names - the legacy family
  (`JetBrainsMono NF`) and the typographic family
  (`JetBrainsMono Nerd Font`). Both are valid, and `w10k doctor` lists the ones
  that exist.

## How it works

Phase 1 renders directory, last-command status and duration from memory.
Phase 2 asks `gitstatusd` for the current repository's status and waits up to
`WaitBudgetMs` (default 50). A slow or cold daemon never blocks the prompt: the
cached status of the same repository is shown instead and the fresh one lands on
the next prompt. Mid-line redraw is intentionally not used (it is not reliable
on Windows).

## Performance

BenchmarkDotNet (ShortRun, this machine): Lean render 5.3 us / 4.4 KB,
Rainbow 7.7 us / 5.4 KB. Warm git status: gitstatusd ~60 ms vs `git status`
~127 ms on a mid-size repo. `scripts/bench-compare.ps1` reproduces this and
compares against Oh My Posh / Starship when installed.

## Licenses

W10k is MIT. `gitstatusd` and the MSYS2 runtime are bundled as separate
binaries under GPL-3.0; see THIRD-PARTY-NOTICES.md.
