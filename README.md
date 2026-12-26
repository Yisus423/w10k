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
w10k doctor        # startup file, prompt ownership, encoding, colors, glyphs, fonts, gitstatusd
w10k doctor -Fix   # add the missing startup import and set UTF-8 output
```

## Configure

```pwsh
w10k configure   # wizard: font/glyphs, style, colors, height, transient, right prompt, time
w10k status      # current settings, sources, items and warnings
w10k reload      # re-read W10K_* env vars and custom item functions
```

Each step shows every option with its own live preview, like `p10k configure`
and `tide configure`:

| step | question |
| --- | --- |
| 1 | does this look like a diamond? (no -> ASCII) |
| 2 | Lean / Classic / Rainbow / Pure |
| 3 | prompt colors: TrueColor (24-bit) / 256 colors / 8 colors |
| 4 | one line / two lines |
| 5 | transient prompt |
| 6 | duration at the right edge |
| 7 | current time: No / 12-hour / 24-hour |
| 8 | save the settings or print them as env assignments |

Keys: `1..4` pick, `y`/`n` answer, `r` restarts, `q` quits, `Esc` quits.

Settings come from `W10K_*` environment variables; there is no config file.
`w10k configure` writes only the seven settings it owns (`W10K_PRESET`,
`W10K_SEPARATOR`, `W10K_COLOR_MODE`, `W10K_HEIGHT`, `W10K_TRANSIENT`,
`W10K_RIGHT_PROMPT`, `W10K_TIME`) as Windows User-scope environment variables,
mirrors them into the current process and applies them immediately. Choosing
`(p)` prints `$env:W10K_* = '...'` lines instead of saving.

## Configuration (environment variables)

Configuration is environment-only. Each key is resolved in this order:

1. the current process environment (`$env:W10K_*`),
2. the Windows User-scope environment (what `w10k configure` and
   `[Environment]::SetEnvironmentVariable(..., 'User')` write),
3. the default.

There is no config file, no JSON and no `W10K_CONFIG_PATH`. w10k reads the
environment at import, on `w10k reload`, and after the wizard saves, so after
changing `$env:W10K_*` in a session run `w10k reload` (new shells pick up the
User-scope values at import).

| variable | values | default |
| --- | --- | --- |
| `W10K_PRESET` | `lean`, `classic`, `rainbow`, `pure` | `lean` |
| `W10K_SEPARATOR` | `nerd`, `ascii` | `nerd` |
| `W10K_HEIGHT` | `one`, `two` | `one` |
| `W10K_TRANSIENT` | `true`/`false` (`1`/`0`, `yes`/`no`, `on`/`off`) | `false` |
| `W10K_RIGHT_PROMPT` | boolean, same spellings | `false` |
| `W10K_TIME` | `none`, `12`, `24` | `none` |
| `W10K_COLOR_MODE` | `truecolor`, `256`, `8`, `auto` | `auto` (detect) |
| `W10K_DURATION_THRESHOLD` | milliseconds (integer >= 0) | `2000` |
| `W10K_WAIT_BUDGET` | milliseconds (integer >= 0) | `50` |
| `W10K_LEFT_ITEMS` | item names, comma or space separated | default layout |
| `W10K_RIGHT_ITEMS` | item names, comma or space separated | default layout |
| `W10K_COLOR_<ROLE>` | color syntax below | preset palette |

Invalid values fall back to their defaults and are listed as warnings by
`w10k status` and `w10k doctor`. Personal palettes belong in your own profile
or User-scope env, never in the repo presets:

```pwsh
$env:W10K_COLOR_DIR = '#59C2FF'
$env:W10K_COLOR_RIBBON = 'theme:4'
```

## Items and layout

`W10K_LEFT_ITEMS` and `W10K_RIGHT_ITEMS` choose the segments and their order.
Built-ins are `dir`, `git`, `duration`, `time`, `status` and `newline`, plus
any custom items you define below. An unset list uses the default layout:

| mode | left | right |
| --- | --- | --- |
| right prompt off | `dir git duration time status` | (none) |
| right prompt on, one line | `dir git status` | `duration time` |
| two lines | `dir git duration time newline status` | (none) |

An explicit list owns its order, and an explicit non-empty right list turns
the right prompt on. `newline` moves the line break into the item list.
Right-side `duration` and `time` use the shared right-block renderer (Classic
ribbon, Rainbow blocks); other right items render inline in the right block.

## Custom items

Custom items are PowerShell functions named `w10k_item_<name>` (synchronous)
or `w10k_command_<name>` (asynchronous command). They are resolved once at
import and on `w10k reload`, and only invoked when `<name>` appears in the
active left or right item list. Define them in your profile (or current
session) and run `w10k reload` after editing them in the same session.

### Fast sync items: `w10k_item_<name>`

```pwsh
function global:w10k_item_hello {
    param($Context)
    [pscustomobject]@{ Text = 'hi'; Foreground = '#00ff00'; Background = 'ansi:4' }
}
$env:W10K_LEFT_ITEMS = 'dir hello git status'
```

- Return a string (styled by the preset) or an object/hashtable with `Text`
  and optional `Foreground` / `Background` (same color syntax as
  `W10K_COLOR_<ROLE>`).
- `$Context` exposes `Cwd`, `Success`, `DurationMs`, `Now`, `Ascii`, and
  `Git` (`null` outside a repository; otherwise `Branch`, `Ahead`, `Behind`,
  `Staged`, `Unstaged`, `Untracked`, `Conflicted`, `RepoState`).
- Sync items run on the prompt path, so they block the prompt. Keep them to
  in-memory lookups; anything over 50 ms is flagged as slow by `w10k status`
  and `w10k doctor` with a hint to move it to a command item.
- A thrown error omits the item and is reported by `w10k status` / `doctor`.

### Async command items: `w10k_command_<name>`

```pwsh
function global:w10k_command_node {
    @{
        Command   = 'node'
        Arguments = '--version'
        Pattern   = 'v(?<value>[\d.]+)'
        Format    = 'node {value}'
        Prefix    = ''
        Suffix    = ''
        CacheMs   = 30000
        TimeoutMs = 10000
    }
}
$env:W10K_RIGHT_ITEMS = 'duration time node'
```

- The function is a pure descriptor evaluated at import/reload, never per
  prompt. Fields: `Command`, `Arguments`, optional `Pattern`, `Format`
  (default `{value}`), `Prefix`, `Suffix`, `CacheMs` (default 30000),
  `TimeoutMs` (default 10000), and optional `Foreground` / `Background`.
- `Pattern` is a .NET regular expression searched multiline in trimmed
  stdout; the `value` group (else the first group, else the whole match) is
  substituted into `{value}`. Without `Pattern`, trimmed stdout is used.
- The engine runs the command in the background and caches the formatted
  result per working directory. The prompt renders only the cached value: the
  first render shows nothing, the value appears on the next prompt, and it
  refreshes after `CacheMs` (one in-flight request per name + directory).
- A timeout kills the process tree and keeps the last good value; a failure
  keeps the last good value, backs off at least `max(1000, CacheMs)` ms, and
  is reported by `w10k status` / `doctor`.
- If both `w10k_item_<name>` and `w10k_command_<name>` exist, the sync item
  wins with a warning. Names colliding with built-ins (`dir`, `git`,
  `duration`, `time`, `status`, `newline`) are ignored with a warning.

Agents extending w10k should load `skills/w10k-extend/SKILL.md`.

## Known limitations and gaps

- Async command values update on the next prompt; w10k does not repaint
  mid-line on Windows.
- The command cache is in memory per shell: each new shell runs the command
  once per directory before its value appears.
- Sync custom items block the prompt; they are for fast lookups only.
- Right-side items other than `duration` and `time` render inline in the
  right block instead of preset block styles.
- `w10k configure` writes only its seven keys; color overrides, item lists
  and thresholds are left untouched.
- `w10k status` / `doctor` report invalid env values, unknown items and
  failing or slow items as warnings; `doctor -Fix` does not edit environment
  variables.
- No JSON config or migration path exists (there was no released version).
- Pure stays single-line without context/virtualenv segments, and the
  duration threshold is one shared value rather than per-preset.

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

## Colors

The presets use p10k's exact palette roles, in two color spaces:

- **Fixed xterm indices** (31 directory, 76 clean/prompt ok, 178 modified/staged,
  39 untracked, 196 conflict/prompt error, 101 Lean duration, 66 time, 238
  Classic ribbon, 248 Classic text and duration, 242 Pure grey, 254 Rainbow
  path text). p10k emits them as 24-bit RGB
  when the terminal supports it, as the xterm index (`\e[38;5;n`) in 256-color
  mode, and as the nearest basic ANSI color in 8-color mode.
- **Terminal theme slots 0-7** (Rainbow's blue directory, green clean, yellow
  modified/duration, white time; Pure's blue, magenta prompt, red failure,
  yellow duration). These always emit basic SGR (`\e[3Xm` / `\e[4Xm`) in
  every color mode, exactly like p10k's `%4F` / `%2F`: the terminal's own
  scheme (for example Ayu Gold) decides the RGB, so Rainbow and Pure adapt to
  it instead of baking a theme into the prompt.

What reaches the terminal still follows the resolved color mode:

- **TrueColor** (`\e[38;2;r;g;b`) when the terminal says so: Windows Terminal
  (`WT_SESSION`), VS Code (`TERM_PROGRAM=vscode`), WezTerm, iTerm2, or
  `COLORTERM`/`TERM` containing `truecolor`/`24bit`.
- **xterm 256-color** (`\e[38;5;n`) everywhere else. Fixed roles use their
  exact palette index; theme slots stay basic SGR.
- **8 colors** (`\e[3Xm` / `\e[4Xm`) when picked in the wizard: fixed roles
  map by nearest basic ANSI color (blue directory, green clean, yellow
  dirty/duration, red conflict, cyan time), like p10k's 8-color style. Theme
  slots are already basic.

`W10K_COLOR_MODE` selects the mode: `truecolor`, `256`, `8`, or `auto` (or
unset) for terminal detection. The wizard's step 3 **Prompt colors** (p10k's
`Prompt Colors`) writes the same variable as a User-scope env var; there is
no separate config value. `w10k doctor` prints the resolved mode and where
it came from.

Every palette role can be overridden with `W10K_COLOR_<ROLE>`:

- roles: `DIR`, `CLEAN`, `DIRTY`, `CONFLICT`, `STAGED`, `UNSTAGED`,
  `UNTRACKED`, `OK`, `FAIL`, `DURATION`, `TIME`, `RIBBON` (shared-ribbon
  presets), `BLOCK_TEXT`, `DIR_TEXT`, `SEPARATOR` (thin sub-separator glyph);
- syntax: `#RRGGBB`, an xterm index `16`-`255`, `ansi:0-7` / `theme:0-7`
  (basic terminal-theme slot), or `none` / `default` (no override);
- an invalid value is ignored with a warning in `w10k status` / `w10k doctor`.

Personal palettes (such as Ayu Gold) belong in your own profile env
assignments, never in the repo presets.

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

## Command duration

The duration of the last command comes from PowerShell's own history
(`Get-History -Count 1`), so measuring it costs nothing extra. It is shown only
when it reaches `DurationThresholdMs` (default 2000) and it is written the way
p10k and Tide write it: rounded whole seconds with only the units that carry
value.

| elapsed | shown |
| --- | --- |
| 3.2 s | `3s` |
| 65 s | `1m 5s` |
| 4567 s | `1h 16m 7s` |
| 90061 s | `1d 1h 1m 1s` |

No milliseconds and no parentheses, so the number stays scannable at a glance.
Pressing Enter on an empty line shows nothing: PowerShell adds no history entry,
so there is no new duration to report instead of repeating the previous one.

Placement: inline with the prompt, or at the right edge when `RightPrompt` is
on. The right block is drawn with the cursor saved and restored (`DECSC`/`DECRC`)
because PSReadLine takes the cursor position after the prompt as the input
origin; without it you would type at the far right.

Known limitation: p10k and Tide hide the right prompt as soon as the text you
type reaches it. PSReadLine exposes no hook for that, so a long input line can
overlap the right block. Everything else about it (colors, position, silence
under the threshold) matches the references.

Where it differs from them: Tide truncates seconds (`456700 ms` -> `7m 36s`)
while p10k rounds (`7m 37s`); w10k follows p10k.

## Current time

The wizard's last question, like p10k's `Show current time?`, writes
`W10K_TIME`: `none` (default), `12` or `24`.

| value | shown at 16:23:42 |
| --- | --- |
| `24` | `16:23:42` |
| `12` | `04:23:42 PM` |

When the right prompt is on, the time sits on the right edge right after the
duration; otherwise it follows the duration inline. The wizard previews each
option with p10k's sample time (`16:23:42` / `04:23:42 PM`) so the choice is
deterministic, while the real prompt reads the system clock.

## Tests and CI

Run the checks locally from the repository root:

```pwsh
dotnet test tests/W10k.Core.Tests
foreach ($n in 'colors', 'duration', 'duration-stale', 'time', 'extend') {
    pwsh -NoProfile -File "tests/$n-sim.ps1"
}
# Pester 5 (Windows may bundle Pester 3)
Install-Module Pester -MinimumVersion 5.0 -MaximumVersion 5.99.99 -Scope CurrentUser -Force
Invoke-Pester -Path tests
./scripts/install.ps1 -Destination (Join-Path $env:TEMP 'w10k-modules') -NoProfileImport
```

`.github/workflows/ci.yml` runs the same checks on `windows-latest` from a clean
checkout: fetches `gitstatusd`, runs the C# suite and the five prompt
simulations, installs Pester 5 and runs `tests/*.Tests.ps1` (startup discovery
and installer lock/side-by-side behavior), and installs the module into a
temporary destination with `-NoProfileImport`.

## Before 1.0

- **Automated tests in a clean environment.** Covered by
  `.github/workflows/ci.yml` on GitHub Actions `windows-latest` (see "Tests and
  CI"). Remaining release follow-up: staging/rollback for partial install copies
  (tracked in `odd/HANDOFF.md` Backlog).

## Licenses

W10k is MIT. `gitstatusd` and the MSYS2 runtime are bundled as separate
binaries under GPL-3.0; see THIRD-PARTY-NOTICES.md.
