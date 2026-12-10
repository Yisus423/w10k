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
./scripts/install.ps1 -AddToProfile
```

The installer checks PowerShell 7.4+, the CurrentUser ExecutionPolicy and (when
possible) a Nerd Font, builds the module, and copies it to
`<Documents>\PowerShell\Modules\W10k\<version>`.

## Configure

```pwsh
w10k configure   # live preview; keys 1-4 presets, s separator, l two-line, t transient, r right prompt
w10k status      # current settings and cache size
```

Settings live in `~/.config/w10k/w10k.json` (override with `W10K_CONFIG_PATH`).
ASCII separators are available for terminals without a Nerd Font.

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
