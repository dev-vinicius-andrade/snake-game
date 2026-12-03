# Config engine: phase 6 sign-off (2026-12-03)

Phase 6 of [CONFIG_ENGINE.md](CONFIG_ENGINE.md): review (architecture/parity, security/performance), end-to-end check, fixes.

## End-to-end check

Automated, in CI, no external services (`ConfigEngineEndToEndTests` in the manager and game server test projects, cut at `GET /gameplay`,
shared fixtures in `src/Tests/Shared/ConfigEngine/`):

- Shot cost changed by MCP (`change_rules_shots`, two calls), seen through the Rules tab's route, served to game servers, a shot costs the new mass in the
  game server, reset through the Rules tab's route, the reset read back by MCP.
- The example rule of 3c made by MCP in Trial, fired by the game server's runner in a room switched on for it, not elsewhere; four bad rules refused by name.

## Parity

No default differs from the code it replaced (every group, 132 bot values compared with the git history; degree conversions bit-identical). No rule reads a
constant or a startup copy; every group the game servers use is reconfigured live.

## Fixed in this phase

- A Gameplay tab save reverted settings changed on the Rules tab (whole-config PUT now never changes settings groups or rule mechanics; the page strips them).
- Whole-config PUT, MCP gameplay writes and custom event saves race-free (`UpdateIf` on the expected revision; PUT takes `expectedRevision`, 409 when stale).
- Every group enforces its `[Setting]` ranges and formula grids (`SettingRanges.EnsureHolds`); check/preview/plan refuse a settings change that breaks a stored rule.
- Rule expressions read settings by full key too; shared short names pinned by a test.
- Private-room hosts can no longer switch on Trial events or any rule mechanic.
- Oversize rules, effects and evaluate inputs refused before any expression is checked; reserved rule ids; tool pairs served whole or not at all.
- Non-owners: change-log reasons filtered; owner presets with owner-only values deleted or replaced by the owner only.
- Manager config store reads without a lock, backs off a failing database, checks a change before locking; game servers validate a revision once and
  do not re-check a refused one; the rule runner's budget counts work, not time; a failure outside a firing ends the rules, not the room's frame.
- MCP writes `switch_prizes` and `change_private_rooms`; dead allow-list entries fail the sweep; docs current.

## Open (not blocking)

- Migration `RuleRewardsDayIndex` (indexes only) not applied.
- Before deploying: a stored config with a value outside a range that was not enforced before would be refused by the game servers (they keep the config
  they have) and block saves until fixed. Check the live config against `GameplayConfig.EnsureValid` first.
- The Gameplay tab does not send `expectedRevision` yet; a 403 `ownerOnly` on presets shows as an invalid key on the admin page.
- Rule-looking numbers outside the sweep (`Domain.Game/Services`, game server `Workers`): wall hit cooldown 500 ms, survival max players 4, maze margins,
  swarm step, scripted effects lifetime, bot ability memory, tick rate 60, snapshot every 2 ticks, food pass 1 s. Candidates for a later settings group.
- About 250 settings have English labels only in Portuguese; MCP tab catalog hides owner-only tools from the owner.
- No rate limit on check/evaluate (the project has no rate limiter).
- Rule work budget (`RuleMechanicLimits.WorkBudget` 20 000, effect 10) estimated on a fake world; watch it live.
