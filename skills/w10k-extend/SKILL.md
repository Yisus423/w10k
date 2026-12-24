---
name: w10k-extend
description: "Trigger: extend w10k, custom prompt item, w10k_item, w10k_command, W10K_ env config. Add and debug w10k items and palettes."
license: MIT
metadata:
  author: "jesus"
  version: "1.0"
---

## Activation Contract

Load when the user wants to add, change, or debug a w10k prompt item, item order, or palette, or asks how to extend w10k.

## Hard Rules

- Configure through `W10K_*` environment variables only; there is no config file or JSON.
- Sync item `function global:w10k_item_<name> { param($Context) ... }` stays in-memory; over 50 ms warns.
- Process or slow work uses `function global:w10k_command_<name>` returning a descriptor; never run processes in a sync item.
- Personal colors go in `W10K_COLOR_<ROLE>` env, never repo presets.
- After changing functions or env in a session, run `w10k reload`; verify with `w10k status` and `w10k doctor`.

## Decision Gates

| Need | Use |
| --- | --- |
| Value from memory, git, or context | `w10k_item_<name>` |
| Value from a command (`node --version`, `kubectl`, ...) | `w10k_command_<name>` |
| Reorder or add/remove built-ins | `W10K_LEFT_ITEMS` / `W10K_RIGHT_ITEMS` |
| Change a role color | `W10K_COLOR_<ROLE>` |
| Unknown, slow, or failing item | `w10k status`, `w10k doctor` |

## Execution Steps

1. Run `w10k status` to see items, sources, and warnings.
2. Sync item returns a string or object with `Text` and optional `Foreground`/`Background` (`#RRGGBB`, `16-255`, `ansi:0-7`, `theme:0-7`). `$Context`: `Cwd`, `Success`, `DurationMs`, `Now`, `Ascii`, `Git` (`null` outside a repo; else `Branch`, `Ahead`, `Behind`, `Staged`, `Unstaged`, `Untracked`, `Conflicted`, `RepoState`).
3. Command descriptor fields: `Command`, `Arguments`, optional `Pattern` (named `value` group), `Format` (default `{value}`), `Prefix`, `Suffix`, `CacheMs` (30000), `TimeoutMs` (10000), `Foreground`, `Background`. First render is empty; the next prompt shows the value.
4. Add `<name>` to `W10K_LEFT_ITEMS`/`W10K_RIGHT_ITEMS` (built-ins: `dir git duration time status newline`).
5. Persist in the user's profile or User env if wanted, run `w10k reload`, confirm with `w10k status`.
6. Report limits: next-prompt async updates, per-shell memory cache, sync blocks the prompt, custom right items render inline, sync wins name clashes, built-in collisions warn.

## Output Contract

Return the created or changed function or env assignment, the `w10k reload` call, and the observed `w10k status`/`w10k doctor` result.

## References

- `../../README.md` — Configuration, Custom items, Known limitations and gaps.
- `../../SPEC.md` — section 3 (environment config and extensibility).
- `../../src/W10k.Core/CustomItems.cs` — item result, context and descriptor fields.
