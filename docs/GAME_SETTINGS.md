# Game settings (the numbers of the rules, tunable live)

The numbers that decide how the game plays are **game settings**: described by themselves, stored with the gameplay config, read and
changed by key from the admin page (the Rules tab), the HTTP API and the MCP server, through one service. Design and later phases:
[research/CONFIG_ENGINE.md](research/CONFIG_ENGINE.md).

## What is tunable

Groups of `GameplayConfig`, each a record in `Domain.Game` whose properties carry `[Setting]`:

| Group (key prefix) | Record | Categories | Read by | Examples |
|---|---|---|---|---|
| `snakeRules` | `SnakeRulesOptions` | Movement, Size, Boost, Shots, Food, Spawn | game servers | `snakeRules.shotCostMass`, `snakeRules.shotCooldownMilliseconds`, `snakeRules.boostSpeedMultiplier`, `snakeRules.turnRateDegreesPerSecond`, `snakeRules.maxLength`, `snakeRules.spawnProtectionSeconds`, `snakeRules.wholeSnakeLeastPellets` (3: the least pellets of a death drop that, all eaten by one snake, count as a snake eaten whole) |
| `massDamage` | `MassDamageOptions` | Damage, Healing | game servers | `massDamage.bodyShare`, `massDamage.headMinimum`, `massDamage.sizeRatioExponent`, `massDamage.healMost` |
| `food` | `FoodOptions` | Food | game servers | `food.foodValue` (1), `food.refillIntervalMilliseconds` (1000), `food.foodsHeldPerFoodAPass` (50), `food.refillFormula` |
| `roomMap` | `RoomMapOptions` | Rooms and map | game servers | `roomMap.minShare` (0.4, new rooms), `roomMap.unit` (120, new rooms, advanced), `roomMap.shotRangeShare` (0.4), `roomMap.snakeLengthShare` (0.5) |
| `spawn` | `SpawnOptions` | Spawn | game servers | `spawn.idealSnakeClearanceHeads` (20), `spawn.leastSnakeClearanceHeads` (4), `spawn.zoneMarginHeads` (10), `spawn.hazardMarginExtraHeads` (2), `spawn.lookAheadHeads` (24), `spawn.candidateCount` (32), `spawn.zoneCandidateCount` (8) |
| `survival` | `SurvivalOptions` | Survival | game servers | `survival.maxPlayers` (4, new rooms: the most people of a run, and how many a room made without a number takes), `survival.cap` (300, new rooms), `survival.startMass` (60, next life), `survival.miteSpeed` (180), `survival.miteBiteBody` / `miteBiteHead` (2 / 4), `survival.targetStart` (12), every number of the swarm |
| `progression` | `ProgressionOptions` (`Domain.Game/Accounts`) | Progression | manager | `progression.maxPerLife`, `progression.daily`, `progression.maxLevel`, the formula `progression.xpToReachFormula` ([PROGRESSION.md](PROGRESSION.md)) |
| `coins` | `CoinOptions` | Coins | manager | `coins.maxPerLife`, `coins.perKill`, `coins.daily`, `coins.offerPercent` ([COSMETICS.md](COSMETICS.md)) |
| `keptLives` | `LifeKeepingOptions` (`Domain.Game/Keeping`) | Kept lives | game servers (grace, time between steps away) and manager (how long a life is kept) | `keptLives.graceSeconds`, `keptLives.pauseCooldownMinutes`, `keptLives.keepMinutes`, `keptLives.pausedHours` |
| `botCareer` | `BotCareerOptions` | Bots, **owner only** | manager | `botCareer.enabled`, `botCareer.maxGames`, `botCareer.spread` ([BOTS.md](BOTS.md)) |
| `cosmeticDrops` | `CosmeticDropOptions` | Coins | manager | `cosmeticDrops.enabled`, `cosmeticDrops.perDay`, `cosmeticDrops.hours`, `cosmeticDrops.unique` ([COSMETICS.md](COSMETICS.md)) |
| `perkTuning` | `PerkTuningOptions` | Perks | game servers | `perkTuning.magnetPullPerTick` (6), `perkTuning.shieldTriggerDistance` (120), `perkTuning.vacuumTriggerFoods` (3), the stacking floors `minReloadFactor` / `minDamageFactor` (0.2), `minSpreadFactor` (0.1), `maxScaledRatio` (0.95), `maxExtraLives` (5) |
| `worldEventTuning` | `WorldEventTuningOptions` | World events | game servers | `worldEventTuning.maxStrikesPerStorm`, `maxActiveStrikes`, `maxActiveMines` (40 each), `turretWarmUpSeconds` (3), `strikeAimSpread` (0.6), the maze's `mazeWallHitCooldownMilliseconds` (500), `mazeEdgeMarginHeads` (4) and `mazeHeadClearanceHeads` (2), and the calm and wild preset factors (`calmWait` 2, `wildStrikes` 1.6, ...; Advanced) |
| `skillTree` | `SkillTreeSettings` | Progression | game servers and manager | `skillTree.pointsPerLevel` (1), `ranksNeeded` (2), per skill `aimPerRank` (0.04) and `aimRanks` (5), ..., `mostEventResistance` (0.95) |
| `bots` | `BotOptions` | Bots, **owner only** | game servers | `bots.enabled`, `bots.targetSnakes` (8), `bots.maxBotsPerRoom` (8), `bots.shotChance` (0.1), `bots.goalSeconds` (6), ... ([BOTS.md](BOTS.md#settings)) |
| `botBrain` | `BotBrainOptions` | Bots, **owner only**, Advanced | game servers (and the manager for `likedBranchWeight`) | `botBrain.sightRadius` (460), `dangerWeight` (4), `shotDistance` (420), the personality ranges and difficulty bands (`nextLife`), ... 113 constants of the brain ([BOTS.md](BOTS.md#settings)) |

The manager-side groups live in `Domain.Game` with the others so the schema stays one (`GameSettings.Schema`) and they are stored, checked,
logged and served like any group. The manager reads them through `AccountSettings`, which looks at the config in force at each request (the store
keeps it in memory and looks for a newer revision every few seconds), so a change counts from the next report, look at the shop or kept life;
nothing is copied at startup. They replace the appsettings sections `BotCareer`, `CosmeticDrops` and `KeptLives` of the manager and `LifeKeeping`
of the game server, which are gone; each default is the value those sections had (tests compare them), and a variable that still sets one is
ignored. A game server takes `keptLives` from the config it fetches like the rules; it never needs the others.

The bot groups `bots` and `botBrain` (phase 5) replace the game server's appsettings section `BotConfiguration` and the constants of the bot brain
in the same way (defaults the old values, a variable that still sets the section ignored). They are owner only and read by the game servers through
`LiveSettings<T>`, reconfigured by `GameplayApplier`: a change counts from the next tick, the personality of a bot (`botBrain.lookahead*`, `sense*`,
`reaction*`, the difficulty bands) from the next bot born.

What each of the four later groups reaches:

- **Food** (`FoodSupplyRules`, `FoodGeneratorWorkerService`): `foodValue` is the mass of the food a room grows by itself (and of a fruit
  shower's fruits); a death, a boost trail or an event keeps its own value. The worker makes a food pass every `refillIntervalMilliseconds`,
  read at each wait so a change counts from the last pass; prizes and room scripts keep their own pass once a second, so at the default
  both come together as before. A pass gives `refillFormula` foods (by default one for every `foodsHeldPerFoodAPass` the room can hold, at
  least one), never more than the room is missing.
- **Rooms and map** (`RoomSizeRules`): `minShare` and `unit` size the map when a room is made (`newRooms`: a room open keeps its map);
  `shotRangeShare` (the farthest a shot flies, as a share of the smaller side) and `snakeLengthShare` (the longest snake, as a share of
  the width) are read on every call. The full map and the number of people of a room stay in the game servers' appsettings.
- **Spawn** (`SpawnRules`): read each time a snake is born. The protection a new snake has stays `snakeRules.spawnProtectionSeconds`.
- **Survival** (`SwarmRules`): read every tick of a survival room, but `cap` and `gridCell` are fixed for a room when its swarm is made
  (`newRooms`) and `startMass` counts from the next life. `maxPlayers` is read by `RoomsService` when a survival room is made (`newRooms`): a
  room keeps the number it was made with, never more than a room of the server holds. `dropColor` is a look, not a setting.
- **The maze** (`worldEventTuning.maze*`): the wall cost cadence is read at every touch of a wall (`GameStateService`), the space from the
  edges and from heads when a maze rises (`MazeRunner`); the maze's own numbers (size, corridors, wall cost, prize) stay in its editor.

The perk list and the events' own numbers keep their editors (Gameplay and Events tabs, `PerkOptions`, `WorldEventOptions`); the groups
above are their fixed side numbers. Two of them bound the rest of the config: lowering `perkTuning.maxExtraLives` under what a perk gives,
or a `worldEventTuning` cap under what a storm or a mine field asks for, is refused on that key. The skill tree's shape (nine skills in three
branches, which needs which) is fixed; its numbers are settings, and the manager (spending points) and the game servers (what skills do)
both build the tree from the config in force (`SkillTree.Of`). A skill still gives at most a quarter of anything (60 units of magnet, 2
points of regeneration) at its cap.

A key is the group name, a dot and the property in camel case. Values are numbers, whole numbers, true/false or formulas (text, see
[Formulas](#formulas)); each has a range, a unit
and when it applies (`live`: next tick of every room; `nextLife`; `newRooms`; `restart`). The full list, with labels and ranges, is the
schema: `GET /admin/gameplay/schema` or the MCP tool `game_settings_schema`. The game servers pick a change up with the config
in well under a second (the revision is pushed, see [Delivery](#delivery)) and reconfigure the rules live.

## Formulas

Some rules are **formulas**: a setting of type `formula` whose value is a short expression, kept as text in its group
(`Domain.Game/Settings/Formulas`, design in [research/CONFIG_ENGINE.md](research/CONFIG_ENGINE.md), 3b). Each default is exactly the rule
the game had, with tests comparing it with the old code over a grid.

### The language

- Numbers (`12`, `0.5`, `1e-9`), names, `+ - * /`, `^` (power: right associative and above unary minus, so `-2^2` is -4 and `2^3^2`
  is 512), parentheses.
- Comparisons `< <= > >= == !=`, giving 1 or 0, below `+ -` (`a + 1 > b` compares the sum).
- Functions: `min(a, b, ...)`, `max(a, b, ...)` (2 or more), `clamp(x, lo, hi)`, `floor`, `ceil`, `round` (half away from zero), `abs`,
  `sqrt`, `log` (natural), `exp`, `pow(a, b)`, `if(cond, a, b)` (`a` when cond is not 0; only the branch taken is worked out).
- Names are case sensitive: the formula's inputs and every number setting of its group in camel case (`shotCostMass`, `bodyShare`).
  Nothing else: no assignment, strings, member access or other names. A dotted name (`snakeRules.shotCostMass`) is one name, which only the
  expressions of rule mechanics declare ([RULE_MECHANICS.md](RULE_MECHANICS.md)); in a formula it is an unknown name.
- Refused: empty, longer than 500 characters, parentheses or calls nested deeper than 32, anything outside the grammar, an unknown name or
  function, a wrong number of arguments. The message names the place as `at position N`, N the index of the character counted from 0
  (`Unknown name 'mas' at position 4.`); the error also carries it as `Position`.
- On save (and check), the formula is also worked out on a grid of sample inputs (each input at its least, its largest, its example and
  points between, at most 2000 evaluations) with the group's settings at the values being saved; every result must be a finite number
  inside the formula's range. A change of a number setting checks the formulas of its group again: when it makes a saved formula fail,
  the change is refused on that setting's key ("With this value snakeRules.widthFormula gives ..."); when the formula changes in the same
  save, on the formula's key.

At run time a formula is compiled once per text (cached by formula and text) and evaluating it allocates nothing. Its inputs are kept
inside their ranges first; a result that is not a finite number (division by zero, `sqrt` of a negative, `log` of 0) is replaced by what
the default formula gives for the same inputs; the result is then kept inside the formula's range and, for a whole-number formula,
rounded half away from zero. The rules still keep their own guarantees whatever a formula says: a hit takes at least 1 while it takes
anything and never more than the snake's mass, armor still multiplies it, a death drop always adds up to the mass and never has more
pellets than mass.

### The formulas

| Key | Inputs (range, example) | Default | Range | Used by |
|---|---|---|---|---|
| `snakeRules.shotCostFormula` | `mass` (0..1e6, 100) | `max(shotCostMass, floor(mass * shotCostShare + 1e-9))` | 0..1e6, whole | shot cost per shot (1 up to mass 399, 2 at 400, 10 at 2000) |
| `snakeRules.lengthFormula` | `initialLength` (1..1000, 6), `mass` (0..90000, 100) | `initialLength + floor(mass / massPerSegment)` | 1..1e6, whole | size of a snake in segments |
| `snakeRules.widthFormula` | `mass` (0..1e6, 100) | `min(maxWidthScale, 1 + sqrt(mass / widthDoublesAtMass))` | 1..100 | width against a new snake |
| `snakeRules.deathPelletsFormula` | `mass` (1..1e6, 100) | `min(mass, maxDeathPellets)` | 1..10000, whole | pellets of a death drop (never more than the mass) |
| `snakeRules.boostTicksPerMassFormula` | `mass` (0..1e6, 100), `boostLengthFactor` (0..16, 1) | `ceil(boostTicksPerMass * max(1, boostLengthFactor))` | 1..10000, whole | ticks of boost that cost one mass |
| `massDamage.bodyDamageFormula` | `mass` (0..1e6, 100), `shooterSize`, `targetSize` (1..1e6, 20) | `max(bodyMinimum, min(bodyMaxShare, bodyShare * (shooterSize / targetSize) ^ sizeRatioExponent) * mass)` | 0..1e9 | mass a body hit takes, before armor and rounding |
| `massDamage.headDamageFormula` | same | the same with `head*` | 0..1e9 | mass a head hit takes; a mend is it at even sizes |
| `massDamage.healFormula` | `points` (0..1e6, 40), `mass` (0..1e6, 100), `bodyHit` (0..1e9, 8) | `min(healMost, round(points / healPointsPerBodyHit * bodyHit))` | 0..1e9, whole | mass a heal gives; `bodyHit` is the body formula at even sizes |
| `food.refillFormula` | `maxFoods` (0..1e6, 450), `inRoom` (0..1e6, 400) | `max(1, ceil(maxFoods / foodsHeldPerFoodAPass))` | 1..1e6, whole | foods a room is given in one pass (never more than it is missing) |
| `progression.xpToReachFormula` | `level` (1..100, 10) | `xpPerLevelStep * level * (level - 1) / 2` | 0..1e12, whole | experience an account has when it reaches a level (0, 100, 300, 600...); the first level always takes 0, and a change is refused when a level up to `maxLevel` would not take more than the one before |

The input ranges are wide enough that play never reaches their ends (the length formula's `mass` stops at 90000 so that the default stays
inside 1..1e6 even with `massPerSegment` at its least, 0.1).

### For the manager (domain API)

`GameSettings.Samples(config, changes)` gives, for every formula change that parses, a few points (every input at its example, then each
input at its least and its largest) with the outputs the game would use. `GameSettings.Evaluate(config, request)` works out a formula key,
its saved text or a given `Expression`, at given inputs (others at their examples) or along a sweep of one input (`points` 2..101),
answering `errors` (by key) and `outputs` (`inputs` as used, after keeping them in range, and `output`); a text that parses but fails the
grid gives its error and its outputs. The schema describes a formula with `type: "formula"`, `inputs: [{ name, label, min, max, example }]`,
`names` (the group settings it may read), `integer`, and `min`/`max` as the output range; its value and default are strings.

### Adding a formula

Add a `string` property with `[Formula("Label", Category = ..., Description = ..., Min = ..., Max = ..., Integer = ..., Inputs = typeof(...))]`
to a registered group, the default formula as its initializer, and next to it a `readonly record struct` of its inputs implementing
`IFormulaInputs` (each property a `double` with `[property: FormulaInput("Label", Min = ..., Max = ..., Example = ...)]`, `Write` putting
them in declaration order). The rule runs it through `FormulaDefinitions<TGroup>.Get(nameof(...)).Evaluate(options, new Inputs(...))`.

## Rules of a change

- **All or nothing.** A change of several keys is saved whole or not at all; each refused key gets its own message (unknown key, wrong
  kind, a fraction for a whole number, out of range, or the group's own rule, such as a least above a most).
- **Against the whole config.** A change is also checked with the rest of the config as the save checks it (`GameplayConfig.EnsureValid`): a stored rule
  mechanic that reads a changed setting and would leave its range (a gift of `shotCostMass * 50`, at most 200, with the shot cost raised from 1 to 5), or
  a perk or an event a changed bound no longer holds. The check, the preview and the MCP plan say so before any confirm token, on every key changed,
  naming the rule and its field (`With this change, Rule 'cost-gift', effects[0].amount: Gives 250 ...`).
- **On a revision.** A change says the revision it was made on (`expectedRevision`); when the config moved on meanwhile it is refused
  (`409 revisionChanged`) and nothing is saved. The revision is compared where the save happens, so two admins cannot both win.
- **Logged.** Every saved change, from any channel, is written to the change log the MCP tool `mcp_changes` reads: the channel
  (`admin` for the admin page, `mcp`), who (the MCP key's label, or `owner` / `admin` on the page; never an account), each key with its
  old and new value, and the revisions. A change to the values in force saves nothing and logs nothing.
- **Owner only.** A setting marked `OwnerOnly` is left out of the schema and the values for anyone but the owner (the site admin key, or
  an account with the owner role: [ROLES.md](ROLES.md)) and refused to them as an unknown key. Through MCP only an admin key the owner made
  on the admin page is the owner ([MCP.md](MCP.md#keys-of-the-owner), `McpAccess.IsOwner`); every other MCP key is not, and only an owner key
  lists the generated tools of an owner-only category (`rules_bots`, `change_rules_bots`). Marked: every setting of `botCareer`, `bots` and
  `botBrain` (CONFIG_ENGINE.md, section 4), so the category Bots exists for the owner only.
- **Owner-only groups never leave the manager but to the owner, and to the game servers that play by them.** A group with an owner-only setting is
  also left out, whole, of every whole config the manager hands out to anyone else: `GET /admin/gameplay` for a plain admin (`current` and
  `defaults`) and the answer of its `PUT`. `GET /gameplay` (the game servers' API key, nobody else) keeps the owner-only groups the game servers play
  by (a record marked `IGameServerSettingsGroup`: `bots`, `botBrain`) and leaves out the ones only the manager reads (`GameplaySections.ManagerOnly`:
  `botCareer`). A whole-config `PUT /admin/gameplay` keeps the stored group whatever it carries, as it keeps every group (below).

## HTTP (admin auth, as `/admin/gameplay`)

| Route | Body | Answer |
|---|---|---|
| `GET /admin/gameplay/schema` | | `{ categories, settings: [{ key, category, label, description, type, min?, max?, step?, unit, applies, default, advanced }] }`; a formula also `inputs`, `names`, `integer`; an owner-only setting also `labelPt`, `descriptionPt` |
| `GET /admin/gameplay/settings` | | `{ revision, values: { key: value }, defaults: { key: value } }` (a formula's value and default are its text) |
| `PATCH /admin/gameplay/settings` | `{ expectedRevision, changes: [{ key, value }] }` | 200 as GET; 400 `{ errors: [{ key, message, position? }] }`; 409 `{ error: "revisionChanged", revision }` |
| `POST /admin/gameplay/settings/check` | `{ changes: [{ key, value }] }` | 200 `{ errors: [{ key, message, position? }], samples: [{ key, points: [{ inputs, output }] }] }`; saves nothing |
| `POST /admin/gameplay/settings/evaluate` | `{ key, expression?, inputs: { name: value }, sweep?: { input, from, to, points } }` | 200 `{ errors: [{ key, message, position? }], outputs: [{ inputs, output }] }`; changes nothing |
| `POST /admin/gameplay/settings/reset` | `{ expectedRevision, keys? \| category? \| all? }` (exactly one) | as PATCH |

- **Kinds.** A formula takes a string value, a number setting a number and a switch `true`/`false`; anything else is refused on its key
  (`Must be a formula, written as text.`, `Must be a number.`).
- **Errors.** `position` (index of the character, from 0) is there only for a formula that does not parse; the message says it too.
- **Samples.** For every formula among the changes of a check that parses, `GameSettings.Samples`: every input at its example, then each at
  its least and its largest, with the group's settings as the changes leave them. Empty when no formula is changed. A key the caller may
  not see gives none.
- **Evaluate.** `GameSettings.Evaluate` against the config in force: `expression` left out works out the saved text; inputs left out are
  at their examples, all kept in their ranges; with `sweep`, `points` (2 to 101) values of one input evenly from `from` to `to`. What is
  wrong (an unknown key, a key that is not a formula, an unknown input, an input or bound that is not a number, points outside 2..101, a
  text that does not parse) is among `errors`, always with 200; outputs are what the game would use (in range, whole when the formula
  is). An owner-only key is an unknown setting to anyone else. Used by the Rules tab's calculator and curve.

The old whole-config save, `PUT /admin/gameplay` (the Gameplay tab), **never changes a settings group nor the rule mechanics**
(`GameplaySections.Stored`: `snakeRules`, `massDamage`, `perkTuning`, ..., `ruleMechanics`), whoever sends it and whatever it carries: the stored ones
always stay, so a page that loaded the config before a change on the Rules tab cannot put the old values back, unlogged. They change only through
the routes above (and the rule mechanics' own), which validate, log and push them. It keeps the custom events when it does not carry them.
`GET /admin/gameplay` names those sections in `storedSections`, and the Gameplay tab leaves them out of its save.
It may name the revision it was made on, as `?expectedRevision=` or an `expectedRevision` field of the body (as a PATCH): when the config moved on it is
refused, `409 { error: "revisionChanged", revision }`, and nothing is saved. Without one it is made on the revision in force. Either way, what it keeps
is read where the save happens (`UpdateIf`), and so it is for every other write of the whole config (the MCP gameplay tools such as `change_perk`, which
are refused when the config moved on since their summary, and the custom events' service): a change saved in between is never put back.

### Presets, export, import, change log

(Named configurations of the whole game, settings and rule mechanics, kept as files in the repository and read live from GitHub are **game styles**:
[GAME_STYLES.md](GAME_STYLES.md). Unlike a preset, a style puts every setting it leaves out back to its default.)

`GameSettingsTransfer` and `GameSettingsHistory`, behind these routes and the MCP tools alike. Applying a preset and importing are **one change** through
`GameSettingsService` (all or nothing, validated as a PATCH, on `expectedRevision`, logged as `apply_game_preset` / `import_game_settings`).

| Route | Body | Answer |
|---|---|---|
| `GET /admin/gameplay/presets` | | `{ stored, note, presets: [{ name, createdBy, createdAt, settings }] }`; `stored` false, with the reason, without the table |
| `GET /admin/gameplay/presets/{name}` | | `{ name, createdBy, createdAt, values: { key: value } }`; 404 `{ error: "unknownPreset" }` |
| `POST /admin/gameplay/presets` | `{ name, replace? }` | 200 `{ preset }`; 400 `{ errors }` (bad name, 100 presets already); 409 `{ error: "presetExists" }`; 403 `{ error: "ownerOnly" }` when replacing a preset that holds owner-only values without being the owner; 503 `{ error: "presetsNotKept" }` without the table |
| `DELETE /admin/gameplay/presets/{name}` | | 204; 404; 403 `{ error: "ownerOnly" }` when the preset holds owner-only values and the caller is not the owner |
| `POST /admin/gameplay/presets/{name}/apply` | `{ expectedRevision }` | 200 as PATCH plus `skipped: [{ key, message }]`; 400 `{ errors, skipped }`; 409 `{ error: "revisionChanged", revision }`; 404 |
| `GET /admin/gameplay/export` | | `{ format: "snake-game-settings", version: 1, revision, exportedAt, values: { key: value } }` |
| `POST /admin/gameplay/import` | the export plus `expectedRevision` | as apply |
| `GET /admin/gameplay/changes?skip&take` | | `{ stored, total, skip, take, note, items: [{ id, at, channel, who, tool, outcome, reason, revisionBefore, revisionAfter, changes: [{ key, old, new }] }] }`, newest first |

- **A preset** is a named snapshot of every value its maker sees (table `gameplay_presets`: name, json, created_by, created_at; migration `GameplayPresets`;
  in memory without a database). Names: 1 to 64 letters, digits, spaces, `- _ .`, unique in any case; at most 100 presets. `createdBy` is `owner`, `admin` or
  an MCP key's label, never an account. Without the table (migration not applied) none is listed and saving says so; nothing else is affected.
- **Applying** a preset changes the settings it holds to its values; settings it does not hold (added since) keep theirs; its keys that are no setting any
  more are left out and listed in `skipped`.
- **Import** takes an export: `version` must be 1 (`format`, when given, `snake-game-settings`); each key that is not a setting is left out and listed in
  `skipped` with `Unknown setting.`; settings the file leaves out keep their values. An export imported back gives the same values.
- **Change log**: the change log of every channel (the table `mcp_changes`) read for the settings: each entry whose lines read `key: from old to new.`
  or whose tool is a settings tool, with its keys parsed.
- **Owner only**: for anyone but the owner, an export, a preset's values and count, and the change log (also `mcp_changes` and the MCP tab) leave out the
  owner-only settings; their import or preset apply neither shows nor changes them (an owner's preset applied leaves them as they are, without naming
  them; in a file they are skipped as unknown, as any key that does not exist); a preset they save holds only what they see. A preset that holds
  owner-only values (one the owner saved) is the owner's: anyone else is refused replacing or deleting it (403 `ownerOnly` on the page, an error
  through MCP, nothing changed). In the change log a non-owner never reads an owner-only key, in the lines nor in the `reason` of a refused change:
  the parts of the reason about such a key are taken out, and a reason that would still name one reads only that it is about settings only the
  owner sees.

## Delivery

Game servers poll `GET /gameplay` every 5 s (the fallback) and, at the same time, hold **`GET /gameplay/revision?after=<their revision>&wait=25`** (API key,
as `/gameplay`): the manager answers `{ revision }` at once when the revision in force is another, else as soon as it moves on (or after `wait` seconds, at
most 30, with the same one). On a new revision the game server fetches `GET /gameplay` and applies it, so a change lands in well under a second. A
manager that does not answer the route (an older one) leaves the poll alone. Why a held request: the game servers have no persistent connection to the
manager (plain HTTP; RabbitMQ only carries join requests, one consumer per message), so it is the cheapest correct push, with no new package nor reconnect
logic. `GameplayRevisionWatcher` looks at the revision in force every 100 ms (any change is seen: the Rules tab, MCP, the old whole-config save, another
manager), wakes the held requests and sends **`GameplayRevisionChanged { revision }`** on the manager's hub to the admin pages that called
`WatchGameplay(adminKey)` (an admin: the bearer token, `access_token`, the site admin key or `X-Admin-Key`; anyone else is not joined).

The game server checks a revision once (`GameplayApplier`, on the sync worker, never on a room's loop): the config whole, its rules with it, which the rule
catalog then takes without checking them again. A revision it refused is not checked again while the manager serves it; the next revision is.
On the manager, `Current` of the config store takes no lock: the config kept is answered at once, the one caller that finds it older than 5 s looks at the
database (the others go on meanwhile), and a database that does not answer keeps the config kept in use, the next look waiting twice as long each time, up
to a minute. A save works out and checks the change before taking the store's lock; only the save on the expected revision happens under it.

## MCP

`game_settings_schema` (read, optional `category`), `game_settings` (read, optional `category`, `key`, `changedOnly`),
`check_game_settings` (read, `changes`; errors with `position`, and `samples` of the formulas changed), `evaluate_game_formula` (read, the
arguments and answer of the evaluate route), `change_game_settings` and `reset_game_settings` (write, two calls: a summary of each value
old to new and a confirm token, then the save on the revision the summary was made on). A formula's value is a string in every tool; the
schema tool shows its inputs and names. Presets, export, import and the change log: `game_presets`, `export_game_settings`,
`game_setting_changes` (read), `save_game_preset`, `apply_game_preset`, `delete_game_preset`, `import_game_settings` (write, two calls). See [MCP.md](MCP.md).

Besides these, every category has a pair of **generated tools** (decision 6 of the RFC): `rules_<category>` (read: the category's settings
with their argument names, values, defaults, ranges, units, when they apply, formulas with inputs) and `change_rules_<category>` (write, two
calls, one optional typed argument per setting named as the key's property, `change_rules_shots { shotCostMass: 2 }`), category in snake case
(`rules_kept_lives`). They go through the same service as `change_game_settings` and are made from the schema, so a new setting or category
gets them with no tool code ([MCP.md](MCP.md), "Generated tools").

## Storage

With a database, one row per group in `gameplay_sections` (name, json, updated_at), saved with the rest of the config in one transaction;
a group with no row reads as its defaults ([DATABASE.md](DATABASE.md)). Without one, the gameplay file holds them with the rest. A new
setting, or a new group, needs no migration. Presets are rows of `gameplay_presets` (in memory without a database), apart from the config and its revision.

## Adding a setting

1. Add a property with `[Setting("Label", Category = ..., Description = ..., Min = ..., Max = ..., Step = ..., Unit = ...)]` to a
   registered group (`SnakeRulesOptions`, `MassDamageOptions`, `FoodOptions`, `RoomMapOptions`, `SpawnOptions`, `SurvivalOptions`,
   `ProgressionOptions`, `PerkTuningOptions`, `WorldEventTuningOptions`, `SkillTreeSettings`, `BotOptions`, `BotBrainOptions`, ...), with its default as the initializer;
   the group's `EnsureValid` checks it already (`SettingRanges.EnsureHolds`, below).
2. Make the rule that uses it read it from the group's live settings, as the others do.
3. Rewrite the site's copy of the keys (`UPDATE_SETTING_KEYS=1 dotnet test --filter SettingKeysFileTests` writes
   `Application.Ui/src/locales/settingKeys.json`, read by specs only) and give the setting its texts: a label and description under
   `admin.rules.labels` / `admin.rules.descriptions` in `en.ts` (the English of the attribute) and `pt.ts`. An owner-only setting gets none there,
   since the locale files reach every browser and bots pass for people: its Portuguese goes in the manager's
   `Gameplay/OwnerSettingTexts.Portuguese.json`, sent with the schema to the owner alone. Tests on both sides fail until it is done.

That is all: the schema, the Rules tab, the HTTP routes, the MCP tools, the storage and the change log pick it up by themselves.

A **new group** is a record implementing `ISettingsGroup`, a property of `GameplayConfig` (default `new()`, checked in `EnsureValid`) and a
line in `GameSettings`' registered groups; the manager stores and keeps it with no code of its own. On the game server, a `LiveSettings<T>`
of it registered in `AddGameServices` and reconfigured by `GameplayApplier`, read by the rules once per call.
Every group's `EnsureValid` calls `SettingRanges.EnsureHolds(this)`, driven by the attributes so no group can forget a part: every number inside its
`[Setting]` range, every `[Formula]` parsing and, on its sample grid with the group's numbers as they are, finite and inside its range (the check a change
through the service makes, for a record read whole: a stored config, a game server's fetch, `LiveSettings`). A group's own rules (a least above a most)
come with it. `SettingsGroupChecksTests` proves it for every registered group from the schema: a number past its bound and a formula off its range are
refused. A group whose numbers bound another part of the config implements
`ISettingsGroupWithin`, so a change that breaks that part is refused on its own keys.

## Magic numbers

A test (`MagicNumberSweepTests`, in `src/Tests/Domain.Game.Tests/MagicNumbers`) sweeps `Domain.Game/Rules`, `Domain.Game/Services`,
`Domain.Game/Simulation` and the game server's `Services` and `Workers` for numbers in code: everything but comments, strings, settings records, option defaults (`{ get; init; } = 3`) and the
`[Setting]`, `[Formula]` and `[FormulaInput]` attributes. 0, 1, 2, 0.5, 100, 1000, tolerances written `1e-9`, array indices, bit shifts and
180/360 next to `Math.PI` are always fine. Any other number fails the build unless the allow-list `MagicNumbers.allow` (same folder) names
it, one line each:

```
Domain/Domain.Game/Rules/WorldEventRules.cs | /is < .+ or > / | validation range of an event option
Domain/Domain.Game/Rules/BotGoals.cs | /const int Patches = / | algorithm internal: the grid food piles are weighed on
```

the file under `src/`, then a literal (allowed anywhere in that file, by value) or a `/regex/` (every number on a matching line), then why.
The parts are apart by ` | `. First ask whether the number decides how the game plays: then it belongs in a settings group, not on the
list. What stays (RFC 2.7): validation ranges and safety limits, protocol and bandwidth, look-only numbers, algorithm internals, built-in
catalogs that have their own editor. No rule is left on the list to move: the food, rooms, spawn and survival numbers are settings groups, and
the view limits of `PlayerViews` (300 and 3200 world units) stay as a protocol limit, not a game rule. The constants that hid in the services became
settings too: the maze's wall cost cadence and its space from the edges and from heads (`worldEventTuning.maze*`), the pellets of a whole snake
(`snakeRules.wholeSnakeLeastPellets`) and the most people of a survival run (`survival.maxPlayers`). What stays of the services and workers is
engine timing (the 60 steps a second of `TickRateService`, a snapshot every second step, the swarm stepped with the snapshots, a stall caught up
at most 5 steps or one second of fruit, the world food pass once a second, the reaper, sync and report intervals), bandwidth (the food grid of
240 units), caches (what perk scripts said, kept 250 ms; what a bot knows of its own perks, 5 s), safety limits (2000 remains tracked, 256
commands a drain, 8 areas a head is in), retry windows of calls to the manager, and algorithm internals (30 spots tried for a maze, the 16
points of a ring hit test, the 4 decisions a bot keeps waiting, list capacities). An entry that allows no number the sweep
finds is an error too (`AllowList_HasNoDeadEntry_EveryEntryAllowsANumberTheSweepFinds`), so a constant that moves or goes takes its line with it. The bot brain's
constants moved into `botBrain` (phase 5); what stays of the bot code is the name generator, the hash of a bot's public id, the candidate headings of
the steering search and the grid food piles are weighed on.
