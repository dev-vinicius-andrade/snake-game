# Custom events (step 1 built; the rest designed)

**The need:** "We need a way to be able to create new events for the game."

Today every world event is hard-coded ([WORLD_EVENTS.md](WORLD_EVENTS.md)): an admin can tune the numbers of the lightning storm, the
meteors, the turret, the zone, the vault, the bounty, the fruit shower, the mine field, the sugar rush and the maze, and switch them on or
off, but **a new event needs a programmer and a deploy**. This document designs a way for an admin to make new events from the admin
page, with no deploy. **Step 1 of the [build plan](#9-build-plan) is built**: see [What is built](#what-is-built-step-1) below. The rest
of the document is the design the next steps follow.

**Two readings of the request**, one design:

1. **Main:** the owner, as admin, makes new events himself (a gold rush, a king of the hill, a second boss).
2. **Second:** limited-time events (a weekend, a season) built from what exists. See [Scheduled events](#5-scheduled-and-limited-time-events).

**What they share:** the event model (the recipe), the one runner, the safety limits, the wire format, the admin editor and the room
switches. **What only the second adds:** a date window on the recipe, a lobby banner, and rewards or badges that exist only while it runs.
Build the first and the second is a small step on top.

---

## What is built (step 1)

Recipes of **three blocks** (marked strikes, food rain, area effect), the **Events** tab, **Off / Trial / Live**, **Start now**, and the generic
client pieces. Not built yet (later steps): the other blocks (mines, free boost, paying area, targets, marks, hold the area), date windows
and the lobby banner, stats and achievements, rewards of an event, scripts, the dry run, "Copy from a built-in", and "switched off by the
server" shown in the manager's list (a game server only logs it).

### A recipe as built (`CustomEventDefinition`, `Domain.Game/Rules`)

| Part | Fields | Limits (`CustomEventLimits`, checked by `CustomEventRules` on every save and when a game server takes a revision) |
| --- | --- | --- |
| Id, status | `id`, `status` (`Off`, `Trial`, `Live`), `version` (1) | id `[a-z0-9-]`, 2 to 40, not a built-in name (`lightning`, `meteors`, `turret`, `zone`, `fruit-shower`, `bounty`, `mine-field`, `mines`, `sugar-rush`, `maze`, `vault`, `custom`, ...); ids unique; at most 50 recipes |
| Look | `nameEn` (required), `namePt`, `textEn`, `textPt` (banner line, placeholders `{n}` name, `{s}` seconds, `{d}` distance), `icon` (`game-icons:name`, `pixelarticons:name`, `ph:name` or `mdi-name`, 64 characters at most; the names that ship are listed by the `icons` MCP tool and picked on the admin page with the icon picker, see [PERKS.md](PERKS.md#icons)), `colour` `#rrggbb`, `sound` (one of the client's sound ids), `tintColour`, `tintAlpha`, `compass` | name at most 40, text at most 140 characters; no control characters, no `<` or `>`, no other placeholder; tint at most 0.6. The client shows them as text, never markup |
| When | `minIntervalSeconds`, `maxIntervalSeconds`, `minPlayers`, `durationSeconds`, `warningSeconds` | at least 60 s apart (up to a day); 5 s to 10 min; warning 0 to 60 s; 1 to 100 players (counted as for the built-ins: every snake) |
| Where | `place` (`Map`; `Circle` at a random spot whole inside the room; `AroundSnake`, around a random living head when it begins), `radius` | radius 50 to 2000; a room that cannot hold the circle or a strike (`RoomSizeRules.Holds`) never gets the event |
| What happens | `effects`: 1 to 6, each a `block` with `fromSecond`, `toSecond` (inside the event) | see the blocks below |

| Block | Fields | What it does, reusing what exists |
| --- | --- | --- |
| `Strikes` | `count`, `strikeRadius`, `warningMilliseconds`, `aimedShare`, `look` (`Lightning`, `Meteor`), `headsToo` (off) | Strikes marked inside the area over the effect's time, each in `IGameState.Strikes` (the snapshot's `strikes`, with `e`), falling through `IGameStateService.StrikeArea`: the damage of lightning or a meteor. With `headsToo` off a strike takes only the body segments it reaches and never kills. Radius 10 to 300; 1 to 40 strikes, at most 40 for all strike blocks of a recipe; past the room's cap of 40 marked at once a strike is dropped, never shown |
| `FoodRain` | `perSecond`, `valueFactor` | Food of that value falls at random inside the area through the food field (`IGameStateService.RainFood`), as the fruit shower's does. 0.5 to 15 a second (all rains of a recipe together), value 1 to 10; at most 300 foods an event, and none while the room holds 1.5 times its normal food count; a stall pours at most a second of food |
| `AreaEffect` | `effect`, `amount` | Every living snake whose head is inside has that power-up (`PerkReward.PowerUpKinds`, in the ranges of the rewards' power-ups) for 600 ms, given again every 250 ms (`PowerUpRules.Refresh`, `IGameStateService.RefreshPowerUp`): leaving ends it soon after, and a longer power-up from a reward is never cut short |

No field is a damage number. A strike takes what lightning or a meteor takes ([GAME_DESIGN.md](GAME_DESIGN.md), sections 3 and 4).

**Mass made from nothing.** The caps (500 an event, 5000 a room in an hour) are in `CustomEventLimits`, and `EventMassLedger` is the one
counted path for them, tested. No block of step 1 pays mass (food is food, with its own caps above), so nothing pays through it yet; the
blocks of steps 3 and 4 (hold pay, a pot) must. The caps are constants for now, not yet settings the owner edits on the page.

### Running (`CustomEventRunner`, `CustomEventCatalog`, `Domain.Game/Services`)

- Called by the game loop every frame, next to the other runners; the snakes its strikes kill are told and removed with the others.
- Each recipe on its own schedule (`EventSchedule`): a warning (`p` 0: the circle and the banner, nothing happens), then on (`p` 1) for its duration.
- **At most 2 custom events at once** in a room, and a **quiet gap of 30 s** after one ends. Built-ins are not held by it.
- **Off** never runs. **Live** runs in every room where world events run, unless the room switched it off (`event:<id>` off). **Trial** runs
  only in a room where it was switched on (`event:<id>` on, from **Configure** in the admin rooms list). The master switch of world events
  (with what a room chose) applies as to the built-ins. A switch turned off while it runs ends it at once.
- **Fails safe**: a frame of an event runs inside its own `try` and is timed; an exception, or more than 1 ms a tick for 30 ticks in a row,
  ends that event and clears what it marked (food that fell stays, as any food); the room goes on. **Three failures in a row** of a recipe,
  across the rooms of the server, switch it off on that server **until the config revision changes**; it is logged ("Custom event ... was ended").
- **Start now**: `POST /admin/rooms/{id}/events/custom:<id>` (the built-ins' route) or `POST /admin/custom-events/{id}/start/{roomId}`. It
  starts at the next frame, whatever the players it asks for and inside the quiet gap; it answers 409 "not now" when the event is off in the
  room (an Off one, a Trial one not switched on there, a Live one switched off), nobody is in the room, it is going already, or two are.

### Owner and admins

**The owner is a request with the admin key** (`X-Admin-Key`) or a signed-in account with the `owner` role ([ROLES.md](ROLES.md)). Any admin (signed in with the `admin`
role) makes, edits, checks, tries (Trial), deletes and starts events, and may take one off Live; putting one Live or changing a Live one answers
**403 `ownerOnly`** without the key, on the Events endpoints and on the gameplay save alike (`CustomEventRules.LiveChanges`).

### MCP tools

An assistant reaches the same service through the manager's MCP server ([MCP.md](MCP.md#custom-events-through-mcp)): `custom_events`, `custom_event`, `custom_event_options`
(read), `check_custom_event`, and `save_custom_event`, `set_custom_event_status`, `delete_custom_event`, `start_custom_event` (two calls each). The MCP admin key is
not the owner: it can never put an event Live or change a Live one.

### Storage and transport

`GameplayConfig.CustomEvents`, saved and checked with the rest of the config, in the table `custom_events` (migration **`CustomEvents`**, ready,
**not applied**: [DATABASE.md](DATABASE.md)), reaching game servers with the config revision (`GameplayApplier` puts the recipes on the
`CustomEventCatalog`). A save of the Gameplay tab (or an older page) without a `customEvents` key keeps the stored ones. Without the table the
manager reads no custom events and saves the rest as before; a game server of an older build ignores the field.

### Admin api (under the admin auth; one service, `CustomEventsAdmin`, behind every call)

| Call | Answers |
| --- | --- |
| `GET /admin/custom-events` | the recipes with their cost, `isOwner`, and the editor's options (sounds, power-up effects, limits, ...) |
| `GET /admin/custom-events/{id}` | the recipe; 404 |
| `PUT /admin/custom-events/{id}` | creates or replaces it: 200 the recipe; 400 `{ error, problems }` in plain words; 403 `ownerOnly` |
| `PUT /admin/custom-events/{id}/status` | `{ status }`: 200; 403 `ownerOnly`; 404 |
| `DELETE /admin/custom-events/{id}` | 204; 404 |
| `POST /admin/custom-events/check` | `{ problems, cost }`, nothing saved |
| `POST /admin/custom-events/{id}/start/{roomId}` | 204; 404; 409 `notNow`; 502 |
| `GET /gameplay/toggles` (public) | `events` gains the **Live** custom events (`custom: true`, name, icon, colour), so hosts can switch them; Off and Trial ones never appear |

### On the wire

- `EventBegin` `{ i, n: {en, pt?}, ic, col, snd, tx?: {en, pt?}, tint?: {c, a}, cmp }`, sent to a player once: when the event begins, or when
  the player is first sent a snapshot while it runs. `EventEnd` `{ i }` when it is over. An older client ignores both.
- Snapshot `ev: [{ i, p, t, a?: {x, y, r} }]`, **left out while no custom event runs**: a snapshot without custom events is byte for byte what
  it was (a test pins it). A strike of a custom event carries `e` (the `i`), left out for the built-ins.
- Client: `EventHint.vue` (icon, text with the placeholders filled, countdown, arrow to the circle; up to 2), `render/customEvents.ts` (the
  circle: dashed rim and light fill in the event's colour, and the tint while on; fill and tint drop under `?perf`), strikes with `e` in the
  event's colour, the sound once when the look arrives.

### Bots

Bots meet a custom event as a built-in one: its strikes are in the room's strikes, which they already flee, and its rich food is in the room's
food, which they already weigh by value (`CustomEventBotsTests`). Nothing tells a bot it is a custom event, and nothing in a recipe counts people
apart from snakes: there is no "people only" condition. An area effect is given to every snake inside. A bot does not yet steer into a helpful
area (an area goal is step 4).

### How to make the gold rush on the admin page

1. Admin page, tab **Events**: press **Start from the gold rush example** (or **Add event** and fill it in): name *Gold rush* (Portuguese
   *Corrida do ouro*, optional), an icon, colour `#ffd23f`, sound `shower`, text `{n}: gold falls on the circle, {s}s`.
2. **When**: every 300 to 600 s, 1 player, lasts 40 s, warning 5 s. **Where**: Circle, radius 400.
3. **What happens**: **Add block** Food rain, 12 a second, value 4; **Add block** Strikes, 8, radius 90, warning 1500 ms, aimed 0.25, look
   lightning, heads off.
4. **Check**: problems, if any, are listed in plain words; the cost panel shows strikes alive, bytes and danger. **Save** as **Trial**.
5. Tab **Rooms**: **Configure** a private room (or make one), switch *Gold rush* **On**, save; then **Start** it there (in the dialog, or
   **Start now** on the event's row with that room picked). Play it, change the recipe, repeat.
6. To put it **Live**, open the page as the **owner** (an account with the `owner` role, or the admin key) and set the status **Live**.

### Measured cost

`CustomEventCostTests` (Application.Game.Server.Tests) runs the gold rush above on the real game state, in a public room (5760 x 3240) of 30
snakes, 60 ticks a second for its whole 46 s, and writes what it measured (development machine, December 2026):

| | Estimate (section 8) | Measured |
| --- | --- | --- |
| Server time per tick | well under 0.1 ms | **about 0.02 ms** on average (one tick of about 7 ms once, the first strike's JIT; the 1 ms budget needs 30 slow ticks in a row) |
| Bytes per snapshot | about 380 B naive, about 100 B cut to the view | **about 80 B** on average (the `ev` entry and the strikes marked at that moment, at most 2 at once; strikes are not cut to the view) |
| Food | 12 a second | 300 foods, the cap of an event, reached in 25 s of its 40 |

Phones (`draw avg` under `?perf`) are not measured: no device was available.

---

## Decision summary

| Question | Recommendation |
| --- | --- |
| What an event is made of | **(c) both, built blocks first.** A recipe of blocks chosen in a form; scripts come later, as a hook for what blocks cannot say |
| Do built-in events change? | No. They stay hard-coded. The admin can **copy** one as a recipe to start from. Moving them to recipes is a later, optional project |
| Does a new event need a client build? | No, as long as it is made of generic shapes (circle, marks, targets, banner, tint). A new kind of drawing needs one |
| Where is it stored | One new table `custom_events` (jsonb recipe), rewards in the existing `world_event_rewards`; shipped through the config revision that exists |
| Safe by construction | A recipe has **no damage numbers of its own**. Mass is lost only through the code that strikes, mines, zones and shots already use |
| First usable step | Recipes with three blocks, made on the admin page, tried in a private room (step 1 below) |

---

## 1. What a custom event is made of

### The three options

| | (a) Building blocks | (b) Scripted events | (c) Both (recommended) |
| --- | --- | --- | --- |
| What the admin does | Fills a form: when, how long, where, what happens, what it gives | Writes JavaScript with hooks (`onStart`, `onTick`, `onEnter`, `onLeave`, `onEnd`) | Form first; a script box for the rest |
| Cost to build | Medium to large, once: the runner, the blocks, the editor, the generic client pieces | Large: a new host API, a new sandbox surface, hooks for events, an editor and docs. The engine (Jint, limits, editor) exists from [perk scripts](PERK_SCRIPTS.md), which cuts it, but a hook that can *do* things is a bigger surface than perk hooks that only *return numbers* | Blocks cost, then scripts on top: the script returns the same requests a block makes, so one set of caps guards both |
| Safety | Easy: every number is a field with a range, checked on save; nothing can run code | Hard: a script can try anything the API offers, so every verb must be capped inside the host | Blocks are safe by form; scripts go through the same capped verbs |
| Admin can make | Anything built from the blocks (6 examples below) | Almost anything the API allows, including odd rules | Everything of (a), plus rules that react to what snakes do |
| Admin cannot make | A rule that reacts to snakes in a new way (hold for 10 s, then pay the one with most kills) | A new drawing or a new sound (client), or anything the API does not offer | New drawings, new sounds, new movement physics |
| Who can use it | Anyone who can fill a form | Someone who can write JavaScript | Both |
| Risk of a bad event live | Low: caps and a danger meter on the form | Medium to high: logic bugs, time spent per tick | Low for blocks, medium for scripts (which stay off by default per recipe) |
| Fits the project | Matches what the admin page already is: editors with ranges | Matches perks: the editor and the engine exist | Both, in the order cheap first |

**Recommendation: (c), shipped as (a) first.** Blocks cover most of what the owner is likely to want (the 6 examples below), are safe by
construction, and are the smallest thing that is useful. A script hook is added only when a recipe the owner wants cannot be said with
blocks, so it is built on a proven runner, not before.

### A recipe

One recipe is one row (`custom_events`, below) whose body is a JSON document with a `version`. Shape, in plain words:

| Part | What the admin chooses |
| --- | --- |
| **Look** | name (en, pt optional), icon (from the game's icon set), colour (a named palette or a hex), sounds (from the sounds that exist), a banner text with fixed placeholders, an optional screen tint |
| **When** | `minIntervalSeconds` to `maxIntervalSeconds`, `minPlayers`, `durationSeconds`, `warningSeconds` (shown on the map and in the banner before anything happens), an optional date window ([section 5](#5-scheduled-and-limited-time-events)) |
| **Where** | `whole map`; `circle` at a random spot (radius); `around a random snake` (taken at the start, then fixed); `moving circle` (from a random spot to another over the duration) |
| **What happens** | A list of **effects**, at most 6, each with its own `from` and `to` second inside the event |
| **What it gives** | Catalog rewards (ids from the reward catalog, the same picker as the vault), `rewardMass`, `foodsCredit`, who gets it (see blocks) |
| **Stats** | Optional names of counters it feeds ([section 7](#7-achievements-and-stats)) |

### The blocks (effects)

Each block is a thin adapter over code that already exists, so it follows the same rules and the same tests. None has a "damage"
number of its own.

| Block | What it does | Reuses | Fields (all ranged) |
| --- | --- | --- | --- |
| **Marked strikes** | Strikes marked on the map, falling after a warning, inside the area | `WorldEventRules.Step`, `GameStateService.StrikeArea` | count, radius, warning, aimed share, look (lightning / meteor / custom colour), `headsToo` (off by default: body only) |
| **Mines** | Mines laid inside the area, armed after a delay | mine field | count, blast radius, trigger radius, arm time |
| **Food rain** | Food falls inside the area, ordinary or rich | `GenerateFood` | per second, value factor (rich), colour |
| **Free boost / free shots** | Boosting (or shooting) costs no mass for snakes inside the area | sugar rush (`BoostRules.Step(free: true)`), the `freeShots` effect | which |
| **Paying area** | A snake whose head is **outside** (or **inside**) loses a little mass each interval | zone (`ApplyZoneDamage`) | pays when inside / outside, mass per payment, interval |
| **Area effect** | Every snake **inside** the area has a perk or power-up effect while it is inside | power-ups (`PowerUpRules`), refreshed a few times a second with a short life, so leaving ends it | the effect (the catalog of [power-ups](PERKS.md#power-ups) plus the ones added below), amount |
| **Target** | A square with hit points that snakes shoot; the last shot wins, the damage shares a pot | vault and turret (`ResolveVaultHits`, `VaultPot`, `FireTurret`) | size, hit points, lifetime, arms and fire interval (0 arms: it sits quiet), shot speed, pot mass |
| **Mark on a snake** | One snake is marked wanted; killing it pays | bounty | who is picked (random / biggest / most kills), reward mass, foods credit |
| **Hold the area** | The one snake alone inside the circle is paid mass each second; nobody is paid while two or more are inside | new (small) | mass per second, an end bonus |

Two things the blocks need that do not exist yet, both small and server-side: a power-up effect `ShotRange` (a factor on the shot range
that `ShotRangeRules` computes), and **mass minted by an event** (the hold block, the pot) going through one counted path so it can be
capped ([section 2](#2-safety-and-fairness-limits)).

### Six events an admin could make with (c)

| Event | Recipe |
| --- | --- |
| **Gold rush** | Circle r 400, 40 s, warning 5 s. Food rain: 12 a second, rich (value x4), inside. Marked strikes: 8 lightning inside the same circle, `headsToo` off. Gives nothing else: the food is the prize |
| **King of the hill** | Circle r 200, 90 s. Hold the area: +2 mass a second to the snake alone inside, end bonus 40 to whoever held it longest. The circle is shown as a gold ring |
| **Blackout** | Whole map, 45 s. Area effect: `ShotRange` x0.5 for every snake; screen tint dark at 40%. Warning 5 s ("Lights out in 5s") |
| **A second boss: the crystal golem** | Whole map, a Target of size 90, 120 hit points, 8 arms firing slow volleys every 1.6 s, lifetime 120 s, pot 300 mass, reward `life`. Needs 4 players. Same engine as the turret, other numbers and look |
| **Bounty on the leader** | Mark on a snake, picked as the biggest, 60 s, reward mass 250 and the catalog reward `power-up-armor`. Needs 4 players |
| **Healing spring** | Moving circle r 150 that drifts across the map for 60 s. Area effect: Regeneration 20 for snakes inside. A second circle is not needed: it is a reward for reading the compass |

A seventh, to show blocks combine: **bait and blast**: Mines (10, inside a circle) plus Food rain (rich, same circle). The food draws
snakes onto the mines.

### Two events it could **not** make

| Event | Why not | What it would take |
| --- | --- | --- |
| **A black hole** that pulls every head toward a point | Pulling heads is a new movement rule in the server loop, with a new swirl to draw | A new block on the server and a new drawing: a programmer |
| **Capture the flag / team race with checkpoints** | Needs teams, per-player progress, flags that move with a snake and a new HUD | A new game mode, not an event |

A boss that **chases** snakes is also out: targets sit still in v1 (they may orbit or drift later as a block option).
Scripts (b) would not change any of these: they need new server rules or new client drawings, not new logic.

---

## 2. Safety and fairness limits

Rule one: **a recipe cannot write a damage number.** Mass is lost only through the code that strikes, mines, zones and shots already use,
so the damage rules of [GAME_DESIGN.md](GAME_DESIGN.md) (sections 3 and 4) are the ceiling of every custom event.

| Limit | Value | Why / how it is held |
| --- | --- | --- |
| Hit on the head | Never more than what a shot of a new snake takes (25%, at least 10, at most 60%, [WORLD_EVENTS.md](WORLD_EVENTS.md#what-a-storm-does)); **off by default** (`headsToo` false) | Strikes call `StrikeArea`, which holds that rule. A recipe with heads on shows a "dangerous" flag and needs a second confirm on save |
| A block that kills | Mines never kill; the paying area never kills in the same payment (it kills the next one, as the zone does); strikes on the body never kill | Same as the built-ins |
| One-hit above the rules | Impossible by construction: there is no field for it | No damage number in the recipe |
| Strike radius, mine blast | At most 300 (the built-ins accept 1000) | Save check |
| Paying area | At most 8 mass a payment, at most one payment a second | Save check (zone accepts more) |
| Marks and strikes alive | Shared with the built-ins: **40 strikes, 40 mines per room** (`WorldEventRules.MaxActiveStrikes`, `MaxActiveMines`); a recipe adds at most 40 strikes and 30 mines of its own | Over the cap, the extra is dropped, never shown |
| Food | At most 15 a second, at most 300 per event, room total never above 1.5 x the room's normal food count | The fruit shower today ignores the food limit; custom events do not |
| Targets and marks | At most 2 targets, 3 marks per event; hit points at most 2000 | Save check |
| Objects per recipe | At most 6 effects | Save check |
| Duration | 5 seconds to 10 minutes | Save check |
| How often | `minIntervalSeconds` at least 60 | Save check |
| At once | At most 2 custom events running in a room, and a quiet gap of 30 s after any custom event ends | One check in the runner. Built-ins are not blocked by it (they keep their own schedules) |
| Mass an event may make | Pot, hold pay and reward mass together at most 500 per event, 5000 per room per hour (both are settings the owner can raise) | One counted path for "mass an event created"; over the cap the event pays nothing more |
| Rewards | Only ids of the reward catalog; one per snake per event; none to a snake that died during the event | Save check, runtime check |
| Small rooms | An event whose area does not fit is not started there, as today ([WORLD_EVENTS.md](WORLD_EVENTS.md#events-in-a-small-room), `RoomSizeRules.Holds`) | Reuses the rule |
| Invulnerable and new snakes | Not touched, as today (protection of the first 3 seconds, the invulnerable effect) | Same code path |

### Script limits (step 5, scripts)

The same as perk scripts today ([PERK_SCRIPTS.md](PERK_SCRIPTS.md), `PerkScript`): Jint, strict mode, no .NET, no files, no network;
5 ms a call, 5000 statements, 2 MB, recursion 32, source at most 20 000 characters, state at most 2000 characters of JSON, **3 failures in
a row switch the script off** until the config is saved again; checked on save by compiling and running it once with a sample.

On top, because an event hook acts on the world:

- A hook **returns requests**, it does not act: `{ strike: {x,y,r} }`, `{ food: {x,y,value} }`, `{ mark: "s1" }`, `{ pay: {to: "s1", mass: 2} }`. Each request goes through the same capped code as the block, so a script can never exceed a block's caps.
- At most 20 requests per call; hooks run at most twice a second (`onTick`); `onEnter` and `onLeave` at most 20 calls a tick.
- Snakes are handed to a script as plain numbers and text (name, length, mass, kills, `ageMs`) and an opaque handle. **No flag that says what kind of player it is** (there is none in `ScriptSnake` today and none is added).

### When an event or script fails: the room goes on

- Every recipe runs inside its own `try`. An exception, or going over a budget of **1 ms a tick** for 30 ticks in a row, **ends that event**, clears everything it put in the room (the same `Clear` the built-ins use), and logs it.
- Three failures in a row (counting across rooms on one server) switch that recipe off on that server **until the config revision changes**. The manager shows "switched off by the server: reason" in the list.
- A failed event gives no reward and counts for no stat.
- The game loop, the other events and the snakes never see the exception.

### Validation when the config is saved

Refused with the reason, nothing changes (like today's save). Checks:

1. Schema and ranges of every field, `version` known, id `[a-z0-9-]{2,40}`, not a built-in id.
2. Every reference exists: reward ids, perk ids, icon, colour, sounds, power-up effect.
3. **Cost estimate** (below): objects, snapshot bytes and a **danger score** (mass that can be lost in the worst second, summed over blocks) under the caps.
4. `headsToo` or a minted-mass total over the soft cap needs the explicit confirm.
5. Scripts compile and run once with a sample, like perks.
6. Optional but cheap, from step 6: a **dry run**: the server runs the recipe for 60 simulated seconds in a headless room (the game state already works without a network) and fails the save on an exception or a budget overrun.

---

## 3. How the client learns about an event it has never seen

A new event must not need a new client build. So the wire says *what to draw* in generic shapes and the **look** (name, icon, colour,
text) travels once, not every snapshot.

### Two messages

**1. `EventBegin`, once** (SignalR to everyone in the room when the event begins; to a late joiner at join, for the events going on):

```jsonc
{ "i": 7,                              // instance id, small, unique in the room for now
  "n": { "en": "Gold rush", "pt": "Corrida do ouro" },   // plain text: rendered as text, never as markup
  "ic": "game-icons:two-coins",         // from the icon set the client ships
  "col": "#ffd23f",                     // validated hex
  "snd": "warning",                     // a sound id the client has (SOUND.md)
  "tx": "{n}: gold falls on the circle, {s}s",  // placeholders: {n} name, {s} seconds, {d} distance, {hp} percent, {who} a name
  "tint": { "c": "#000000", "a": 0.4 }, // optional screen tint while on
  "cmp": true }                          // draw the compass arrow to its area or target
```

The client keeps it by `i` until `EventEnd` (`{ i }`). The text and the icon are chosen by the admin from sets the client already has,
so nothing here is code.

**2. `ev` in the snapshot, every tick, small:**

```jsonc
"ev": [ { "i": 7,
          "p": 1,                       // phase: 0 warning, 1 on
          "t": 38400,                   // ms left
          "a": { "x": 2400, "y": 1500, "r": 400 },        // the area, when it has one (moves when it moves)
          "tg": [ { "x": 900, "y": 700, "s": 90, "hp": 80, "m": 120 } ],   // targets: spot, size, hit points, most
          "mk": ["<guid>"],              // marked snakes (the guids are already in `snakes`)
          "h": "<guid>" } ]              // the holder, for a hold block
```

Strikes and mines stay in their existing arrays (`strikes`, `mines`); each gets an optional `e` with the event instance so the client
picks its colour (a lightning mark in gold). Food falls in the ordinary `foods` (the foods message already sends only changes). Snakes
inside an area-effect area already carry `pu` (power-ups), so their HUD shows it.

### The generic pieces the client needs, once

Each of these is built **once** and then serves every recipe:

| Piece | Where it lives today | What is new |
| --- | --- | --- |
| A banner for any event: icon, name text with placeholders, countdown, optional compass arrow | `TimedEventHint.vue` (a countdown banner with two fixed kinds), `StrikeHint.vue`, `BossHint.vue`, `VaultHint.vue`, each with its own words | One `EventHint.vue` driven by `EventBegin` and `ev` |
| An area: dashed rim, tint, ring, moving | `render/zone.ts` (one circle, fixed colours) | A general circle with a colour from the look, up to 2 at once |
| Targets: a square with a hit-point bar | `render/boss.ts`, `render/vault.ts` (sprites and bar for the turret and the safe) | A list of targets; the sprite chosen from the sprites the client ships (a safe, a turret, a crystal and a few more, **added once**) |
| Marks on a snake: a ring or crown in the colour | `render/bounty.ts` (the crown of the wanted snake) | The same, with a colour and a number of marks |
| Strike and mine looks | `render/strikes.ts`, `render/mines.ts` | A colour from `e` |
| Screen tint and the "inside the area" glow | the red edge glow of `ZoneHint.vue` | One overlay with a colour and alpha |
| Text, sounds, icons | `getText`, the sound ids of [SOUND.md](SOUND.md), `GameIcon.vue` and the icon list the admin already picks from | Nothing; pick from them |

The perf meter ([PERFORMANCE.md](PERFORMANCE.md)) and `perfMode` apply: on a slow device the generic area drops its fill and keeps the
rim, the tint drops, marks stay.

### What stays impossible without a client change

- **A new kind of drawing**: a rotating laser beam, terrain or walls (the maze has its own drawing from a seed), a swirl, particles of a new look.
- **A new sound file or new sprite art** (the admin picks from the sprites and sounds that exist).
- **A new HUD widget** (a timer bar, a scoreboard for the event, a mini-map layer). The banner and its text are all an event has.
- **A different control** (inverted steering, a second button).
- **A new snapshot field** for a mechanic that has no generic shape: the server needs the field, the client needs to read it.

An old client that receives an `EventBegin` it does not know simply ignores it and `ev`; the event still happens, the player just sees
no banner. So a client build can lag the server safely.

---

## 4. The admin page

### Where it lives

A new tab **Events** next to the existing admin tabs. The **Gameplay** tab keeps the World events form for the built-ins, unchanged.

| Part | What it does |
| --- | --- |
| **List** | Every event: the built-ins first (read-only here, a button "Open in Gameplay"), then the custom ones. Each custom row shows the icon, name, status chip (**Off / Trial / Live**), next window, last run, "switched off by the server" if so |
| **Editor** | A form in sections (Look, When, Where, What happens with an "Add block" menu, What it gives, Stats, Window), the same editor style as the Gameplay forms (`GameplayEditor.vue`, ranges on each field, a reason on a refused save). A **cost panel** at the side shows objects, snapshot bytes, danger score against the caps, live as fields change |
| **Check** | Asks the server whether the recipe would be accepted (as "Check script" does for perks) and shows the reasons |
| **Copy from a built-in** | Starts a recipe approximating a built-in (fruit shower, sugar rush, bounty, mines, lightning, meteors, vault, turret, zone). It is an approximation, not a clone ("plays like", not "is"); it exists to teach the blocks |
| **Duplicate**, **Remove** | Duplicate a recipe. Remove asks to confirm; a recipe that an achievement's stat points at is **switched off, not removed** (like an unlocked achievement today) |
| **Script** (step 5) | The same CodeMirror box as `ScriptEditor.vue`, with hooks and templates |

### Off, Trial, Live

| Status | Meaning |
| --- | --- |
| **Off** | Saved, never runs (a draft) |
| **Trial** | Runs **only in rooms where an admin switched it on** (`event:<id>` = on in **Configure**), never by default, and is not offered to hosts of private rooms |
| **Live** | Runs by its schedule in every room that does not switch it off, and is offered to hosts of private rooms as an event they can toggle |

How to try one: save as **Trial**; open the rooms list, **Configure** a private room (or make one with the admin's own host flow); switch
the event **On**; press **Start now** (the call that starts built-in events, `POST /admin/rooms/{id}/events/{kind}`, with the kind
`custom:<id>`, answers 204, 409 "not now", 404). Play it, change the recipe, repeat. Then set **Live**. Going Live is a deliberate second
step and, recommended, **owner only** ([decided](#10-decided)).

Per room, the existing switches work: private-room hosts and admins already choose events as `event:<id>` toggles (`GET
/gameplay/toggles` lists them), so the toggles list gains the **Live** custom events with no change to the dialog. In v1 a custom event is
only **On or Off** in a room; the calm/wild strength of the built-in storms is not offered. The host path holds this: `POST /rooms` keeps an
`event:<id>` set to on only for a built-in event or a **Live** custom event (what `GET /gameplay/toggles` offers) and drops every other one, and
every `rule:<id>` set to on (`RoomCreationService`); an `off` is always kept. Only **Configure** (`RoomAdminService`) switches a Trial one on.

### Do the built-ins stay hard-coded?

**Recommendation: yes, for now. Offer "Copy as recipe", do not migrate.**

| | Keep hard-coded (recommended) | Become the first recipes |
| --- | --- | --- |
| Gain | Nothing at risk: ten events with tests, presets (calm/wild), stats, bot behaviour, achievements | One engine; the built-ins become examples that can be edited |
| Cost | Two engines for a while, but the blocks call the same functions, so rules are not duplicated | **Large**: the runners, ten tables (`world_event_*`), the editor form, the per-room presets, the client hints and the bot goals all key on today's shapes. A recipe would have to reproduce each built-in exactly (same seeds, same timing), proven by tests |
| Risk | Low | High: any difference is a balance change on the live game |

Revisit once the blocks have run live for a while, and migrate one event at a time **only** when it would otherwise need a code change
(the vault, a target, is the natural first). A migration would write the old row as a recipe in the same transaction and keep the old
columns until the next release, the pattern of the `Vault` migration.

---

## 5. Scheduled and limited-time events

The second reading: a weekend event, a seasonal one. It reuses the **same recipes**; it adds a window around them.

### What is added to a recipe

| Field | Meaning |
| --- | --- |
| `startsAt`, `endsAt` | UTC instants. Before the start and after the end the event does not begin. An event already running when `endsAt` passes finishes (or, with `stopAtEnd`, ends at once) |
| `daysOfWeek` | A set of days (a weekend: Saturday and Sunday) |
| `timeFrom`, `timeTo` | A daily window (for example 18:00 to 22:00) in a named time zone (default UTC) |
| `intervalScale` | Optional: inside the window, events come this many times as often (a "double rush weekend"); within the caps of [section 2](#2-safety-and-fairness-limits) |
| `banner` | One line, en and pt, for the lobby |

A window is just one more condition in the schedule step: `EventSchedule.Step` already decides when an event begins from `NextAt`,
`MinPlayers` and the clock; the recipe runner asks `window.IsOpen(now)` first. Evaluated on the **game server's UTC clock**; a few
seconds of clock difference between servers does not matter for a window of hours.

### Lobby banner

- The manager gets `GET /events/active` (no auth, read only, like `GET /rooms/summary`): the **Live** custom events whose window is open or opens within 7 days: `{ id, name, icon, colour, banner, startsAt, endsAt }`. **Trial and Off events never appear**, no id of a room, no config.
- The lobby home screen (`components/lobby/OpenRooms.vue` region) shows one banner line with the icon, the text and "ends in 2d 4h" or "starts Saturday 18:00". Text is rendered as text.

### Rewards and badges only while it runs

- A recipe gives its catalog rewards as usual; the window decides whether it runs at all.
- **A badge or achievement that exists only for the window:** achievements are rows ([ACHIEVEMENTS.md](ACHIEVEMENTS.md#managing-the-achievements-admin-page)); add two optional columns `available_from` and `available_until`. An unlock is only recorded inside the window; what was earned stays for good afterwards (a seasonal badge). The editor offers "Create an achievement for this event" which fills the stat key ([section 7](#7-achievements-and-stats)).
- Never retroactive: a stat reported after the window does not unlock a windowed achievement.

### Which parts are shared with the main design

All of them but the five rows above, the endpoint and the two achievement columns.

---

## 6. Storage

In the manager's database ([DATABASE.md](DATABASE.md)). Ready as a migration, **not applied** until the owner runs it, like the
earlier ones. Suggested name: `CustomEvents`.

| Table / column | What |
| --- | --- |
| `custom_events` (new) | `id` text pk (2 to 40), `name_en`, `name_pt` null, `status` (0 off, 1 trial, 2 live), `icon`, `colour`, `sound`, `tint_colour` null, `tint_alpha` null, `banner_en`, `banner_pt` null, `text_en`, `text_pt` null, **`definition` jsonb** (the timing, area, effects), `definition_version` int, `script` text null (step 5), `danger` int and `cost_bytes` int (computed on save, shown in the list), `stat_key_wins` text null, `stat_key_plays` text null, `starts_at` timestamptz null, `ends_at` timestamptz null, `days_of_week` int null (a bitmask), `time_from` time null, `time_to` time null, `time_zone` text null, `stop_at_end` bool, `interval_scale` real null, `copied_from` text null, `sort_order` int, `created_at`, `updated_at` |
| `world_event_rewards` (existing) | Rewards of an event, in order, with `event = 'custom:<id>'`. No schema change: the table has no foreign key to the event on purpose, and `rewards` is already a foreign key. Hold the id format so a custom id never equals a built-in key |
| `achievements.available_from`, `available_until` (new columns) | The window of a seasonal achievement ([section 5](#5-scheduled-and-limited-time-events)) |
| `stat_values` (existing) | The custom counters, as rows with the new keys; the key column is text, so no schema change |

Why one jsonb column and not wide columns per block (the style of the `world_event_*` tables): the recipe is a **variable list** of
blocks, and a new block must not need a migration. Validation lives in code, the `definition_version` lets old rows be read after the
shape grows, and the manager reads and writes it with the Npgsql jsonb mapping (EF Core).

### How game servers get the change

Nothing new to build. `GameplayConfig` gets a `CustomEvents` list; `GameplayConfigMapper` writes and reads the rows; a save replaces the
rows in the same transaction and gives `gameplay_settings.revision` a new value; game servers apply a revision they have not seen (the
manager looks every 5 s, [DATABASE.md](DATABASE.md#gameplay-config-what-the-admin-page-edits)). `GameplayApplier` puts the recipes on the
running rules; the runner compiles scripts at that moment (like `PerkRules.CompileScripts`). A status change, an edit and a window change
all travel the same way, within seconds, with no restart. A recipe removed while running is cleared by the runner at the next frame.

**Compatibility.** A manager that does not know the table leaves it alone and keeps working; its saves do not touch it (a save of the
old manager empties only the tables it knows). A game server of an older build reads a config with `customEvents` it does not know and
ignores the field. Order of deploy: migration, manager, then game servers. Rooms are in memory, so the room toggles `event:<id>` need no
storage.

---

## 7. Achievements and stats

Yes, without code, in three small pieces.

1. **Two generic counters, built in:** `customEventWins` (the snake won the event: opened the target, killed the mark, held the area at the end, took a reward the event gave) and `customEventsPlayed` (it was alive in the room when the event ended).
2. **Per-event keys, optional:** a recipe may name `stat_key_wins` and `stat_key_plays`, such as `event-goldrush-wins`. They are ordinary counters in `stat_values` (the key is text). The game server adds them to the life report the way it adds `bounties` and `zonesSurvived` now (`LifeStats` gets a small dictionary of event counters; at most 20 keys a life). The manager ignores a key it does not know already ([ACHIEVEMENTS.md](ACHIEVEMENTS.md#stats-statkeys)), so a game server newer than the manager is safe.
3. **Achievements point at any stat**, and are rows an admin edits. The achievements editor must offer the custom keys in its stat list, not only the built-in list. A system limit of 50 custom keys protects `stat_values`.

So the owner makes "Gold Digger: win 10 gold rushes" by creating the event, naming its stat, and adding an achievement with that stat and
threshold 10, all on the admin page. Combined with a window ([section 5](#5-scheduled-and-limited-time-events)) it is a seasonal badge.

**Counted only for accounts.** Stats are for people with accounts; snakes that play without one, bot snakes included, are not counted
(see [BOTS.md](BOTS.md#what-they-do-not-count-for)), so the new counters follow the same path as `bounties` and add no new rule.

---

## 8. Cost

There are no measurements of custom events (none exist). These are estimates from the real formats and the numbers in
[PERFORMANCE.md](PERFORMANCE.md) and [ROOMS.md](ROOMS.md); step 1 includes measuring them with the existing frame meter before step 2
begins.

Numbers behind them: the game loop ticks at 60 Hz (`TickRateService`), snapshots go out about 30 times a second per player, JSON over
SignalR. A strike mark is `{x,y,r,k,t}` and a mine `{x,y,r,t}`: 30 to 45 bytes each.

### Server time per tick (one room, 30 snakes)

| Work | Per tick | Notes |
| --- | --- | --- |
| Schedule step of a recipe | well under 10 microseconds | a few comparisons |
| Area test (a snake's head inside a circle) | about 30 distance checks, a few microseconds | area effects and paying areas run **4 times a second**, not every tick |
| A strike falling | 30 snakes x up to 192 segments of distance checks, tens of microseconds, once per strike | at most 40 marked at once (existing cap) |
| Food rain, 12 a second | 12 `GenerateFood` calls a second, tiny | goes out as changes in the foods message, not in each snapshot |
| Target hit tests | the shots in flight against 1 or 2 squares | the vault does it today |
| Script hook (step 5) | up to 5 ms worst case a call; normally under 0.3 ms | at most 2 calls a second per recipe; worst case about 1% of one core per room |

A typical custom event adds **well under 0.1 ms to a tick** (a tick is 16.7 ms), nothing the built-ins do not already cost. The runner
budget of 1 ms a tick ([section 2](#2-safety-and-fairness-limits)) guards the rest.

### Bytes per snapshot

| Event | Naive (as the built-ins send) | Recommended |
| --- | --- | --- |
| Gold rush: header `ev` 60 B + 8 strikes alive about 320 B | about 380 B | about 100 B: strikes and the area **cut to the viewer's screen** (`SnapshotBuilder.ForViewer` and `ViewArea` already cut snakes and shots; marks outside the view are left out), the countdown `t` sent only when it changes by a second |
| Hill: `ev` with one area and a holder | about 80 B | about 40 B |
| Boss: one target and 8 arms of shots (shots already in `shots`) | about 70 B | about 70 B |
| Healing spring: moving area | about 50 B | about 40 B |

At 30 snapshots a second and 30 players, 100 B is 3 KB/s per viewer, 90 KB/s per room. Caps: at most 2 custom events at once, 40 + 30
marks, so the worst case is about 1.5 KB a snapshot, 45 KB/s per viewer: the same order as a built-in storm plus a zone. The look
(`EventBegin`) is sent once, 200 to 300 B.

### Phones

At most 2 areas, 70 marks and 2 targets drawn; a circle is one arc; the tint is one rectangle. The costly case is many strikes, which the
40 cap and the existing `perfMode` handle. No new per-frame allocation is needed: marks are read from the snapshot arrays as the strikes
are today (`StrikeTracker`). Check with `?perf` (F3): `draw avg` under 8 ms with a gold rush on.

### Limits that keep any recipe cheap

The caps of [section 2](#2-safety-and-fairness-limits) are the limits: 6 effects, 40 strikes, 30 mines, 15 food a second, 2 targets, 2 at
once, 1 ms a tick, area and effect checks 4 times a second, the cost panel on the admin page shows the number before saving.

---

## 9. Build plan

Each step ends in something usable and can be shipped alone.

| # | Step | What the owner can do after | Size | Touches |
| --- | --- | --- | --- | --- |
| 1 | **Recipes, three blocks (marked strikes, food rain, area effect), no scripts.** `CustomEventDefinition`, `RecipeEventRunner` on `ScheduledEventRunner`/`EventSchedule`, the caps, `GameplayConfig.CustomEvents` + mapper + migration `CustomEvents` (not applied), save validation, **Off / Trial / Live**, room toggles, **Start now**, `EventBegin`/`ev` messages, `EventHint.vue` + generic area + tint, the admin **Events** tab (list, form, Check, cost panel), bots read custom strikes as strikes. Measure the cost | Make a gold rush or a healing spring on the admin page, try it in a private room, put it Live | **Large** (the foundation) | Domain.Game (runner, rules), Library.Commons.Game.Server (events), Game.Server (applier, snapshot, hub), Manager.Api (entities, mapper, migration, admin endpoint), Ui (admin Events tab, `EventHint`, render) |
| 2 | **Windows and stats.** Date window, days of week, daily window, `GET /events/active`, lobby banner, the two generic counters and per-event keys, achievements with custom keys, `available_from/until` | Weekend and seasonal events, a badge only while it runs | **Medium** | Domain (window gate), Manager (endpoint, achievements, stat keys), Ui (lobby banner, achievements editor) |
| 3 | **More blocks:** mines, free boost / free shots, paying area (inside or outside), the `ShotRange` effect, the minted-mass counter and its caps | Blackout, bait and blast, a custom zone | **Medium** | Domain (blocks, `ShotRangeRules`, mass counter), Ui (editor sections) |
| 4 | **Targets, marks, hold the area, rewards**, with the bot objectives: a target is an objective like the vault and turret, a mark is like the bounty, a held area is a goal. Copy-from-a-built-in | A second boss, king of the hill, bounty on the leader | **Large** | Domain (targets generalizing `ResolveVaultHits`/`ResolveBossHits`, `IGameState` list of events), `BotBrain`/`BotGoals`, Ui (target sprites, marks) |
| 5 | **Scripts:** hooks `onStart`, `onTick`, `onEnter`, `onLeave`, `onEnd` returning capped requests, on the perk-script engine, off by default per recipe | Rules that react to what snakes do | **Large** | Domain.Scripting (host, limits), Manager (check endpoint), Ui (`ScriptEditor` for events, templates) |
| 6 | **Polish:** the dry-run simulator on save, per-event history (how often it ran, how many played), optional migration of one built-in (the vault) to a recipe | Fewer bad recipes; know what is worth keeping | **Medium** | Game.Server (headless dry run), Manager (stats), Ui |

---

## 10. Decided

The owner accepted every recommendation of the open questions (December 2026):

1. **Who makes and who puts Live.** Any admin makes and tries events (Off and Trial). **Only the owner** sets one Live or changes a Live one.
   [ROLES.md](ROLES.md) has two roles, `user` and `admin`, and no owner role; "the owner" is mapped to **a request that carries an admin
   key** (`X-Admin-Key`, `AuthConfiguration:AdminApiKeys`), the key the owner holds and the admin page can send. A signed-in admin without
   the key may still take an event off Live (Live to Trial or Off), never the other way.
2. **Mass from nothing.** Yes, within the caps: 500 mass an event, 5000 a room an hour, both settings the owner can raise.
3. **Built-in events.** Stay hard-coded. "Copy as recipe" comes in a later step.
4. **Scripts.** A later step (step 5), off by default per recipe.
5. **Languages.** English required, Portuguese optional (falls back to English).
6. **Lobby.** Scheduled (windowed) events show on the lobby for everyone, Trial and Off never; a later step (step 2).

## 11. Risks

| Risk | Why it matters | What lowers it |
| --- | --- | --- |
| **Balance.** A recipe that pays too well or hurts too much changes the economy | Mass is the life of a snake and the score ([GAME_DESIGN.md](GAME_DESIGN.md)) | No damage field; the danger score and mass cap; Trial before Live; per-event history (step 6) to see abnormal pay |
| **A misconfigured event on the live site** | An admin typo hits every room at once | Off / Trial / Live; Live is a second deliberate step, owner only; the runner kills a failing event and switches the recipe off; "Stop now" on the list ends a running one in all rooms and sets it Off |
| **Mass inflation** | A pay block with a long duration | The minted-mass counter and its caps; the list shows total minted per event |
| **Griefing in a private room** | A host would enable a harsh Live event | Hosts only see Live events, and Live ones passed the danger cap; a host can switch any off |
| **Performance on phones** | Too many marks or areas | 2 areas, 70 marks, 2 targets at most; `perfMode`; the view cut on marks |
| **Client lag behind the server** | A new event on an old cached client | The wire is ignored by old clients; the event still plays, only the banner is missing |
| **Text injection** | An event name or banner is data from an admin, shown to every player | Rendered as text only, length limits, a fixed set of placeholders, no markup |
| **Stat key sprawl** | Every event adds keys | Limit 50 custom keys; keys are not removed, only the events switched off |
| **Clock** | Windows depend on game-server clocks | Seconds of skew do not matter for windows of hours; a window is checked at the start of an event only |
| **Hiding what a player cannot see** | Trial event names could leak | `EventBegin` is sent in the room when the event begins, not in a public catalog; Trial events are not in the toggle list for hosts or the lobby |

### What a snake that is a bot needs to know (and must not reveal)

Bot snakes pass for people everywhere a browser looks ([BOTS.md](BOTS.md), the memory note of the project), so a custom event must make
them neither smarter nor visibly different than they are with a built-in event.

- **Bots read only what a person sees.** `BotBrain` already limits itself to what is on a player's screen ([BOTS.md](BOTS.md#how-a-bot-decides)). A custom event has to expose to it **exactly the generic shapes the snapshot carries**: strikes and mines (already avoided, within 460), a paying area (like the zone: stay inside, or out, by its `pays` side), a target (an objective like the vault and the turret, with the same score threshold), a mark (like the bounty: hunt weight), a held area (a goal: go in when alone, keep out when contested), an area effect (go in if it helps). `BotGoals` today names the zone, the vault and the turret; step 4 generalizes each to "an area that pays", "a target" and "a mark".
- **Same reaction delay.** A warning shown to a person at `t` is known to a bot at the same time, acted on a reaction time later, as for lightning.
- **No knowledge of the recipe.** A bot never reads names, texts, the recipe, the danger score or the timing of the next event; only what is in the snapshot.
- **Never a tell.** Do not add a condition "only with at least N people" that counts people apart from snakes: `minPlayers` counts what `gameState.Players.Count` counts for the built-ins, so a room of one person and bots behaves as a room of snakes. A recipe field "people only" is **not offered**, because an event that begins only when a person is in the room would show a pattern a player could use to tell a bot from a person. Scripts get no flag for it either (`ScriptSnake` has none).
- **Bots are paid in the game, not in the account.** They can win a pot or a hold payment in the room like any snake (and the mass counts toward the event's cap); the stats and achievements of [section 7](#7-achievements-and-stats) are for accounts only, as today. A banner text never says anything about them, and an event cannot list or name its players.
- **Open bots of a private room** (`BOT_` names, [BOTS.md](BOTS.md#bots-a-host-asks-for)) play openly and follow the same rules.
