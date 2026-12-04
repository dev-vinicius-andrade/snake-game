# Rule mechanics (domain, game server and manager built; admin page to come)

An administrator **adds a mechanic with no deploy**: "a kill of a much bigger snake gives 3 s of speed", "eating while boosting heals a little",
"every 30 s near the zone's rim costs 2 mass". A **rule** is one **trigger** (a moment the game already has) + one **condition** (an expression
of the formula language, [GAME_SETTINGS.md](GAME_SETTINGS.md#formulas)) + 1 to 4 **effects** from a fixed catalog, each number an expression too.
Nothing else: no loops, no state of its own, no new wire format. Design: [research/CONFIG_ENGINE.md](research/CONFIG_ENGINE.md), 3c (decisions 6
and 7). It reuses the safety pieces of [custom events](CUSTOM_EVENTS.md): Off / Trial / Live, room switches, the counted path of minted mass, the
fail-safe.

**Built** (Domain.Game and the game server): the model and its JSON, the checks (`RuleMechanicRules`), the ten triggers hooked in the game, the
seven effects through the paths the game has, the runner of the room loop with its limits, `GameplayConfig.RuleMechanics` applied with the
config revision, the coins and experience of rules counted per life and sent in the life's report, the level-up kept until the next spawn.
**Built in the manager** (see [The manager](#the-manager)): storage as a row of `gameplay_sections` (no table of its own), `RuleMechanicsAdmin`, the
routes under `/admin/rule-mechanics`, the MCP tools and one pair of tools per rule, and the **payout** of `ruleCoins` / `ruleXp` with its caps per
life and per account and UTC day ([Coins and experience in the report](#coins-and-experience-in-the-report)). **Not built yet**: the **Mechanics**
tab, the room switch `rule:<id>` in **Configure**.

## A rule

```json
{ "id": "giant-slayer", "status": "Trial", "version": 1, "nameEn": "Giant slayer", "namePt": "Mata-gigante", "description": "Speed for a big kill",
  "trigger": "Kill", "when": "otherMass >= 2 * mass", "chance": 1, "cooldownSeconds": 10, "mostPerLife": 1000,
  "effects": [{ "effect": "PowerUp", "target": "Self", "kind": "BoostSpeed", "seconds": "3", "amount": "2" }] }
```

`RuleMechanicDefinition` / `RuleMechanicEffect` (`Domain.Game/Rules`), written with `GameplayConfig.Json` (camel case, enums by name, nulls left
out). An expression field may also be sent as a JSON number (`"seconds": 3` reads as `"3"`); it is written as text.

| Field | What | Limits (`RuleMechanicLimits`) |
|---|---|---|
| `id` | `[a-z0-9-]`, unique; a room switches it as `rule:<id>` | 2 to 40 characters; at most 30 rules; not `mechanics`, `mechanic-options` or `rewards` (`RuleMechanicRules.ReservedIds`: their tool `rule_<id>` is an MCP tool already, [MCP.md](MCP.md)) |
| `status` | `Off` (never runs), `Trial` (only in rooms an administrator switched on in **Configure**), `Live` (every room unless switched off). A private room's host may switch a rule off, never on: `POST /rooms` drops every `rule:<id>` set to on | |
| `version` | counts the saves of the rule: the manager makes a rule at 1, raises it on every change, and refuses a save sent with another than the stored one | 1 or more |
| `nameEn`, `namePt`, `description` | for the administrators; optional (the id stands in for the name) | names 40, description 300 characters; no control characters, no `<` `>` |
| `trigger` | one of the table below | |
| `when` | condition: not 0 fires; empty or left out: always | the formula limits (500 characters, depth 32) |
| `chance` | rolled after the condition holds | 0 to 1 (default 1) |
| `cooldownSeconds` | per snake and per rule, after a firing | 0 to 3600 |
| `mostPerLife` | firings per snake and per rule in one life | 1 to 1000 (default 1000) |
| `everySeconds` | `Tick` only (refused on any other trigger) | 1 to 600 |
| `effects` | 1 to 4: `effect`, `target` (`Self`, or `Other` for Hit, Hurt and Kill), and its fields | below |

The language has no `and` / `or`: a comparison is 1 or 0, so `(boosting == 1) * (foodValue >= 3)` is "both", `max(a > 1, b > 1)` "either".

### What an expression reads

- **The common inputs**, every trigger: `mass`, `length` (segments), `aliveSeconds`, `boosting` (1/0), of the snake of the moment.
- **The inputs of its trigger** (table below).
- **The number settings of the game by name**: every `number` or `integer` setting of the schema that is not for the owner only, at the values of the
  config in force (`RuleMechanicSettings`), **always under its key** (`snakeRules.shotCostMass`, `massDamage.bodyShare`), and also under the part of
  its key after the group (`shotCostMass`) while no other group has that part and no input or function has that name. A shared short name is left
  out (today `daily`, `maxPerLife`, `perAchievement`, `perFeat`, `perKill`: write `coins.maxPerLife`); the editor's chips (`settingInputs`) are the
  short names. So that adding a setting never takes a short name a stored rule reads (the rule would stop parsing, and a config holding it would be
  refused), `RuleMechanicSettingNamesTests` keeps the shared short names to that fixed list: a new setting whose short name another group has fails
  the build; give it another name. Writing the key is the safe form for a rule meant to last.

Every input is kept inside its range before an expression reads it, as the formulas' inputs are. **No input tells a bot from a person**: no
`isBot`, no id, no name; a rule acts on bots and people alike ([BOTS.md](BOTS.md)).

## Triggers

| Trigger | When (where the game tells it) | Inputs | `Other` |
|---|---|---|---|
| `Eat` | the snake eats food (`GameStateService.CheckFoodCollision`) | `foodValue` 0..1000 | |
| `Hit` | a shot of the snake hits a snake (`HitByShot`, `KillByShot`) | `head` 1/0, `massTaken` 0..100000, `otherMass` (before the hit) | the snake hit |
| `Hurt` | the snake is hit: a shot (`HitByShot`, `KillByShot`), a strike (`StrikeHead`, `StrikeBody`), a mine (`StrikeBody` of a blast), the zone (`ApplyZoneDamage`) | `head`, `massTaken`, `cause` 0 shot, 1 strike, 2 mine, 3 zone | the shooter, for a shot by a snake |
| `Kill` | the snake kills a snake (`RegisterKill`: a shot, or a snake that ran into its body), before the kill's credit and plunder | `otherMass`, `otherLength` | the snake killed |
| `Spawn` | the snake is born (`CreatePlayerInRoom`); read when the runner gets to it, after a kept life was given back | `livesKept` 1 when it came back with a kept life ([GAME_DESIGN.md](GAME_DESIGN.md), 5c) | |
| `Tick` | every `everySeconds` of a living snake (by the runner) | `inZone` 1/0 (1 with no zone), `distanceToEdge` from the zone's rim (100000 with no zone) | |
| `Boost` | a boost spends mass (`MovePlayer`) | `massSpent` | |
| `EnterEvent` | the head enters the circle of a running custom event or the maze (by the runner, each frame) | `strikes` 1/0 (the event has a block of strikes), `secondsLeft` | |
| `PickPerk` | the snake takes a perk or a reward: a prize or a food that gives a perk or a reward, the turret's or the vault's prize, a bounty | `tier` of the perk it names (0 for none), `perksHeld` | |
| `LevelUp` | the first spawn after a life whose report raised the account's level (the manager's `xp.leveledUp`, kept per account in memory until that spawn; lost on a restart; guests never level) | `level` | |

The ranges of the inputs are in `RuleMechanicInputs` (for the editor's chips and calculator later).

## Effects

| Effect | Fields (numbers are expressions) | Through | Caps |
|---|---|---|---|
| `GiveMass` | `amount` | `EventMassLedger` (the counted path of mass made from nothing, shared with custom events), then the snake's mass | 0 to 200 a firing; the ledger's cap of 5000 a room in an hour |
| `TakeMass` | `amount`, `canKill` (off) | the mass damage path (`LoseMass`: it falls as food by the head); a snake that cannot be hurt is left alone | at most 60% of the mass a firing; off: never leaves less than 1; on: a take that finds no mass kills (an extra life saves it) |
| `PowerUp` | `kind` (`PerkReward.PowerUpKinds`), `seconds`, `amount` (not read for a switch) | as a reward's power-up (`PowerUpRules.Give`) | the rewards' ranges: 0 to 120 s, a share below 1, a strength up to the kind's most |
| `DropFood` | `count`, `value` (1 when left out) | the food field (`RainFood`), at random within 90 of the head | 0 to 20 a firing, worth 1 to 10; none past 1.5 times the room's normal food |
| `Strike` | `radius`, `warningMilliseconds` (1500 when left out), `headsToo` (off) | marked at the head in the room's strikes, falls through `StrikeArea` after its warning | radius 10 to 300, 500 to 10000 ms; dropped past the room's cap of 40 marked strikes |
| `GiveCoins` | `amount` | counted for the life (`LifeStats.AddRuleCoins`), sent as `ruleCoins` in the report | 0 to 50 a firing, 200 a life, 1000 an account a UTC day (the manager) |
| `GiveXp` | `amount` | counted for the life, sent as `ruleXp` | 0 to 100 a firing, 400 a life, 2000 an account a UTC day (the manager) |

An effect on a dead snake does nothing, but a drop of food or a strike still lands where its head was. Coins and experience go to a signed-in
snake only (a guest gets nothing), a bot's account the same as a person's. No effect names a player or shows text.

## Running (`RuleRunner`, `Domain.Game/Services`)

- **One runner in the room loop** (`GameWorkerService`, after the simulation steps of the frame, so the moments of a frame are answered in it;
  the snakes its effects kill are told and removed with the others). Rules are compiled once per config revision (`RuleMechanicCatalog`, the
  formulas' cache) and indexed by trigger: **a moment with no rule costs one array check** (`RuleMoments.Wants`) and is not kept.
- The game tells its moments to `RuleMoments`, room by room, with the snake as it is at that moment; the runner takes them each frame and runs the
  rules of each trigger in id order. **No chain**: while an effect is applied nothing is told (`RuleMoments.Quiet`), so an effect never fires a
  trigger (a `GiveMass` is no `Eat`, a rule's strike no `Hurt`).
- Per firing: the room applies it (Off never; Trial only where `rule:<id>` is on; Live unless off there), not ended in the room nor switched off on
  the server, the snake under `mostPerLife` and out of the cooldown, the condition holds, then the chance (the room's random numbers). Every number
  an expression gives is kept inside its cap and rounded where whole; one that is not a number is the least of its range.
- **Fails safe**: each firing is guarded and its work counted. One that throws ends its rule in the room; when all the rules of a room do more than
  `RuleMechanicLimits.WorkBudget` (20000) work a frame for 30 frames in a row, the busiest of the frame is ended in the room. Work is counted, not
  timed, so a server slow for a while (another process, a pause of the collector) ends no rule that is not busy: a firing past its pace counts 1, each
  expression it evaluates 1, each effect it applies and each food a drop lets fall 10 (`EffectWork`); an expression costs some 20 ns, so the budget is
  some 0.4 ms of expressions a frame. What the runner reads outside a firing is guarded too: a snake that cannot be read for a late moment, a Tick
  or an EnterEvent ends the rules that needed it, and anything else that throws in the runner's frame ends every rule of the room (and takes their
  strikes off its map); either way the room's frame goes on (the dead are removed, the snapshot is sent). Three failures in a row, across the rooms of
  the server, switch a rule off on the server until the revision changes (logged: "Rule mechanic ... was ended").
- **Cost**: without rules a frame does one check and allocates nothing; with rules, a frame of moments, conditions and Tick rules allocates nothing
  either (`RuleRunnerTests`, the effects' own paths aside).

## Coins and experience in the report

`LifeStatsReport.RuleCoins` / `RuleXp` (within the caps of a life; kept with a kept life) travel in `POST /accounts/{id}/stats` as `ruleCoins` /
`ruleXp`, left out when 0; the report a kept life leaves for its account if it never comes back carries them the same way. A manager that does not
know them ignores them.

**The manager pays them** (`RulePayouts`, `Accounts/RulePayouts.cs`) with the life's other coins (`CosmeticsService.Earn`) and experience
(`ProgressionService.Earn`), in the same change of the wallet and of the progress, **once per report** (a report applied before pays nothing again).
Whatever a game server sends, the manager holds the caps again (`RuleMechanicLimits`): what a life asks for is kept within 0 and the cap of a life
(200 coins, 400 experience; a negative or absurd number pays 0 or the cap), then within what is left of the cap of the account's **UTC day** (1000
coins, 2000 experience): the report that reaches it is paid the part left, the next ones nothing, and the next UTC day starts again. Rule coins do not
use up the daily coins. One rule for every account: a guest has no account and gets nothing, a bot's account is paid exactly like a person's.

What was paid on a day is kept with the account: `wallets.rule_coins_on` / `rule_coins_today` and `progress.rule_xp_on` / `rule_xp_today`
(migration `RuleRewardsPerDay`, [DATABASE.md](DATABASE.md)). The answer to the report has the part as `coins.rules` and `xp.rules`; the game server
passes it on in `CoinsEarned` and `XpEarned` (`rules`, left out when 0), and the death screen shows it as **Bonuses** / **Bônus** next to the other
parts. The MCP read tool `rule_rewards` tells the caps and, for today, how many accounts were paid, how much, and how many reached the cap, with no
account named ([MCP.md](MCP.md)).

## Checks (`RuleMechanicRules`)

`RuleMechanicRules.Errors(rules, config)` gives every error by rule and field (`RuleMechanicError`: `ruleId`, `field` such as `when` or
`effects[0].seconds`, `message`, `position` for an expression that does not parse); `EnsureValid` throws them (`RuleMechanicInvalidException`), and
`GameplayConfig.EnsureValid` calls it, so a config with a bad rule is refused whole on save and by a game server. Each expression must parse with
only the names of its trigger and, on the formulas' sample grid over the inputs it reads (with the settings at the config's values), give finite
values inside its field's range (the condition: finite). At run time the caps hold anyway, also where the grid did not look.

## The manager

**Storage.** The rules are `GameplayConfig.RuleMechanics`, so they reach the game servers with the config's revision like everything else. With a database
they are one row of `gameplay_sections`, `ruleMechanics`, the list as JSON (`GameplaySections.RuleMechanics`, saved and read with the settings groups by
`GameplaySectionMapper`): no table and no migration of their own. Without the `GameplaySections` migration a save that holds rules is refused with the reason.
The old Gameplay tab's `PUT /admin/gameplay` never changes them, whatever it carries (it keeps the settings groups the same way); an import of the game
settings or a preset keeps them too. Rules change only through `RuleMechanicsAdmin`.

**`RuleMechanicsAdmin`** (`Gameplay/`) is the one service: list, get, check, save, set the status, delete, evaluate. A save creates a rule at version 1, or
replaces the one with its id when it carries the stored `version` (then one more); another version is refused as stale; the same rule again changes
nothing. Any administrator may do everything, Live included (decision 7). Every change goes to the change log (`mcp_changes`, read by `mcp_changes` and
`game_setting_changes`) with who made it: `admin` / `owner` for the admin page, `mcp` and the key's label for MCP, and the tool (`save_rule_mechanic`,
`set_rule_mechanic_status`, `delete_rule_mechanic`, or `change_rule_<id>`). A problem is always `path: message`, the path as the checks name the field
(`when`, `effects[1].amount`, `everySeconds`; none for the list's own, "There may be at most 30 rule mechanics.").

**Routes** (`AdminRuleMechanicsController`, admin auth; JSON camel case, enums by name as `GameplayConfig.Json`):

| Route | Body | Answer |
|---|---|---|
| `GET /admin/rule-mechanics` | | `{ rules: RuleMechanicDefinition[], options }` |
| `GET /admin/rule-mechanics/options` | | `options` (below) |
| `GET /admin/rule-mechanics/{id}` | | the rule, or 404 |
| `POST /admin/rule-mechanics/check` | a rule | `{ problems: string[] }` (empty: it would be accepted); 400 `{ problems }` when the body is no rule |
| `POST /admin/rule-mechanics/evaluate` | `{ trigger, expression, inputs: { name: number } }` | `{ value }`; 400 `{ problems }` for an unknown trigger, an input the trigger does not have (or not a number), an expression that does not parse or gives no number. An input left out is at its example; every input is kept in its range as at run time; the settings are those in force |
| `PUT /admin/rule-mechanics/{id}` | a rule (its `id` is the route's) | 200 `{ rule }` (version raised); 400 `{ problems }`; 409 `{ problems }` when `version` is stale |
| `PUT /admin/rule-mechanics/{id}/status` | `{ status }` | 200 `{ rule }`; 404; 400 `{ problems }` for no status |
| `DELETE /admin/rule-mechanics/{id}` | | 204; 404 |

`options` = `{ triggers: [{ name, inputs: [{ name, min, max }] }], commonInputs: [{ name, min, max }], effects: [{ name, fields: string[] }], targets,
statuses, powerUpKinds, settingInputs, limits }`: a trigger's `inputs` are its own (the common ones are `commonInputs`); an effect's `fields` are the ones it
reads, `kind` first for a power-up, then its expressions, then its switch (`canKill`, `headsToo`); `settingInputs` are the number settings an expression may
read by name (`RuleMechanicSettings`, never an owner-only one); `limits` every public constant of `RuleMechanicLimits` by its name in camel case
(`maxRules`, `maxGiveMass`, ...). Built from the domain (`RuleMechanicOptions`), so a trigger, effect or limit added there shows with no code.

**MCP** ([MCP.md](MCP.md)): `rule_mechanics`, `rule_mechanic_options`, `check_rule_mechanic`, `evaluate_rule_expression` (read); `save_rule_mechanic`,
`set_rule_mechanic_status`, `delete_rule_mechanic` (two calls, any admin key); and for each stored rule its own pair, `rule_<id>` and `change_rule_<id>`
(dashes as underscores; typed arguments `when`, `chance`, `cooldownSeconds`, `mostPerLife`, `everySeconds`, `status`, and `effect<N><Field>` for each
effect's numbers, effect 1 the first), a typed front over the same plan and service as `save_rule_mechanic`.

**Admin page, Mechanics tab**: with no rule open the tab is the list of rules. Opening one (or making a new one) gives the editor the whole
width, the list folded into a **picker** above it: a select of the rules by name and status to go to another, "New mechanic", and "Back to
list" (`MechanicRulePicker.vue`). The editor shows the rule's identity on one line (id, English name, the status menu) with a pencil that
opens the id, both names and the description in a dialog; a new rule opens that dialog first. Under it the rule is a **chain of small boxes**,
left to right with arrows: **When** (the trigger) → **Only if** (the condition) → **Then 1 … Then N** (1 to 4 effects) → **+** (another
effect, off at the most) → **Pace** (dashed: chance, cooldown, most per life, and how often for a Tick rule). Each box shows its part in a
few words (`src/game/conditionSummary.ts`, `src/game/ruleChain.ts`): the trigger, the condition by the builder's labels ("Other snake's mass
≥ 2 × My mass", "all of 3", "Always", or the expression shortened when the builder cannot show it), the effect and its numbers, the pace.
A box is a button that opens its part's settings in a dialog (`RuleChain.vue`, `RuleChainBox.vue`, `RulePartDialog.vue`); the fields edit
the rule as they change, and Done, Escape or a click outside close it. Below 700px of width the chain is a column with down arrows. The
server's check marks the box each problem belongs to with a red border and "!" (the pencil for the identity) and shows it on its field in
the dialog; problems no box holds are listed under the chain. Save, Delete and Cancel stay at the bottom of the editor.
The condition (the Only if dialog) is built without typing: groups of "all of these" / "any of these" holding rows of field, operator and
value, the fields being the trigger's inputs and the game settings by their names in the language (`src/game/conditionBuilder.ts`,
`useConditionBuilder.ts`, `components/admin/mechanics/Condition*.vue`). The builder writes the same `when` text (a product for "all", `max`
for "any"), shown read only under the builder; "Edit as expression" switches to the formula editor, and a saved condition the builder cannot
show (other functions, `+ - / ^`, more than 3 levels) opens as an expression with a note. An effect's amount has the same choice: a number,
or a number times a field.

## Code

| Piece | Where |
|---|---|
| Manager: storage, service, words, options | `GameplaySections.RuleMechanics`, `Persistence/GameplaySectionMapper.cs`, `Gameplay/RuleMechanicsAdmin.cs`, `RuleMechanicWords.cs`, `RuleMechanicOptions.cs` |
| Manager: routes | `Controllers/AdminRuleMechanicsController.cs` |
| Manager: MCP | `Mcp/Tools/RuleMechanicReadTools.cs`, `RuleMechanicWriteTools.cs`, `Mcp/McpRuleMechanicWrites.cs`, `RuleMechanicParts.cs`, `Mcp/Generated/RuleMechanicToolSource.cs` |
| Model, limits, inputs, checks | `Domain.Game/Rules/RuleMechanicDefinition.cs`, `RuleMechanicLimits.cs`, `RuleMechanicInputs.cs`, `RuleMechanicRules.cs` |
| Rules in force, compiled | `Domain.Game/Services/RuleMechanicCatalog.cs` (applied by `GameplayApplier`) |
| Moments, level-ups | `Domain.Game/Services/RuleMoments.cs` (level-ups set by `HttpStatsReporter`) |
| Runner | `Domain.Game/Services/RuleRunner.cs` (called by `GameWorkerService`) |
| Hooks and effect paths | `Domain.Game/Services/GameStateService.Rules.cs` (`IRuleWorld`) |
| Coins and experience of a life | `Domain.Game/Stats/LifeStats.cs`, `LifeStatsReport`, `StatsReportBody` |
| Tests | `RuleMechanicRulesTests`, `RuleRunnerTests`, `GameStateServiceRulesTests`, `LifeStatsRuleRewardsTests` (Domain.Game.Tests); `RuleMechanicsTests` (game server, the example of the design); `RuleMechanicsAdminTests`, `RuleMechanicsEndpointTests`, `McpRuleMechanicTests`, `McpRuleMechanicGeneratedToolsTests`, `EfGameplaySectionsTests` (manager) |
