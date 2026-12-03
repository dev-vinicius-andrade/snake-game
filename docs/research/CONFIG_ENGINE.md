# Config engine: every rule tunable from the admin page and the MCP (RFC)

Status: **approved design; phase 2 domain, game-server and manager parts built** (`Domain.Game/Settings`: `[Setting]`, `GameSettings`
schema, read, check and apply by key; `SnakeRulesOptions` and `MassDamageOptions` in `GameplayConfig`, their rules reconfigured live by
`GameplayApplier` through `LiveSettings<T>`; manager: `gameplay_sections` table and migration `GameplaySections` (not applied),
`GameSettingsService`, the routes and MCP tools of 3a, see [GAME_SETTINGS.md](../GAME_SETTINGS.md)). Phase 1 of the "unified game
configuration engine" request (2026-12-02); the owner's decisions are in section 4.

Goal: every number and formula that decides how the game plays (movement, size, boost, shots, damage, healing, food, rooms and map,
spawn, world events, perks, bots, survival, experience, coins, kept lives) lives in one place, has a schema, changes while the game
runs, and can be read and changed the same way from the admin page, the HTTP API and the MCP server.

## 1. Where it stands today

Only one pipeline changes rules live: **`GameplayConfig`** (perks, prizes, rewards, world events, custom events, private-room lifetimes).

```
admin page (GameplayEditor) ─PUT /admin/gameplay─┐
MCP write tools (plan + confirm token) ──────────┼─> IGameplayConfigStore (Postgres, one table per group) ──revision──┐
                                                 │                                                                   │
game server: GameplaySyncWorkerService polls GET /gameplay every 5 s ─> GameplayApplier ─> Reconfigure() on PerkRules,
PrizeRules, RoomLifetimeSettings, WorldEventRules, CustomEventCatalog (each swaps a volatile settings record)
```

Everything else is fixed:

| Group | Today | Examples |
|---|---|---|
| `SnakeRulesOptions` | in code (`new()`, never bound) | boost ×1.8, 30 ticks per mass, trail share 0.5, shot cost 1 / 0.5%, cooldown 250 ms, range 900, turn 360°/s, max length 192, width doubles at 100 mass, spawn protection 3 s |
| `MassDamageOptions` | in code | body 8% / 3 / 20%, head 25% / 10 / 60%, exponent 0.5, regeneration, heal |
| `SurvivalOptions` | in code | cap 300, mites, start mass 60 |
| Skill tree | in code | 9 skills, caps |
| Progression and coins (manager) | in code | XP 400 per life, level 30, coins 60 per life, offers 30% |
| Food | in code | value 1, one pass a second, max/50 per pass |
| Room and map sizing, spawn clearance, views | in code | min share 0.4, unit 120, clearance 20/4/24 heads |
| Fixed parts of events | in code | 40 strikes, 40 mines, turret warm-up 3 s, preset multipliers |
| Perk side numbers | in code | magnet pull 6, vacuum 3 foods, shield burst 120, stacking floors |
| Bots | appsettings + ~65 constants in `BotBrain`/`BotGoals` | sight 460, skill mapping, difficulty bands |
| `SnakeConfiguration`, `RoomsConfiguration` | appsettings (restart) | speed 15, head 15, 30 players, 450 foods, map 5760×3240 |
| `LifeKeeping`, `KeptLives`, `BotCareer`, `CosmeticDrops` | appsettings (restart) | grace 10 s, kept 10 min, paused 24 h |
| Dead settings | read by nothing | `FoodConfiguration`, `ServerConfiguration.TickRateTimeSpan` (tick is fixed at 60 Hz) |

Blocker for live changes: `BoostRules`, `HeadingRules`, `ShotCostRules`, `ShotCooldownRules`, `SnakeSizeRules`, `DeathDropRules`,
`MassDamageRules`, `GameStateService` and `BotRunner` copy their options into `readonly` fields when built.

Formulas are fixed shapes with tunable numbers at best:

| Formula | Today |
|---|---|
| Shot cost | `max(flat, share × mass)` |
| Damage | `mass × min(maxShare, share × (shooter/target)^exp)`, at least a minimum |
| Width | `1 + √(mass / k)`, capped |
| Length | `initial + mass / massPerSegment`, capped |
| Death drop | all mass, spread over at most N pellets |
| Heal | `points / pointsPerBodyHit × body hit`, capped |
| XP per level | `step × L(L−1)/2` |
| Food refill | `ceil(max / 50)` a second |

## 2. Design

### 2.1 One settings model, described by itself

Every group becomes an options record in `Domain.Game` whose properties carry their own description:

```csharp
public sealed record ShotSettings
{
    [Setting("Mass a shot costs at least", Min = 0, Max = 1000, Step = 0.5, Unit = "mass")]
    public double CostMass { get; init; } = 1;

    [Setting("Share of the shooter's mass a shot costs, if more", Min = 0, Max = 0.1, Step = 0.001, Unit = "share")]
    public double CostShare { get; init; } = 0.005;

    [Setting("Time between two volleys", Min = 50, Max = 5000, Unit = "ms")]
    public int CooldownMilliseconds { get; init; } = 250;

    [Formula("Mass one shot costs", Variables = ["mass", "costMass", "costShare"], Default = "max(costMass, floor(mass * costShare))",
             Min = 0, Max = 100000)]
    public string Cost { get; init; } = "max(costMass, floor(mass * costShare))";
}
```

- `[Setting]`: label, min, max, step, unit, and **when it applies**: `Live` (next tick), `NextLife`, `NewRooms` or `Restart` (tick rate,
  room count). Default `Live`.
- Groups are grouped by **category** (Movement, Size, Boost, Shots, Damage, Healing, Food, Rooms and map, Spawn, World events, Perks,
  Bots, Survival, Progression, Coins, Kept lives).
- The **schema** is built once by reflection from these records and served as JSON (`key`, `category`, `type`, `min`, `max`, `step`,
  `unit`, `label`, `applies`, `default`, and for formulas the variables and an example input). The admin page and the MCP read it, so a
  new setting needs no UI or MCP code.
- Validation lives in one place (`SettingsValidator`): range from the attributes, cross-field rules (`BodyMinimum ≤ HeadMinimum`, a
  maximum ≥ its minimum) as small rule classes per group, formulas checked as in 2.3.

Existing groups (perks, prizes, world events, rewards, custom events) keep their editors and tools; their plain numbers get the same
attributes so they appear in the schema too. Lists (perk catalog, rewards, custom events) stay with their own editors.

### 2.2 Storage, revision, delivery

- `GameplayConfig` gains the new groups. Storage: **one new table `gameplay_sections` (name, json, updated_at)**, one row per new group,
  instead of a column per field. One migration, once; a new setting later needs no migration. (The old groups stay in their tables.)
- Every change goes through one service, `GameSettingsService.Change(changes, expectedRevision, who)`: validate, apply, bump revision,
  write the change log (who, when, old and new value; the MCP change log becomes the change log of all channels).
  `expectedRevision` stops two admins overwriting each other.
- Game servers keep polling `GET /gameplay` (5 s). **New**: the manager also pushes "revision N" over the game servers' existing
  connection so a change lands in well under a second; the poll stays as the fallback.
- The rule classes above get the `Reconfigure` / volatile record pattern the perk rules already use, read once per tick: no per-tick
  lookup cost, no allocation.
- **Per-room**: the existing per-room overrides (intensity, bots, skills, perks off) stay. A general "this room overrides key X" is
  possible later on the same model; not in the first pass (question 4).
- Manager-side groups (progression, coins, kept lives, bot careers, cosmetic drops) are read by the manager from the same store.

### 2.3 Formulas

Two ways; this RFC recommends **B**, built so that A is what most people use.

- **A. Shapes with coefficients**: each formula picks from a fixed list (`flat`, `linear`, `power`, `log`, `share with floor and cap`)
  and sets numbers. Safe and simple, but only the shapes someone wrote.
- **B. Expressions**: a small expression language of our own (numbers, `+ - * / ^`, comparisons, `min max clamp floor ceil round abs
  sqrt log exp pow`, `if(cond, a, b)`), only the variables the formula declares. Parsed once into a tree and compiled to a delegate when
  the setting changes; no `eval`, no reflection, no access to anything but the declared numbers. Rejected when: it does not parse, uses
  an unknown name, nests deeper than 32 or is longer than 500 characters, or gives a value that is not finite or is out of the formula's
  range anywhere on a grid of sample inputs. At run time the result is also clamped to that range, so a bad formula cannot kill everyone
  or give infinite mass. Each default formula is exactly today's rule, with tests proving the same numbers.

Formulas in the first pass: shot cost, body damage, head damage, width, length, death drop count, heal, boost cost, XP per level, food
refill. The admin page shows a **test calculator** and a small curve (output against mass, or against the size ratio for damage).

### 2.4 API

Under the existing admin routes and auth (admin role, owner, site admin key):

| Route | What |
|---|---|
| `GET /admin/gameplay/schema` | the schema of every setting and formula |
| `GET /admin/gameplay/settings` | current values, defaults, revision, which differ from default |
| `PATCH /admin/gameplay/settings` | `{ expectedRevision, changes: [{ key, value }] }`, all or nothing |
| `POST /admin/gameplay/settings/check` | validate changes or a formula without saving; for a formula, sample outputs |
| `POST /admin/gameplay/settings/reset` | reset keys, a group, or everything, to defaults |
| `GET/POST/DELETE /admin/gameplay/presets` | named snapshots; `POST .../presets/{name}/apply` |
| `GET /admin/gameplay/export`, `POST .../import` | the whole settings as JSON (import = one change, validated) |
| `GET /admin/gameplay/changes` | the change log |

The admin page is told about changes made elsewhere (MCP, another admin) over the manager's SignalR hub, so an open page updates and
marks the fields that changed under it.

### 2.5 MCP

Same service, same validation, the existing two-call pattern (plan, then confirm token):

| Tool | Kind |
|---|---|
| `game_settings_schema` | read: categories, keys, ranges, formulas and their variables |
| `game_settings` | read: current values (one category, one key, or only what differs from default) |
| `check_game_settings` | read: validate changes or a formula, sample outputs, change nothing |
| `change_game_settings` | write: list of `{ key, value }`, plan then confirm |
| `reset_game_settings` | write: keys, a group or everything |
| `game_presets`, `save_game_preset`, `apply_game_preset`, `delete_game_preset` | read / write |

The specific tools that exist (`change_turret`, `change_perk`, ...) stay and become thin wrappers over the same service. Missing writes
found by the audit get covered by the generic tool: rooms lifetimes, global `Prize.Enabled`.

### 2.6 Admin page

New tab **Rules**, drawn from the schema: categories on the left, search, each setting with its control (slider + number for ranges,
switch, select, formula editor with calculator), a dot on settings that differ from default, reset per setting and per group, a pending
changes bar ("4 changes, Save / Discard"), import, export, presets. Errors from the check endpoint shown on the field. When the revision
changes under an open page: fields not being edited update; fields being edited show "changed by someone else".

### 2.7 What stays fixed, on purpose

- Rendering and look-only numbers on the site.
- Protocol and safety limits (message sizes, rate limits, auth).
- Algorithm internals that are not a rule (spatial grid cell sizes, pathfinding steps). Where a constant is really a rule (bot sight,
  shot speed ×2, magnet pull), it moves into settings.
- Constant tables inside the bot brain: exposed as an **Advanced** group, collapsed by default.

A test sweeps `Domain.Game/Rules` and the game services for numeric literals outside settings records and an allow-list, so new magic
numbers fail the build.

## 3. Phases

| Phase | What | Done when |
|---|---|---|
| 1 | This RFC, approved | owner says go, questions answered |
| 2 | Foundation: attributes, schema builder, validator, `gameplay_sections` table + migration, `GameSettingsService`, HTTP routes, MCP tools, Rules tab. First groups: **Shots, Boost, Movement, Size, Damage, Healing** (so `SnakeRulesOptions` and `MassDamageOptions`), with the rule classes made reconfigurable | shot cost changed by MCP shows on the admin page and a game-server test fires a shot at the new cost |
| 3 | Formula engine and the ten formulas, calculator in the UI | defaults give today's numbers exactly; bad formulas refused |
| 4 | The other groups: food, rooms and map, spawn, perk side numbers, fixed parts of events, survival, skill tree, progression, coins, kept lives, bot careers, cosmetic drops; dead settings removed | magic-number sweep test passes |
| 5 | Bots (owner only, section 4), presets, import/export, push of revisions | |
| 6 | Review (architecture/parity, security/performance) and end-to-end check: change by MCP, see it on the page, prove it in a game-server test, revert on the page, read the revert by MCP; then deploy | sign-off report |

Each phase is its own commits, tested, deployed after the owner says so. Migrations applied only when the owner says so.

## 3a. Phase 2 contract

What the three pieces of phase 2 (domain and game server, manager, admin page) agree on. Formulas (`[Formula]`) are phase 3 and not
here.

### Domain (`src/Domain/Domain.Game/Settings/`)

- `SettingAttribute(string label)` on a property of a settings record: `Category` (string, required, one of the categories of 2.1),
  `Description`, `Min`, `Max`, `Step` (double, NaN when not set), `Unit` (string: `mass`, `share`, `ms`, `s`, `deg/s`, `units`,
  `x`, `count`, or empty), `Applies` (`SettingApplies.Live` by default, `NextLife`, `NewRooms`, `Restart`), `Advanced` (bool),
  `OwnerOnly` (bool).
- `GameplayConfig` gains `SnakeRules` (`SnakeRulesOptions`) and `MassDamage` (`MassDamageOptions`), defaults `new()`. A config written
  before them reads with the defaults. `EnsureValid` checks both.
- `GameSettings` (static): `Schema` (every `[Setting]` of every group, in declaration order), `Read(config)` (key to value),
  `Defaults` (key to value), `Apply(config, changes)` (new config, all or nothing; throws `GameSettingsException` carrying a list of
  `(key, message)`), `Check(config, changes)` (the same errors, no throw). Unknown key, wrong type, out of range and the group's own
  `EnsureValid` all become per-key errors.
- Key = group name + `.` + property, camel case: `snakeRules.shotCostMass`, `massDamage.bodyShare`. Values are JSON numbers or
  booleans; an integer setting refuses a fraction.

### HTTP (manager, same auth as `/admin/gameplay`)

| Route | Body | Answer |
|---|---|---|
| `GET /admin/gameplay/schema` | | `{ categories: string[], settings: Setting[] }` |
| `GET /admin/gameplay/settings` | | `{ revision, values: { key: value }, defaults: { key: value } }` |
| `PATCH /admin/gameplay/settings` | `{ expectedRevision, changes: [{ key, value }] }` | 200 as GET; 400 `{ errors: [{ key, message }] }`; 409 `{ error: "revisionChanged", revision }` |
| `POST /admin/gameplay/settings/check` | `{ changes: [{ key, value }] }` | 200 `{ errors: [{ key, message }] }` (empty when fine) |
| `POST /admin/gameplay/settings/reset` | `{ expectedRevision, keys?: string[], category?: string, all?: bool }` | as PATCH |

`Setting` = `{ key, category, label, description, type: "number" | "integer" | "boolean", min, max, step, unit, applies: "live" |
"nextLife" | "newRooms" | "restart", default, advanced }` (camel case, `min`/`max`/`step` left out when not set). `ownerOnly`
settings are left out of the schema and of `values`/`defaults` for anyone who is not the owner, and refused on write as an unknown key.

A `PUT /admin/gameplay` (the old whole-config save) that does not carry `snakeRules` or `massDamage` keeps the stored ones.

### MCP (same service, two-call writes as the other write tools)

`game_settings_schema` (read, optional `category`), `game_settings` (read, optional `category`, `key`, `changedOnly`),
`check_game_settings` (read, `changes`), `change_game_settings` (write, `changes`), `reset_game_settings` (write, `keys` / `category` /
`all`). Every change, from any channel, is written to the change log `mcp_changes` reads.

## 4. Decisions (owner, 2026-12-02)

1. **Bots: owner only.** The Bots and bot-brain groups are shown and changed only by the owner on the admin page, and through MCP keys
   with write rights that the owner made; never to read keys or to plain admins. They never name a bot or a player. The schema and
   settings endpoints leave these groups out for anyone else, so nothing a non-owner reads tells that they exist.
2. **Formulas: expressions** (2.3 B).
3. **Who changes rules: any admin**, as gameplay today (bots excepted, see 1).
4. **Per-room overrides of any key: later.** The existing per-room overrides stay as they are.
5. **Live games: next tick.** Settings marked `NewRooms` or `Restart` still wait for that.
