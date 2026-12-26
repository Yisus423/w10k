# w10k handoff — next sessions (2026-12-16)

State: branch `feat/w10k-v1`, HEAD: tip of `feat/w10k-v1`, module manifest 0.3.10 (Session 2 docs called it 0.4.0; not bumped). Current behavior specs live in `odd/tasks/w10k.md` (S1–S25, T1–T41, L1–L47). Worktree clean after the Session 3 docs commit; push/PR/merge stay user decisions.

## Session 1 — Shell startup performance (done 2026-12-16, commit `296c580`)

Result: `W10k.psm1` loads `W10k.Core.dll` with `[System.Reflection.Assembly]::LoadFrom` (guard: same-path re-import reuses it, a different copy in the session fails loudly) and `Enable-W10kTransient` returns early when transient is off and no handler was installed, so import no longer autoloads PSReadLine. See `odd/tasks/w10k.md` T21/L27.

Correction to the earlier numbers: `Add-Type -Path` was ~16 ms warm (224 ms on the process's first call), not ~1.5 s. `Import-Module W10k` was ~365 ms; process-start-to-ready ~1020 ms (~600 ms of which is pwsh itself before the module runs). Fresh-shell medians (`pwsh -NoProfile -NonInteractive`, N=11): import 365 → 240 ms, start-to-ready 1020 → 874 ms. `dotnet test tests/W10k.Core.Tests`: 55/55. This user's profile calls `Set-PSReadLineOption` before importing W10k, so their interactive shell only gains the DLL-load part (~10 ms warm, ~100 ms cold).

Installed 0.3.0: psm1/psd1 updated; `W10k.Core.dll` copy was refused because a running pwsh holds it (same C# source). Rerun `scripts/install.ps1 -Force -NoProfileImport` after closing all PowerShell windows to refresh the binary.

Remaining warm W10k import cost: Engine.Start ~70 ms, W10kConfig.Load ~42 ms, glyph check ~17 ms, manifest+parse ~100 ms. Most of the profile startup is still `Terminal-Icons` (~1.8 s) and `zoxide` (~0.85 s); ask before touching.

## Palette parity with p10k/tide (done 2026-12-19, 0.3.9; follow-up 0.3.10)

Verification of user's question found w10k's presets did NOT match p10k or tide: Lean used a custom pastel palette, Classic only partially matched, Rainbow hardcoded Ayu RGBs, Pure used grey 247 and wrong prompt colors. Implemented `PromptColor` (`Rgb` / `Xterm(16-255)` / `Theme(0-7)`) and retargeted every preset to p10k's exact wizard/config roles:

- **Lean**: dir 31, clean 76, modified/staged/unstaged 178, conflict 196, untracked 39, prompt ok 76/error 196, duration 101, time 66 (all Xterm). p10k's separate STATUS segment (70/160) is not a w10k segment; its prompt char is 76/196.
- **Classic**: same roles on shared ribbon bg 238 with block text 248; duration 248, time 66 (all Xterm).
- **Rainbow**: dir bg Theme 4 + Xterm 254 text; VCS clean bg Theme 2, modified bg Theme 3, conflict count Theme 1, block text Theme 0; duration bg Theme 3 with Theme 0 text; time bg Theme 7 with Theme 0 text; prompt 76/196 Xterm.
- **Pure**: dir Theme 4, VCS/time Xterm 242, prompt Theme 5/1, duration Theme 3; duration shown above the threshold (inline, or right edge when RightPrompt is on), time hidden by default.
- Rendering: `Theme` roles always emit basic SGR (`\e[3Xm`/`\e[4Xm`) in every mode, so Rainbow/Pure follow the terminal scheme (Ayu Gold) instead of baking RGB. `Xterm` roles emit 24-bit RGB in TrueColor, the index in Ansi256, and nearest basic via `Ansi8.Nearest` in Ansi8.
- Tide's named palette (0087AF/31, 5FD700/76, D7AF00/178, 00AFFF/39, 5FAF00/70) matches Lean/Classic roles.
- Evidence: 109/109 C# tests; `tests/colors-sim.ps1` 12/12 PASS (also clears NO_COLOR/TERM=dumb so redirected hosts keep SGR; theme slots basic in TrueColor/256, Rainbow 256 has no truecolor, Lean 256 indices only, Lean 8 basic only); time/duration/stale sims PASS; ConPTY wizard run saved `Ansi8` and previewed step 3; built `out/W10k-o3`; installed 0.3.9 side-by-side and probed installed module (version, doctor `colors TrueColor (auto)`, prompts in truecolor/256/8). See `odd/tasks/w10k.md` T33/L40. Review assess (`--base-ref ffd9776 --committed-only`): `medium` (`executable_change`), `review_due: false`, `under_budget`.
- **Follow-up (0.3.10):** user asked how the other presets stood. Checked the real configs vs the wizard previews: `p10k-classic.zsh:557` uses duration 248 (the wizard classic preview shows 101), and `p10k-pure.zsh:49/114` shows `command_execution_time` in yellow Theme 3 (w10k had Pure duration off). Classic now uses Xterm 248; Pure shows its Theme 3 duration above the threshold and the wizard asks Pure's right-prompt placement (left/right like p10k's `ask_use_rprompt`). See `odd/tasks/w10k.md` T34/L41.

## Preset parity (done 2026-12-16, commit `ceaa2ba`)

Classic is now a shared dark-gray powerline ribbon (#444444) with colored text, U+E0B1 subseparators and one closing arrow; Rainbow is a blue dir block + ONE semantic VCS block (green clean/untracked-only, yellow modified/conflicted) + yellow duration block, with seamless arrows on the next block background; right-prompt duration is a left-capped block in both presets. Palette matches p10k xterm colors for Classic and the active Windows Terminal Ayu Gold scheme for Rainbow. 63/63 tests. See `odd/tasks/w10k.md` T22/L28. Honest gap: duration text remains `(Nms)` per S7, not p10k's seconds format. Installed module needs `scripts/install.ps1 -Force -NoProfileImport` after closing shells if you want the DLL refreshed.

## 0.3.1 install note (2026-12-16)

The old 0.3.0 DLL was locked by the Herdr shell and the Windows Terminal shell, both with W10k imported, so `install.ps1 -Force` could not overwrite it. Bumped the manifest to 0.3.1 and installed side-by-side into `W10k\0.3.1`; no shell was closed. New shells load 0.3.1 automatically (highest version); current shells stay on 0.3.0 until restarted. OneDrive is not the cause: module files are local `Archive`, and import timings were ~916 ms OneDrive vs ~980 ms local in 5 noisy fresh processes; rendering is in-memory. See `odd/tasks/w10k.md` L29.

## Installer lock handling (done 2026-12-16, commit `c50e046`)

`install.ps1` no longer fails with `could not replace W10k.Core.dll (... being used by another process)` when a shell holds the installed module. It probes `W10k.Core.dll` and `gitstatusd\usr\bin\gitstatusd.exe` with `FileAccess::Read` + `FileShare::None` before touching anything, reports `already up to date` when the highest installed version already holds this build (tree compared by relative path + SHA256, manifest `ModuleVersion` line ignored), and otherwise copies side by side as the next patch version and rewrites the copied manifest's version. The target is `max(manifest version, highest installed version)` so a newer build can never be shadowed by a higher-numbered older directory (an independent verifier found that bug in the first version). The font check reuses an already-loaded `W10k.SystemInfo.FontCatalog`, so running the installer from a shell that has W10k imported no longer skips the whole font block. Evidence in `odd/tasks/w10k.md` T23/L30; the durable Pester suite is still backlog R3-2.

## Command duration fix (done 2026-12-17)

`sleep 15` never showed a duration because `W10k.psm1`'s `global:prompt` never set `Engine.LastDurationMs`. The prompt now derives the duration from `Get-History -Count 1` (`Duration`) after capturing `$?` first, so the error sign keeps working. Checked by `tests/duration-sim.ps1` (piped ConsoleHost, prints `RESULT: PASS`). Module bumped to 0.3.2. Also fixed the right prompt cursor: the real prompt wraps the right block in DECSC/DECRC (`\x1b7`/`\x1b8`) so PSReadLine keeps the input origin after the left prompt (preview unchanged; 64/64 tests). Empty Enter no longer replays the previous duration: `Engine.SetHistory` ignores a repeated history id (`tests/duration-stale-sim.ps1`, 65/65 tests). Duration text follows p10k/tide (`3s`, `1m 5s`, `1h 16m 7s`). See `odd/tasks/w10k.md` T24-T27/L31-L34.

## 256-color mode (done 2026-12-17)

- `ColorMode` (TrueColor, Ansi256) + `ColorSupport`: TrueColor only when the terminal says so (COLORTERM/TERM truecolor/24bit, `WT_SESSION`, TERM_PROGRAM vscode/wezterm/iterm.app/apple_terminal); otherwise xterm 256. `W10K_COLOR_MODE=truecolor|256` forces it (read at import / config apply).
- `Xterm256` maps any RGB to the nearest cube/gray index in 16-255 (never 0-15: those are the user's theme). `PromptStyle.Fg/Bg`, blocks, RightBlock and JoinTransitions all go through it; segments and Engine use the style's accessors.
- `w10k doctor` prints the resolved mode and its source.
- Evidence: 84/84 C# tests (new `ColorTests.cs`), `tests/colors-sim.ps1` PASS (4 piped-ConsoleHost cases), duration sims still PASS. See `odd/tasks/w10k.md` T29/L36.
- Not done on purpose: the Rainbow preset still carries the Ayu-derived RGB values; theme overrides (Ayu in your dotfiles) and replacing the JSON with env vars are Session 2, as the user asked to do them together.

## Current time (done 2026-12-17)

- Wizard step 6 `Show Current Time?` mirrors p10k's `ask_time`: `(n) No.`, `(1) 12-hour format.`, `(2) 24-hour format.`; Finish moved to step 7. The preview uses p10k's fixed sample clock (`16:23:42` / `04:23:42 PM`).
- `W10kConfig.TimeFormat` (`None` | `Hour12` | `Hour24`, default `None`); `TimeSegment` renders p10k's `%H:%M:%S` / `%I:%M:%S %p`.
- On the right edge the time follows the duration in the same right block (`PromptStyle.RightBlockRuns`: Classic shared ribbon with `U+E0B3`, Rainbow one block per run with seams on the previous background, Lean/Pure plain runs). With `RightPrompt` off or two-line, time renders inline after the duration.
- Preset time colors from p10k: Lean/Classic xterm 66 (#5f8787), Rainbow light block (#dddddd with dark text), Pure grey (#9e9e9e).
- Evidence: 90/90 C# tests (new time cases in Config/Segments/Color tests), `tests/time-sim.ps1` PASS (off/24h/12h piped ConsoleHost), colors/duration sims still PASS. See `odd/tasks/w10k.md` T30/L37.

## Prompt colors wizard step (done 2026-12-18)

- User: p10k's wizard also has the prompt-colors choice; checked the clone: `internal/wizard.zsh` `ask_color_scheme` (lines 960-1004) asks "Prompt Colors" with `(1) 256 colors.` / `(2) 8 colors.` for Lean (Pure gets Original/Snazzy; Classic asks Prompt Color).
- w10k wizard step 3 **Prompt Colors** (right after style, before height): `(1) TrueColor (24-bit).` / `(2) 256 colors.`, each with its live preview. Steps 4-8: height, transient, right prompt, time, finish.
- `W10kConfig.ColorMode` is `ColorPreference`: `Auto` (default), `TrueColor`, `Ansi256`, `Ansi8` (serialized by name). `ColorSupport.Resolve(ColorPreference, forced, ...)` / `Detect(preference)`: `W10K_COLOR_MODE` env force, then non-Auto config, then terminal detection. `w10k doctor` prints source `W10K_COLOR_MODE=...`, `config=<pref>` or `auto`.
- Evidence: 96/96 C# tests (new ColorTests preference theory + ConfigTests round-trip/default/name), `tests/colors-sim.ps1` 6 cases PASS (new: config TrueColor over TERM, config Ansi256 over WT), time/duration sims PASS; ConPTY wizard run shows step 3 previews and saved JSON `"ColorMode": "TrueColor"`. See `odd/tasks/w10k.md` T31/L38.

## Prompt colors: visible 8-color option (done 2026-12-18)

- User screenshots: p10k's Prompt Colors previews differ visibly (256 vs 8 colors), while w10k's TrueColor vs 256 previews looked identical because Lean/Classic/Pure palettes are exact xterm cube values, so 24-bit and 256-color SGR render the same pixels.
- p10k's 8 colors is a different palette: `lean_8colors` maps roles to the theme's ANSI colors (blue dir, green clean, yellow duration, cyan time; frame color 2). w10k now has `ColorMode.Ansi8` (basic SGR `\e[3Xm`/`\e[4Xm`) and `Ansi8.Nearest(Rgb)` maps by hue/lightness to ANSI 0-7 (grey dark→0 else 7; red/yellow/green/cyan/blue/magenta buckets).
- Wizard step 3 **Prompt Colors** now offers `(1) TrueColor (24-bit).` / `(2) 256 colors.` / `(3) 8 colors.`, each with a live preview; 8 colors looks like p10k's 8-color style. `ColorPreference.Ansi8` serialized by name; `W10K_COLOR_MODE=8` (also 8color/ansi8) forces it; precedence unchanged (env > non-Auto config > detection). `JoinTransitions`/`SgrEnd` understand basic SGR so Rainbow arrows stay seamless. `w10k doctor` shows `colors Ansi8 (config=Ansi8)`.
- Evidence: 106/106 C# tests (new Ansi8 mapping, basic SGR style/render across presets, JoinTransitions in 8-color, ColorSupport Ansi8 rows, ConfigTests Ansi8 round-trip + RenderPreview); `tests/colors-sim.ps1` 8 cases PASS (new config Ansi8 over WT, env 8 over config TrueColor); time/duration sims PASS; ConPTY wizard run shows step 3's three previews and saves `"ColorMode": "Ansi8"`; installed 0.3.8 and probed installed module (help step 3, doctor source, prompts in 8/256/truecolor and env 8 override). See `odd/tasks/w10k.md` T32/L39.

## Session 2 — Env-only config and extensibility (done 2026-12-24, 0.4.0)

Implemented as approved in L42: the JSON config (`~/.config/w10k/w10k.json`, `W10K_CONFIG_PATH`, `Load/Save/DefaultPath`) is gone. `W10kConfig` reads `W10K_*` env vars (process env > Windows User-scope env > defaults), records invalid values in `Warnings`, and parses item lists and color overrides. `w10k configure` writes only its seven keys (`W10K_PRESET`, `W10K_SEPARATOR`, `W10K_COLOR_MODE`, `W10K_HEIGHT`, `W10K_TRANSIENT`, `W10K_RIGHT_PROMPT`, `W10K_TIME`) as User-scope env vars, mirrors them into the process and applies; `(p)` prints `$env:W10K_* = '...'` lines. `w10k reload` re-reads env and re-registers item functions.

Extensibility: `W10K_LEFT_ITEMS`/`W10K_RIGHT_ITEMS` (built-ins `dir git duration time status newline`; defaults preserve the old layouts; `newline` owns the line break), `W10K_COLOR_<ROLE>` overrides (`#RRGGBB`, xterm 16-255, `ansi:0-7`/`theme:0-7`, `none`), sync items `function global:w10k_item_<name>` (`$Context`: Cwd/Success/DurationMs/Now/Ascii/Git; returns text or Text/Foreground/Background; >50 ms slow warning; errors omit the item), and async command items `function global:w10k_command_<name>` (pure descriptor evaluated on import/reload; background process, per-cwd cache, `CacheMs`/TTL with one in-flight request, `TimeoutMs` kills the tree and keeps the last good value, failure backoff max(1000, CacheMs), sync item wins on name clash, built-in collisions warned).

Gaps documented in README/SPEC: async values appear on the next prompt (no mid-line repaint on Windows), in-memory per-shell cache, sync items block the prompt, custom/right items beyond duration/time render inline, configure touches only its keys, doctor -Fix never edits env vars, no JSON migration path, Pure stays single-line and duration threshold is shared.

Docs/skill: README/SPEC/odd/HANDOFF updated; `skills/w10k-extend/SKILL.md` added; sims converted to env config and new `tests/extend-sim.ps1`. Evidence in `odd/tasks/w10k.md` T35-T38/L43.

## Session 3 — Release isolation, Pester 5 and CI (done 2026-12-26, commits `a9ffaae..7662d42` + docs)

- Shared startup discovery moved to `src/W10k.Module/StartupDiscovery.ps1` and installer helpers to `scripts/install-helpers.ps1`; `W10k.psm1`, `install.ps1` and `build-module.ps1` updated (`a9ffaae`).
- Pester 5 suites `tests/StartupDiscovery.Tests.ps1` + `tests/Installer.Tests.ps1` (18 tests) and CI workflow `.github/workflows/ci.yml` on `windows-latest` from scratch: C# suite, five `tests/*-sim.ps1`, Pester 5, installer smoke with `-NoProfileImport` (`2c7e0c8`, `81108fd`, `5be638f`).
- Native review `review-517a72f240a39ffc` (base `c8d5d9a`, lenses resilience/readability/reliability) found two CRITICAL regressions; bounded correction `7662d42` restored the installer warning text exactly and hardened the Pester CI gate to check `Result`, `FailedContainersCount` and `FailedBlocksCount`. The targeted validator passed and exact acknowledgement burned authority.
- Evidence: local Pester 5.9.2 18/18; CI run `52008298185` green (C# 127/127, five sims PASS, Pester 18/18, installer `0.3.10`). Earlier run `51739437118` green after fixing extend-sim `%TEMP%` 8.3 path (`5be638f`). Full detail in `odd/tasks/w10k.md` T39-T41/L46-L47.
- Non-blocking review advisories were moved to Backlog (below).

## Release blockers (before 1.0)

User's release list (2026-12-17); the same items are documented in README "Before 1.0":

1. **CI or a disposable Windows environment (DONE 2026-12-26).** Covered by `.github/workflows/ci.yml` on GitHub Actions `windows-latest` from scratch: C# suite, five prompt sims, Pester 5 (startup discovery + installer lock/side-by-side), installer smoke; evidence L46-L47, CI runs 51739437118 and 52008298185. No release blockers remain on this list.

Done: 256-color output mode (0.3.5), current time segment + wizard step (0.3.6), prompt-colors wizard step + ColorMode config (0.3.7), 8-color ANSI option (0.3.8), p10k/tide palette parity (0.3.9), env-only config + extensibility (0.4.0 docs/package; manifest remains 0.3.10), release isolation + Pester 5 + CI (2026-12-26), see above.
## Backlog (native-review follow-ups)

- Staging/rollback for partial install copies (`scripts/install.ps1`, R4-1 deeper half).
- Advisory follow-ups from approved review `review-517a72f240a39ffc` (non-blocking):
  - R4-1/R4-2: fallback or clearer failure when `StartupDiscovery.ps1` or `scripts/install-helpers.ps1` is missing (module import fails after Engine start; standalone `install.ps1` dot-sources missing files).
  - R2-1: single warning mechanism for `Get-W10kStartupFiles` (`[ref] $Warning` vs `Write-Warning`).
  - R2-2: one shared Windows Terminal `settings.json` path constant (startup discovery vs font discovery).
  - R2-3: share one `ModuleVersion` regex between tree hashing and manifest rewrite.
  - R2-4: discover `tests/*-sim.ps1` in CI instead of hardcoded five names.
  - R2-5: one explicit template/argument quoting helper in `tests/Installer.Tests.ps1`.
  - R3-3: doctor Pester test should isolate `$PROFILE`/`$HOME`.
  - R3-4: test the module's missing-`StartupDiscovery.ps1` guard.
- Review lineage `review-a8510ee63a4a66f9` was stuck at `targeted_validation_required` (older; do not re-run). Review lineage `review-517a72f240a39ffc` is now terminal `approved` with authority burned; a second validator attempt was needed after a provider free-limit refusal that reoffered the same slot.
- Latest commits `cba2b43` and `150ee73` were assessed medium/`under_budget` (no native review due).
- Engram mirror of `odd/tasks/w10k.md`: refreshed in Session 3 (observations 1328 + 1330; split at L20, each under 50,000 bytes). The file remains the source of truth; refresh both parts after task-doc changes.
- Commit `c50e046` (installer lock handling): native review was declined for that candidate ("Saltear esta vez"), exit 0, no review record; delivery is unaffected.

## Starter prompts

- Session 1: "Read odd/HANDOFF.md Session 1. Measure and fix pwsh startup for W10k: replace the slow Add-Type DLL loading if safe, verify tests, and report measured before/after. Keep scope to startup performance."
- Session 2a — Engram mirror (DONE 2026-12-24, fresh session): stored as observations 1328 + 1330; see the Engram section below.
- Session 2b — Config redesign (DONE 2026-12-24, 0.4.0): see Session 2 above; evidence in `odd/tasks/w10k.md` T35-T38/L43.
- Session 3 - Release isolation + Pester (DONE 2026-12-26): see Session 3 above; evidence in `odd/tasks/w10k.md` T39-T41/L46-L47.
- Session 4 - Release hardening (next candidate): pick from Backlog (staging/rollback for partial install copies or approved-review advisories); keep `ModuleVersion` consistent before publishing.

## Engram memory persistence (diagnosed 2026-12-19, RESOLVED 2026-12-24)

Symptom: every attributed Engram write (`mem_save`, `mem_save_prompt`, `mem_session_summary`, `mem_capture_passive`) fails with `gentle-engram could not resolve an authoritative OpenCode runtime session for mem_save [foreign-project]`. Read-only diagnostics work (`mem_current_project` resolves `w10k`, `mem_doctor` ok 10/10). Because of this, the Engram mirror of `odd/tasks/w10k.md` under `odd/w10k/tasks` is still pending; the local file is the source of truth.

Diagnosis (2026-12-20): in `~/.config/opencode/plugins/engram.ts`, `sessionOwnershipFailure()` (line ~583 in current main, ~544 in installed 3.7.2) returns `foreign-project` when the session's `projectID` differs from `ctx.location.project.id`; there is no same-worktree/directory fallback. In `opencode.db` (`session_v2`), this root session (`ses_da252145effd8RpQwREkk0hFGX`) has `project_id = 4df16e34153568a76e31a6d7a19f12563d275684` = the repo's **root commit SHA**, which OpenCode uses as project id when the repo has no git remote. After `origin` (`https://github.com/Yisus423/Windows10k.git`) was added, OpenCode computed the current project id as SHA1(`git-remote:github.com/Yisus423/Windows10k`) = `41ddcf648055b7ee1a73a635a476e56e3db3d349`. The `project` table holds three rows for the same worktree: `329336...` (vcs null, Dec 9), `4df16e...` (root commit, Dec 10), `41ddcf...` (git-remote hash, Dec 11, currently active). New sessions/subagents get `41ddcf`; only the long-lived root session kept the old id, so Engram refuses its writes. Verified that Engram issue #1926 (closed) was only the `global` sentinel case; current main still compares raw ids. Filed the stale-id case as https://github.com/Gentleman-Programming/engram/issues/2620 (`type:bug`, `status:needs-review`, 2026-12-20).

Resolution (2026-12-24, fresh session): writes work — no `foreign-project`, `mem_current_project` resolved `w10k` (git_remote), `mem_save` succeeded. `opencode.db` was not touched.

Mirror of `odd/tasks/w10k.md` (project `w10k`, scope project, type architecture):
- Refreshed 2026-12-26: the doc is 97,937 bytes and Engram truncates a single observation past 50,000 bytes, so the mirror is split at L20: topic `odd/w10k/tasks` → observation 1328 (part 1/2: header, Specs, Tasks, Log L1–L19; 49,602-byte content) and topic `odd/w10k/tasks/part2` → observation 1330 (part 2/2: Log L20–L47; 48,517-byte content). Readback confirmed L1–L47 are present across the two; L25 split would make part 1 58,602 bytes.
- Refresh rule: keep the same two topics and a split near L20 (so both parts stay under 50,000 bytes) when re-mirroring; each part must be under 50,000 bytes or it truncates silently.
- Only the long-lived root session kept the stale root-commit project id; a fresh session carries the active `41ddcf64...` id. If a future session ever sees `foreign-project` again, compare `session_v2.project_id` with the active `project.id` and the plugin's `ctx.location.project.id`; do not delete or rewrite `opencode.db` rows without a backup and explicit user authorization.
