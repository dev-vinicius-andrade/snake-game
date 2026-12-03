# Config engine: every rule tunable from the admin page and the MCP (RFC)

Status: **approved design; phase 2 domain, game-server and manager parts built** (`Domain.Game/Settings`: `[Setting]`, `GameSettings`
schema, read, check and apply by key; `SnakeRulesOptions` and `MassDamageOptions` in `GameplayConfig`, their rules reconfigured live by
`GameplayApplier` through `LiveSettings<T>`; manager: `gameplay_sections` table and migration `GameplaySections`,
`GameSettingsService`, the routes and MCP tools of 3a, see [GAME_SETTINGS.md](../GAME_SETTINGS.md); migration applied 2026-12-03,
live in v1.0.74); **phase 3 built** (domain, manager and the admin page's formula field with calculator and curve); **phase 3 domain part built**
(`Domain.Game/Settings/Formulas`: the expression language, closures compiler and cache, `[Formula]`, the eight formulas of 3b in
`SnakeRulesOptions` and `MassDamageOptions` used by their rules, formulas in `GameSettings` schema, check and apply, and the domain API
`GameSettings.Samples` / `GameSettings.Evaluate` for the check samples and the evaluate route); **phase 3 manager part built** (formulas
in the schema and the values as text, error `position`, check `samples`, `POST /admin/gameplay/settings/evaluate` and the MCP read tool
`evaluate_game_formula`, see [GAME_SETTINGS.md](../GAME_SETTINGS.md)); **generated MCP tools built** (2.5, decision 6: the mechanism
that serves tools made from data next to the attribute tools, `IMcpGeneratedToolSource`, and its first source, the `rules_<category>` /
`change_rules_<category>` pair of every settings category; see [MCP.md](../MCP.md), "Generated tools"; the per-rule pairs of phase 7 are a
later source); **phase 4: food, rooms, spawn, survival built** (groups `food` with the food refill formula, `roomMap`, `spawn` and
`survival` in `GameplayConfig`, their rules reconfigured live, map sizing for new rooms); **phase 4 manager-side groups built** (`progression`, `coins`, `keptLives`, `botCareer` (owner only), `cosmeticDrops` in `GameplayConfig`,
read live by the manager through `AccountSettings`, `keptLives` also by the game servers; the XP per level formula `progression.xpToReachFormula`;
the appsettings sections `BotCareer`, `CosmeticDrops`, `KeptLives` and `LifeKeeping` removed, see [GAME_SETTINGS.md](../GAME_SETTINGS.md));
**phase 5 presets, import/export, change log and revision push built, server
side** (table `gameplay_presets` and migration `GameplayPresets`, not applied; routes of 2.4 and MCP tools `game_presets`, `save_game_preset`,
`apply_game_preset`, `delete_game_preset`, `export_game_settings`, `import_game_settings`, `game_setting_changes`; the revision pushed by a held
`GET /gameplay/revision` the game servers wait on, the 5 s poll kept as fallback, and `GameplayRevisionChanged` on the manager's hub for admin pages; the
Rules tab's UI for them is not built); **phase 5 bots built** (groups `bots` from `BotOptions` and `botBrain` from the constants of the bot brain,
Advanced, both category Bots and owner only as decision 1 says; read live by the game servers through `LiveSettings<T>`, the personality from the next
bot born; `GET /gameplay` keeps them for the game servers and still leaves out `botCareer`; the appsettings section `BotConfiguration` removed; the
bot entries of the magic-number allow-list gone but the algorithm internals; see [BOTS.md](../BOTS.md#settings)); **phase 7 (rule mechanics, 3c) answered by the owner (decisions 6 and 7);
domain and game server built** (model, checks, triggers, effects, runner, coins and XP in the report, see [RULE_MECHANICS.md](../RULE_MECHANICS.md));
manager storage, routes, MCP tools and the payout of coins and XP with the caps per account and UTC day built; admin page not built. Phase 1 of the "unified game
configuration engine" request (2026-12-02); the owner's decisions are in section 4.

Phase 4, built so far: **perk side numbers** (`perkTuning`, category Perks), **fixed parts of events** (`worldEventTuning`, World events,
the preset factors Advanced), **skill tree** (`skillTree`, Progression; one tree for the manager and the game servers, `SkillTree.Of`),
the **dead settings** `FoodConfiguration` and `ServerConfiguration.TickRateTimeSpan` removed, and the **magic-number sweep test** of 2.7
(`MagicNumberSweepTests` with the allow-list `MagicNumbers.allow`, [GAME_SETTINGS.md](../GAME_SETTINGS.md#magic-numbers)).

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

**One tool per rule** (owner, 2026-12-03, decision 6): besides the generic tools, every rule has tools of its own, so an assistant
finds a rule by name and changes it with typed arguments instead of guessing keys.

- **Settings, one pair per category**, generated from the schema at startup: `rules_<category>` (read: values, defaults, ranges, units,
  formulas with their inputs) and `change_rules_<category>` (write, two calls, one optional typed argument per key of the category,
  camel case as the key's property: `change_rules_shots { shotCostMass: 2, shotCostFormula: "..." }`). Category names in snake case
  (`rules_shots`, `rules_damage`, `rules_kept_lives`). A setting added to a record shows up in its category's tools with no tool code.
- **Rule mechanics (phase 7), one pair per rule**, generated from the stored rules: `rule_<id>` (read) and `change_rule_<id>` (write,
  two calls, typed arguments for its condition, chance, pace, status and each effect's amounts); dashes in the id become underscores
  (`change_rule_giant_slayer`). Making or deleting a rule stays with the generic tools; the pair appears or goes away with it.
- Both go through `GameSettingsService` / the rule service, the same validation, change log and confirm token as the generic tools; a
  generated tool is a typed front, never a second path.
- Who sees them: `McpToolGate` as for every tool: read keys see the read tools, write keys the write tools; owner-only categories
  (Bots) and their tools exist only for the owner's write keys, so nothing a read key lists tells they exist.
- Delivery: the generated tools are served by the server's own `tools/list` / `tools/call` handlers next to the attribute tools; when
  the config revision changes (a rule made, renamed or deleted), a client listening with `subscriptions/listen` (MCP 2026-07-28; the server
  stays stateless) gets `notifications/tools/list_changed` when its own list changed, and others list again (built: MCP.md, "The list changes
  with the config"). The owner's write keys are the admin keys the owner made on the admin page (built: MCP.md, "Keys of the owner"). Tool names
  stay inside MCP's 64 characters (rule ids are at most 40).
- Tests: every category and every stored rule has its pair, the arguments match the schema, a change through a generated tool equals the
  same change through the generic one, and a read key never lists an owner-only tool.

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
| 4 | The other groups: food, rooms and map, spawn, perk side numbers, fixed parts of events, survival, skill tree, progression, coins, kept lives, bot careers, cosmetic drops; dead settings removed; the generated per-category MCP tools of 2.5 (`rules_<category>`, `change_rules_<category>`) for every group, those of phases 2 and 3 included | magic-number sweep test passes; every category lists its two tools |
| 5 | Bots (owner only, section 4), presets, import/export, push of revisions | |
| 6 | Review (architecture/parity, security/performance) and end-to-end check: change by MCP, see it on the page, prove it in a game-server test, revert on the page, read the revert by MCP; then deploy | sign-off report |
| 7 | Rule mechanics: new mechanics made by an admin as trigger + condition + effects, no deploy (section 3c), with coins and XP effects and a pair of MCP tools per rule | the example rule of 3c, made by MCP in Trial, proven in a game-server test; bad rules refused; a failing rule ends itself |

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

## 3b. Phase 3 contract

Formulas of the groups already in the engine (`snakeRules`, `massDamage`). XP per level and food refill move to phase 4, with their
groups.

### Expression language (`src/Domain/Domain.Game/Settings/Formulas/`)

- Numbers (`12`, `0.5`, `1e-9`), variables, `+ - * / ^` (right associative, above unary minus: `-2^2` is `-4`), parentheses,
  comparisons `< <= > >= == !=` (1 or 0), functions `min(a, b, ...)`, `max(a, b, ...)`, `clamp(x, lo, hi)`, `floor`, `ceil`,
  `round` (half away from zero), `abs`, `sqrt`, `log` (natural), `exp`, `pow(a, b)`, `if(cond, a, b)` (cond ≠ 0). Names are case
  sensitive. Nothing else: no assignment, no strings, no member access, no `eval`, no reflection.
- `Formula.Parse(text, allowedNames)` gives a tree or errors with a position. Refused: empty, longer than 500 characters, nested deeper
  than 32, unknown name, unknown function or wrong argument count.
- Compiled once per text to a delegate over a fixed slot array; evaluating allocates nothing. A compiled formula is cached by
  (key, text), so options records keep holding plain strings.
- Division by zero, `sqrt` of a negative, `log` of 0 give NaN or infinity; the run-time result is then the formula's fallback (the
  default formula's result for the same inputs), never NaN.

### `[Formula]` attribute

On a `string` property of a settings record: label, `Category`, `Description`, `Min`, `Max` (the output range; the run-time result
is clamped to it), `Integer` (the result is rounded half away from zero after the clamp), `Advanced`, `OwnerOnly`, and
`Inputs` (the run-time variables, each `name`, `label`, `min`, `max`, `example`; one record per formula, declared next to it).
Every number setting of the same group can also be used by name (camel case: `shotCostMass`). The property's default is the default
formula.

Validation (in `GameSettings.Apply`/`Check`, per key error like any setting): parses, only known names, and on a grid of sample inputs
(each input at its min, max, example and points between, at most 2000 evaluations, group settings at the values being saved) every
result is finite and inside `[Min, Max]`.

### The formulas (defaults must give today's numbers exactly; tests compare against the old code over a grid)

| Key | Inputs | Default | Range | Used by |
|---|---|---|---|---|
| `snakeRules.shotCostFormula` | `mass` | `max(shotCostMass, floor(mass * shotCostShare + 1e-9))` | 0..1e6, integer | `ShotCostRules.CostPerShot` |
| `snakeRules.lengthFormula` | `initialLength`, `mass` | `initialLength + floor(mass / massPerSegment)` | 1..1e6, integer | `SnakeSizeRules.Size` |
| `snakeRules.widthFormula` | `mass` | `min(maxWidthScale, 1 + sqrt(mass / widthDoublesAtMass))` | 1..100 | `SnakeSizeRules.WidthScale` |
| `snakeRules.deathPelletsFormula` | `mass` | `min(mass, maxDeathPellets)` | 1..10000, integer | `DeathDropRules.Plan` (count also kept ≤ mass) |
| `snakeRules.boostTicksPerMassFormula` | `mass`, `boostLengthFactor` | `ceil(boostTicksPerMass * max(1, boostLengthFactor))` | 1..10000, integer | `BoostRules.Step` |
| `massDamage.bodyDamageFormula` | `mass`, `shooterSize`, `targetSize` | `max(bodyMinimum, min(bodyMaxShare, bodyShare * (shooterSize / targetSize) ^ sizeRatioExponent) * mass)` | 0..1e9 | `MassDamageRules.MassLost` body, heal |
| `massDamage.headDamageFormula` | same | same with `head*` | 0..1e9 | `MassLost` head, mend |
| `massDamage.healFormula` | `points`, `mass`, `bodyHit` | `min(healMost, round(points / healPointsPerBodyHit * bodyHit))` | 0..1e9, integer | `MassDamageRules.HealMass` |

Rules the code keeps whatever the formula says: inputs are passed already clamped (`mass ≥ 0`), a hit still takes at least 1 while it
takes anything and never more than the mass, the factor (armor) still multiplies the damage, a death drop still adds up to the mass.
`bodyHit` for the heal is the body formula at `shooterSize = targetSize`; a mend is the head formula the same way.

### Schema, HTTP, MCP

- `Setting.type` gains `"formula"`; a formula's `value`/`default` are strings; it also carries `inputs: [{ name, label, min, max,
  example }]`, `names: string[]` (the group settings it may use), `integer`, and `min`/`max` as the output range.
- `POST /admin/gameplay/settings/check`: for every formula change, also `samples: [{ key, points: [{ inputs: { name: value }, output }]
  }]` (a few points, inputs at their examples and ends).
- New `POST /admin/gameplay/settings/evaluate` `{ key, expression?, inputs: { name: value }, sweep?: { input, from, to, points } }`
  (`expression` left out = the saved one; `points` 2..101) gives `{ errors: [{ key, message }], outputs: [{ inputs, output }] }`; the
  admin page's calculator and curve. Changes nothing.
- New MCP read tool `evaluate_game_formula` with the same arguments and answer.

### Admin page

A formula field: monospace text, the names it may use as chips (click inserts), errors from check under it with the position,
a calculator (one number field per input, starting at its example, and the output), and a curve (output against `mass`, or against
`shooterSize` with `targetSize` at its example for the damage formulas; 41 points from the evaluate route; small inline SVG, axis ends
labelled). Reset to default as any setting.

## 3c. Phase 7: rule mechanics (owner's answers in; domain, game server and manager built)

**Status**: domain and game server built ([RULE_MECHANICS.md](../RULE_MECHANICS.md): the JSON shape, where each trigger is hooked, the caps);
the example below passes as a game-server test (`RuleMechanicsTests`). Manager built: storage as a row of `gameplay_sections` (no table, no migration),
`RuleMechanicsAdmin`, the routes (plus `POST .../evaluate` for the calculator), the generic MCP tools and one pair per rule; `version` now counts a rule's
saves, so a stale edit is refused (409). **Payout built**: the manager pays `ruleCoins` / `ruleXp` once per report with the caps per life and per
account and UTC day, kept in new columns of `wallets` and `progress` (migration `RuleRewardsPerDay`), a part `rules` in the answer and on the death
screen, the MCP read tool `rule_rewards`. Not built: the Mechanics tab. Choices made while building: names are optional (the id stands in);
the language has no `and`/`or` (a product of comparisons is "both"); `EnterEvent` counts the circles of custom events and the maze;
`Tick`'s `distanceToEdge` is from the safe zone's rim; `livesKept` is 1 when the snake came back with a kept life; expressions may also read the
number settings of the game by name.

**The need** (owner, 2026-12-03): configurable expressions for other kinds of mechanics, and new mechanics added the same way. Phases
2 to 4 tune rules that exist; this phase lets an admin **add** a mechanic with no deploy ("a kill of a much bigger snake gives 3 s of
speed", "eating while boosting heals a little", "every 30 s alive in the zone's edge costs 2 mass").

A **rule** is: one **trigger** (a game moment the code already has) + one **condition** (an expression of the phase 3 language over
that trigger's inputs) + 1 to 4 **effects** from a fixed catalog, each amount itself an expression. Nothing else: no loops, no state of
its own, no new wire format. It is the custom events' model ([CUSTOM_EVENTS.md](../CUSTOM_EVENTS.md)) applied to moments instead of
schedules, and it reuses their safety pieces.

### A rule

| Part | Fields | Limits |
|---|---|---|
| Id, status | `id`, `status` (`Off`, `Trial`, `Live`), `nameEn`, `namePt`, `description` | id `[a-z0-9-]` 2 to 40, unique; at most 30 rules; names as custom events (40 characters, no markup) |
| Trigger | `trigger`, one of the table below | |
| Condition | `when` (expression, ≠ 0 fires; empty = always) | phase 3 limits; only the trigger's inputs and the group settings |
| Chance and pace | `chance` (0..1), `cooldownSeconds` (per snake, per rule), `mostPerLife` | cooldown 0 to 3600 s; at most 1000 a life |
| Effects | 1 to 4, each `effect`, `target` (`Self`, `Other`: the other snake of the trigger, when it has one), and its fields | below |

### Triggers (each a call the game loop already makes; inputs clamped to their ranges as in 3b)

| Trigger | When | Inputs (besides `mass`, `length`, `aliveSeconds`, `boosting` of the snake) |
|---|---|---|
| `Eat` | the snake eats food | `foodValue` |
| `Hit` | a shot of the snake hits a snake | `head` (1/0), `massTaken`, `otherMass` |
| `Hurt` | the snake is hit (shot, strike, mine, zone) | `head`, `massTaken`, `cause` (0 shot, 1 strike, 2 mine, 3 zone) |
| `Kill` | the snake kills a snake | `otherMass`, `otherLength` |
| `Spawn` | the snake is born | `livesKept` |
| `Tick` | every `everySeconds` (1 to 600) of a living snake | `inZone` (1/0), `distanceToEdge` |
| `Boost` | a boost spends mass | `massSpent` |
| `EnterEvent` | the head enters the area of a running world event or custom event | `strikes` (1/0: the event marks strikes), `secondsLeft` |
| `PickPerk` | the snake takes a perk or a reward | `tier`, `perksHeld` |
| `LevelUp` | the first spawn after a life whose report raised the account's level (the manager's `xp.leveledUp`, kept by the game server per account until then; lost on a restart, and guests never level) | `level` |

Inputs never tell a bot from a person: no `isBot`, no id, no name. A rule acts on bots and people alike, so it never shows which is which.

### Effects (fixed catalog; each through the path the game already has)

| Effect | Fields (amounts are expressions over the same inputs) | Through | Caps |
|---|---|---|---|
| `GiveMass` | `amount` | `EventMassLedger` (mass made from nothing) | at most 200 a firing; the ledger's room caps |
| `TakeMass` | `amount`, `canKill` (off) | the mass damage path; with `canKill` off it stops at the minimum | at most 60% of the mass a firing |
| `PowerUp` | `kind` (`PerkReward.PowerUpKinds`), `seconds`, `amount` | `PowerUpRules` / `RefreshPowerUp` | the rewards' power-up ranges (`PerkReward.PowerUpKinds`, `MaxPowerUpSeconds`) |
| `DropFood` | `count`, `value` | the food field (`RainFood`), around the snake's head | at most 20 a firing; the room's food ceiling (1.5 × normal) |
| `Strike` | `radius`, `warningMilliseconds`, `headsToo` (off) | `StrikeArea`, at the snake's head | the room's cap of 40 marked strikes |

| `GiveCoins` | `amount` | added to the life's report (`ruleCoins`); the manager pays it with the life's other coins (`CoinRules`), a part `rules` in `coins` and on the death screen | at most 50 a firing, 200 a life, 1000 an account a UTC day |
| `GiveXp` | `amount` | the same, `ruleXp`, paid by `XpRules` | at most 100 a firing, 400 a life, 2000 an account a UTC day |

Coins and XP (decision 7): the game server only counts them in the life; the manager pays them when the life is reported, once per report
like the rest, and enforces the caps (per life and per account a day), so a game server cannot be made to mint more. A guest gets
nothing, as for the other coins. A bot's account is paid by exactly the same rule (it passes for a person, [BOTS.md](../BOTS.md)).
Achievements stay out of reach of rules. No effect names a player or shows text: what happens shows through what the client already draws
(mass, power-up, food, strikes) and the death screen's coins and XP.

### Running and safety (the custom events' rules)

- One `RuleRunner` in the room loop: rules indexed by trigger once per config revision, so a moment with no rule costs one array check.
  Conditions and amounts are compiled formulas (3b cache), evaluated without allocating.
- Order: rules of a trigger run in id order; an effect never fires a trigger in the same tick (a `GiveMass` does not fire `Eat`), so no
  chain and no loop.
- **Off** never runs; **Trial** only in rooms switched on (`rule:<id>`); **Live** in every room unless switched off there. **Any admin**
  makes, edits, tries and puts rules Live (decision 7; unlike custom events, where Live is owner only). Every change is in the change log
  with who made it, and the caps above hold whoever wrote the rule.
- **Fails safe**: each firing inside its own `try` and timed; an exception, or all rules of a room above 0.5 ms a tick for 30 ticks,
  ends that rule in the room; three failures in a row switch it off on the server until the revision changes (logged).
- Validation on save (`RuleMechanicRules`): known trigger, inputs and effect kinds; every expression parses and, on the 3b sample grid of
  the trigger's inputs, gives finite values inside the effect's caps; at runtime results are clamped to the caps anyway.

### Storage, HTTP, MCP, admin page

- `GameplayConfig.RuleMechanics` (list), stored as one row of `gameplay_sections` (built so: no table of its own, no migration), delivered with the
  config revision like custom events. A save without the field keeps the stored ones.
- Routes under the admin auth: `GET /admin/rule-mechanics`, `GET /admin/rule-mechanics/options` (triggers, inputs, effects and caps),
  `POST .../check` (errors with position, sample outputs per expression), `PUT .../{id}`, `PUT .../{id}/status`, `DELETE .../{id}`.
- MCP: `rule_mechanics`, `rule_mechanic_options`, `check_rule_mechanic` (read); `save_rule_mechanic`, `set_rule_mechanic_status`,
  `delete_rule_mechanic` (two calls each, for any admin's write key); and for **each stored rule its own pair**,
  `rule_<id>` and `change_rule_<id>` (2.5, decision 6), listed again when a rule is made or deleted.
- Admin page: a **Mechanics** tab: list with status, an editor (trigger select, condition and amount fields reusing `RuleFormulaField`
  with the trigger's inputs as chips and the calculator, effect rows), Trial switch per room from **Configure** as custom events.

### Example (the done-when check)

```json
{ "id": "giant-slayer", "status": "Trial", "trigger": "Kill", "when": "otherMass >= 2 * mass", "cooldownSeconds": 10,
  "effects": [{ "effect": "PowerUp", "target": "Self", "kind": "BoostSpeed", "seconds": "3", "amount": "2" }] }
```

A game-server test kills a snake twice the killer's mass and sees the `BoostSpeed` power-up for 3 s; a kill of a smaller one gives nothing.

### Owner's answers (2026-12-03, decision 7)

1. Live: **any admin**.
2. Coins and XP: **yes**, as `GiveCoins` and `GiveXp`, paid by the manager with caps.
3. More triggers: **yes**, `EnterEvent`, `PickPerk` and `LevelUp`.

## 4. Decisions (owner, 2026-12-02)

1. **Bots: owner only.** The Bots and bot-brain groups are shown and changed only by the owner on the admin page, and through MCP keys
   with write rights that the owner made; never to read keys or to plain admins. They never name a bot or a player. The schema and
   settings endpoints leave these groups out for anyone else, so nothing a non-owner reads tells that they exist.
2. **Formulas: expressions** (2.3 B).
3. **Who changes rules: any admin**, as gameplay today (bots excepted, see 1).
4. **Per-room overrides of any key: later.** The existing per-room overrides stay as they are.
5. **Live games: next tick.** Settings marked `NewRooms` or `Restart` still wait for that.
6. **Every rule has its own MCP tools** (2026-12-03): a read and a write tool per settings category and per rule mechanic, generated
   from the schema and the stored rules (2.5), on top of the generic tools. A rule without its tools is not done.
7. **Rule mechanics (3c)** (2026-12-03): any admin puts a rule Live; rules may give coins and XP, paid by the manager with caps;
   the triggers include `EnterEvent`, `PickPerk` and `LevelUp`.
