# Perks and the prize

## Perks

A snake earns perks by eating. Each perk unlocks once the snake has eaten a number of foods in its life and is lost when it dies. Everything is set in the game server's `PerkConfiguration` section (`Configurations/appsettings.json`, or env vars such as `PerkConfiguration__Enabled=false`).

| Field | Meaning |
| --- | --- |
| `Enabled` | Turn all perks off with `false`. |
| `ShotSpreadDegrees` | Angle between neighbouring shots of a volley (default 3, must be in (0, 90)). The shots of a volley leave **side by side**, a shot apart, and only lean this much away from each other: with an odd number the middle one flies from the head straight along the aim, so a volley goes where it is aimed. A shot that would start past an edge of the room starts on the other side. |
| `BurstIntervalMilliseconds` | Time between the shots of a burst (default 80). |
| `ExtraLifeKeepShare` | Share (0..1) of its mass a snake keeps when an extra life saves it (default 0.5). |
| `ExtraLifeProtectSeconds` | Seconds a saved snake cannot be hurt (default 3, 0 to 60). |
| `Perks` | The list of perks. Left empty, the built-in set is used. |

Each perk has `Id`, `Name`, `FoodsRequired` (at least 1), `Effect` and `Amount` (or a list of `Effects`, each with its `Amount` and, for event resistance, a `Target`), and for a cooldown ability `CooldownSeconds` and `DurationSeconds`:

| Effect | What `Amount` does |
| --- | --- |
| `ExtraShots` | Shots added to every volley. Each shot of the volley costs mass: 1, or 0.5% of the snake's mass if that is more ([GAME_DESIGN.md](GAME_DESIGN.md), section 2); a snake fires only the shots it can pay for. |
| `BoostSpeed` | Added to the boost speed factor (default 1.8). |
| `FasterReload` | Share (0..1) taken off the shot cooldown. The cooldown never drops below a fifth. |
| `EfficientBoost` | Share (0..1) more time boosting for each mass spent. A mass lasting longer, the food a boost leaves behind the tail ([GAME_DESIGN.md](GAME_DESIGN.md), section 2) is sparser too. |
| `BurstShot` | Shots fired one after the other each time you shoot, `BurstIntervalMilliseconds` apart. Each volley of the burst costs what a volley costs, at the mass the snake has when it fires; the burst ends when the snake cannot pay for one shot. |
| `ShotSpeed` | Added to the shot speed factor (0.5 makes shots half as fast again). |
| `AutoFire` | Holding the shoot control keeps shooting. |
| `PiercingShot` | Shots pass through snakes and hit each body once. |
| `Armor` | Share (0..1) less mass lost to a shot, on the body and on the head alike. A snake's mass is its life ([GAME_DESIGN.md](GAME_DESIGN.md), section 3). Never below a fifth of what the shot takes. |
| `Regeneration` | Points of regeneration: each gives 0.05 mass a second (3 a minute), the parts adding up until they make a whole one. Far less than eating: the built-in 3 points give 9 a minute. |
| `Magnet` | World units around the head from which food is pulled in. The prize is never pulled. |
| `Precision` | Share (0..1) taken off the angle between the shots of a volley (`ShotSpreadDegrees`), so they fly closer together. Several precisions multiply; the fan never closes below a tenth. |
| `ExtraLife` | Lives (a whole number, at most 5): see [Extra lives](#extra-lives). |
| `EventResistance` | Share (0..1) less mass lost to lightning, meteors, mines and the zone. The entry's `target` (`lightning`, `meteors`, `mines` or `zone`) limits it to one event; empty is all. See [Event resistance](#event-resistance). |
| `Plunder` | Share (0..1) of the mass of a snake you kill that you take at once, on top of the food it drops. The snake that kills it by shooting or by being run into both count. |
| `ShieldBurst` | A **cooldown ability**: for the perk's `DurationSeconds` nothing can hurt the snake. `Amount` only needs to be above 0. |
| `Dash` | A cooldown ability: for the duration the snake is `Amount` faster (1 is twice as fast), without spending mass. |
| `HealPulse` | A cooldown ability: gives mass at once, what a hit on the body by a snake of its own size takes for every 40 points of `Amount` (the built-in 60: one and a half such hits, at least 5 mass, 24 to a snake of 200). Instant, so it needs no duration. |
| `VacuumBurst` | A cooldown ability: for the duration food within `Amount` world units is pulled to the head (like a magnet, but only while it is on). |

Perks of the same effect add up. The snake's earned perk ids are sent in the snapshot (`perks`, `foodsEaten`) and shown on the HUD.

Built-in set: magnet (6 foods), swift (8), quick-shot (12), twin-shot (15), dash (18), armor (20), steady-aim (22), quick-reload (25), stormproof (28), burst-shot (30), shield-burst (33), deep-lungs (35), heal-pulse (38), regeneration (40), vacuum (42), auto-fire (45), triple-shot (50), second-chance (55), plunder (65), turbo (70), and piercing-shot, which no amount of eating gives (0 foods: see below). A `Perks` list in the configuration replaces the whole set, so leave it out to get the built-in one.

### A perk that only a reward gives

A perk with `FoodsRequired` 0 is never earned by eating. A snake has it only when something gives it, for that life: a prize, the
turret, the vault or the prize of a maze that names it (`GrantsPerk`), or a reward that gives a random perk the snake lacks. The piercing shot is
one: a shot stops at the first snake it hits, and one that goes on through is rare on purpose. Nothing gives it as shipped, so name it
in a prize or in the turret (admin page) for it to be in the game at all.

## Tiers

A perk can be **upgraded**. The perk as it is, is tier I. It can have up to nine more tiers (II to X, ten in all); each asks for more foods than
the one before and multiplies everything the perk does by its `multiplier`, counted from tier I:

```jsonc
{ "id": "magnet", "foodsRequired": 6, "effect": "Magnet", "amount": 60,
  "tiers": [ { "foodsRequired": 15, "multiplier": 1.5 },    // tier II: radius 90
             { "foodsRequired": 30, "multiplier": 2 } ] }    // tier III: radius 120
```

- A snake is at the highest tier whose foods it has reached. A perk it was given (by a prize or the turret) with few foods is at tier I.
- **Foods are not only food.** What a snake has done counts as foods toward perks and so toward tiers: eating, a prize's `foodsCredit`,
  **killing another snake** (`killFoodsCredit` on the perks, 3 by default), **bringing the turret down** (`foodsCredit` on the turret,
  15 by default), **opening the vault** (`foodsCredit` on the vault, 15 by default) and **killing the wanted snake of a bounty** (`foodsCredit` on the bounty, 10 by default, on top of the kill credit). A kill or a boss can therefore lift a perk to the next tier.
- Everything with an amount scales: radius, speed, regeneration, shots (rounded to whole shots). Switches (auto fire, piercing) have
  no strength, so tiers do not change them. A share (armor, quick reload, deep lungs) never goes past 95 % however high the tier
  (`perkTuning.maxScaledRatio`).
- Scripted perks are not scaled; they decide for themselves.
- Tiers can also be reached with a reward that lifts a perk **beyond its foods**: see [Tier surges](#tier-surges).
- The built-in perks that have amounts to scale have a tier II at two and a half times their foods (1.5 times as strong) and a tier III
  at five times (twice as strong).
- Players see the tier as a numeral on the perk's icon, and the tooltip says what the perk does at that tier and the foods the next one asks for.
- On the admin page, in the perk's panel: **Add a tier** gives it the next foods and strength to edit, **Remove tier** takes one away.
  A tier must ask for more foods than the perk and than the tier before it; the strength is above 0 and at most 10.

### Reward-only tiers

A tier can be marked `RewardOnly` (admin: the **Reward only** switch on the tier). Eating never reaches it; only a tier surge lifts a perk into it, so it can hold the strength that nothing but a rare reward should give. Its `Multiplier` works like any other tier's, and players see it as the next numeral on the icon.

Rules (checked when the config is saved): the perk itself (tier I) is never reward-only, and reward-only tiers must come after every eatable tier (tiers are ordered by foods; a reward-only tier still needs more foods than the one before, the number only keeps the order). A perk has at most ten tiers in all.

Example: a perk with 5 eatable tiers and 2 reward-only ones (7 in all).

| Snake | Tier |
| --- | --- |
| At its 5th tier by eating, no surge, eats 100000 more foods | 5 (eating never goes past the last eatable tier) |
| Same snake gets a surge of 1 | 6 |
| Surge of 2 | 7 |
| Surge of 5 | 7 (stops at the last tier) |
| At its 3rd tier by eating, surge of 2 | 5 |
| Same, but later eats up to the 5th | 7 (the surge stays on top) |

The tooltip of a perk whose next tier is reward-only says so instead of asking for foods.

## Extra lives

`ExtraLife` perks and rewards (see below) give a snake lives. When something would kill it (a shot, on the head or the body, that takes the
last of its mass or finds none; running into a body; a lightning or meteor hit on the head that does the same; the zone with no mass left) a
life is used instead:

- it keeps `ExtraLifeKeepShare` (default 0.5) of the mass it had before what would have killed it; the rest falls as food where it was;
- nothing can hurt it for `ExtraLifeProtectSeconds` (default 3), and it blinks with a ring while that lasts;
- the attacker gets no kill, no kill credit and no bounty: the snake did not die;
- the owner sees a green **1UP** float up from the head (a `DamageDealt` of kind `saved`, `damage` is the lives left) and hears a rising jingle; the HUD shows a heart with the lives left next to the perks.

Lives come from the perk (`ExtraLife` amount, scaled and rounded by tier, at most 5: `perkTuning.maxExtraLives`, which also refuses a perk that gives more) plus the lives rewards gave this life (at most 5), minus the lives already used. All of it ends with the life.

## Event resistance

`EventResistance` takes mass losses from world events down by its share (shares of several perks multiply, as armor does, and never reach
95 %). It spares **mass**, a snake's life, so:

- the zone takes less each time (never less than 1 while there is something to take);
- lightning, meteors and mines take less of the mass of the segments they reach (never less than 1 while there is something to take);
- a lightning or meteor hit **on the head** takes less too, so a snake can live through one that would have taken the last of its mass.
  One with no mass left still dies of it: resistance does not make a snake immune; an extra life does.

## Side numbers (game settings)

The perk list and its amounts are edited on the Gameplay tab; the numbers round them are game settings (category Perks, group
`perkTuning`, [GAME_SETTINGS.md](GAME_SETTINGS.md)), changed live from the Rules tab, the HTTP API or the MCP:

| Key | Default | What |
|---|---|---|
| `perkTuning.magnetPullPerTick` | 6 | world units a magnet (perk, skill, power-up, vacuum burst) pulls a food closer each tick |
| `perkTuning.shieldTriggerDistance` | 120 | an enemy shot this near the head sets off the shield burst of a snake that uses its abilities by itself |
| `perkTuning.vacuumTriggerFoods` | 3 | foods in reach for such a snake's vacuum burst to go off |
| `perkTuning.minReloadFactor` | 0.2 | the floor of the shot cooldown, whatever stacks (perks, skills, power-ups, scripts) |
| `perkTuning.minDamageFactor` | 0.2 | the floor of the mass a shot takes under armor |
| `perkTuning.minSpreadFactor` | 0.1 | the floor of a volley's fan under precision |
| `perkTuning.maxScaledRatio` | 0.95 | the most a share effect reaches once a tier multiplied it |
| `perkTuning.maxExtraLives` | 5 | the most extra lives a snake holds from its perks; lowering it under what a perk gives is refused |

## Cooldown perks

A perk with `ShieldBurst`, `Dash`, `HealPulse` or `VacuumBurst` is an **ability**: it does nothing until used, then recharges. Set on the
perk (admin: the perk's panel): `CooldownSeconds` (at least 1; the time from use to ready again) and, for all but the heal pulse,
`DurationSeconds` (at least 1; how long it is on). Several abilities in one perk are used and recharge together; tiers make them stronger
(the amount), not faster. A new ability is ready at once.

How it is used (`UseAbility` on the game hub):

- **keyboard** `E` or `Q`, **controller** `X` or `Y`, **touch** the `POWER` button (shown only while the snake has an ability). One press uses every ability that is ready; holding does not repeat.
- **eyes and face**: the eye and face controls have no spare gesture (blink or far gaze is shoot and boost, mouth and eyebrows the same). While eye control is on the client tells the server (`SetAutoAbilities`) to use the abilities **by itself when they would help**: a shield burst when an enemy shot is within 120 units (`perkTuning.shieldTriggerDistance`), a dash while boosting, a heal pulse as soon as it is ready (it always gives mass, more the more the snake has, so waiting would only put the next one off), a vacuum burst when three or more foods are in its reach (`perkTuning.vacuumTriggerFoods`). Nothing else changes for them.

- **bots** press the same key, when one of their own ready abilities would help ([BOTS.md](BOTS.md#how-a-bot-decides), item 8): they know
  their own cooldowns, as a player's HUD shows them, never another snake's.

Cues: the HUD shows each ability as a perk icon. **Ready** has a white border, **on** is cyan, **recharging** is grey with the seconds left; the tooltip says it in words. The server sends `ab` for each snake (`id`, `r` ms to ready, `a` ms to the end of the effect). A snake under a shield burst or a saved life is drawn with a blinking cyan ring (`prot` in the snapshot, milliseconds left), so everyone sees it. A shield burst is the same protection as a life saved: shots and other snakes pass it by, it still hits them.

## Rewards

Beyond foods and mass, a prize, the turret, a bounty, the vault or the maze prize can give **rewards**. Rewards are a **catalog**: an administrator makes them once, each with a name, and then every prize kind, the turret, the bounty, the vault and the maze **pick** the ones they give. A thing can pick several, and every one picked is given. The perk they name (`GrantsPerk` / `PrizeGrantsPerk`) stays as it was. A reward is all optional and off by default:

| Field | What it does |
| --- | --- |
| `GrantsRandomPerk` | A perk the snake does not have, picked at random among the perks that are on and work in the room. Nothing if it has them all. |
| `ExtraLives` | 0 to 5 lives, added to the snake's lives (the total never passes 5). |
| `TierSurgeMin`, `TierSurgeMax` | A tier surge of between the two tiers (0 to 10; `Max` below `Min` counts as `Min`). 0 and 0: none. |
| `TierSurgePerk` | The perk to lift. Empty: a random perk the snake has that can still go up. If it is named and cannot go up (not owned, or at its last tier), nothing happens. |
| `BonusMass` | Mass given at once, 0 to 10000. |
| `Mend` | Gives mass at once: what a hit on the head by a snake of its own size takes, a quarter of its mass, at least 10 (it healed the whole body while segments had hit points). |
| `PowerUpEffect`, `PowerUpAmount`, `PowerUpSeconds` | A **power-up**: the effect for that many seconds (1 to 120), then it wears off. Empty effect: none. See [Power-ups](#power-ups). |

The catalog is `Rewards` in the gameplay config (`{ "id": "life", "name": "Extra life", "reward": { "extraLives": 1 } }`); a prize kind, the turret, the bounty, the vault and the maze list the ids they give in `RewardIds`. Saving is refused when an id is missing, repeated or a reward is out of range. On the admin page the catalog is the **Rewards** tab of **Gameplay** (make, name, delete; deleting a reward takes it out of everything that picked it), and each prize, the turret, the bounty, the vault and the maze have a **Rewards it gives** picker.

Several rewards are given together: lives and mass add up (lives still stop at 5), the random perk and the mend join, and two tier surges or two power-ups are both given (the second as a reward of its own, `PerkReward.Alongside`). The order of giving: the named perk, mass, lives, mend, the random perk, the tier surge (so a surge can lift the perk that was just given), then the power-up.

A room can switch a reward off for itself (see [Perks, prizes, rewards and events per room](#perks-prizes-rewards-and-events-per-room)): a prize picked there then gives the rewards it picked, but that one.

**Before the catalog**, a prize, the turret, the bounty and the maze each carried their own reward (`Reward`, `PrizeReward`). Nothing is lost: when a config like that is saved or read, each of them that gave something becomes a catalog entry (`prize-<id>-reward`, `turret-reward`, `bounty-reward`, `maze-reward`) that it picks, and the migration `RewardsCatalog` does the same for the database (see [DATABASE.md](DATABASE.md)). The resolved reward is still sent to game servers as `Reward` next to `RewardIds`, so an older game server keeps working; editors never send it back.

### Power-ups

A reward can give a **power-up**: an effect the snake has for some seconds on top of its perks, which then wears off by itself. It is
how a boss kill, a bounty or a prize can feel strong for a moment without making a snake strong for its whole life.

| `PowerUpEffect` | What `PowerUpAmount` does |
| --- | --- |
| `ShotSpeed`, `BoostSpeed`, `ExtraShots`, `Regeneration`, `Magnet` | Added, as the perk of that effect adds (above 0; at most 10 for the speeds and the shots, 1000 for regeneration, 50 mass a second, and the magnet). |
| `FasterReload`, `Armor`, `Precision` | A share (above 0, below 1) of what is left, as the perk of that effect takes. The floors of the perks hold: the cooldown and the mass a shot takes never go below a fifth, the fan never closes below a tenth ([Side numbers](#side-numbers-game-settings)). |
| `AutoFire`, `PiercingShot` | Switched on. The amount is not read. |
| `Invulnerable` | Nothing can hurt the snake, as under a shield burst, and it blinks with the same ring (`prot`). The amount is not read. |

- The effect is checked when the config is saved: an effect a power-up cannot have, seconds outside 1 to 120 or an amount out of range is refused.
- Given again while it is on, the same power-up **starts over** with the new amount and seconds; it does not stack. Different power-ups run side by side.
- All power-ups end when the snake dies. A life saved by an extra life is not a death: they go on.
- Bots get them like anyone.
- The rule is `PowerUpRules` (`Domain/Domain.Game/Rules/PowerUpRules.cs`): which are on at a moment and what they add to the perks. The game server keeps each snake's power-ups with the moment they end (`IPlayer.PowerUps`, never sent as such).
- On the wire each snake carries `pu`, a list of `{ e: effect, t: milliseconds left }`, left out while it has none (an older client ignores it, a newer client reads a server that sends none as none). The HUD shows each power-up of the own snake next to its perks, with the icon of its effect (a shield for invulnerable), in the colour of an ability that is on, and the seconds left.
### The power-ups a game starts with

A game does not start empty: the built-in config (`GameplayConfig.Defaults`, `DefaultRewards`) has four rewards in the catalog, each a power-up, already picked, so a player meets power-ups in an ordinary room with no work on the admin page.

| Reward (id) | Power-up | Given by |
| --- | --- | --- |
| Turret shield (`turret-shield`) | `Invulnerable`, 5 s | The turret: the snake that lands the last shot |
| Vault rapid fire (`vault-rapid-fire`) | `FasterReload`, 0.4, 15 s | The vault: the snake whose shot opens it |
| Bounty sprint (`bounty-sprint`) | `BoostSpeed`, 0.4, 12 s | The bounty: the killer of the wanted snake |
| Prize magnet (`prize-magnet`) | `Magnet`, 90, 10 s | The default prize, to the snake that eats it |

Why these: the turret is the hardest feat, so it gets the strongest and shortest (a breath of safety after the volleys); the vault is a contest, so a quick reload to use the pot with; the bounty hunter gets a sprint to get away or press on; the prize comes every minute, so it gets the mildest, a magnet. None makes a shot take more mass (no extra shots, no piercing; an amount of 0.4 on the reload only fires more often, and each shot still costs the shooter mass, more the bigger it is), so [GAME_DESIGN.md](GAME_DESIGN.md) sections 3 and 4 hold: nobody dies of one shot while it has more than the minimum.

- **A database that already exists** gets them too, once: when the manager starts, a config whose catalog is **empty** and where **no** prize, turret, bounty, vault or maze picks or carries a reward is saved again with these four (`DefaultRewardsSeed`, an ordinary save: no schema change). With any reward in the catalog, or any event or prize that already gives one, nothing is touched. The check is the state of the config, not a flag: an administrator who deletes every reward and every pick will see the defaults come back at the next manager start; to have none, keep one reward that nothing picks, or switch the prizes and events off.
- **The administrator can still change all of it**: they are ordinary rewards in the **Rewards** tab; edit, delete, or change what the turret, the vault, the bounty and the prize pick. **Load defaults** on the Gameplay tab puts them back in the form (nothing is saved until **Save**).
- **What the player sees.** Beside the small icon with the seconds left by the perks, the own snake gets a short cue under the ranking when a power-up comes (or is given again): "Power-up!" with its name and seconds, for about 3.5 seconds (`PowerUpToast`, `usePowerUpCue`, `gainedPowerUps` in `src/game/powerUpCue.ts`).

- **To make the turret give one (admin page):** tab **Gameplay**, then **Rewards**, **Add a reward**, give it a **Name**, and in its **Power-up** box pick the **Effect**, type the **Amount** and the **Seconds**; then tab **World events**, card **Turret boss**, add that reward in **Rewards it gives**, and **Save**. The same reward can be picked by a prize, the bounty, the vault (card **Vault**: only the snake whose shot opens it gets it) or the maze.

### Tier surges

A surge lifts a perk **beyond what the foods give**. The rule, one for all: the tier of a perk is

> `min(last tier of the perk, tier the foods give + surge)`

where the tier the foods give is the highest **eatable** tier whose foods the snake has reached (the first for a perk that was given with few foods; tiers marked reward-only are never counted), and `surge` is the total tiers rewards added to that perk in this life. So a surge is not lost as the snake eats on (the foods tier keeps rising on top of it), a perk already at its last tier is not lifted further, a surge never gives a tier the perk does not have (a perk with one tier has nothing to lift), and a surge on a perk the snake does not own does nothing. A surge is kept per perk and capped at the perk's number of tiers minus one. It ends with the life.

## More rewards and perks that came with this: why

- **Precision** tightens a fan, so a twin or triple shot can be aimed from a distance. It is the answer to the fan being a weakness of the big shot perks.
- **Extra life** and **event resistance** are the defence against being thrown out of a good run by something the snake cannot shoot back at.
- **Cooldown abilities** give a choice of *when*, which a passive perk cannot. Shield burst (survive), dash (escape or close in), heal pulse (mass back mid-fight), vacuum burst (a harvest burst).
- **Plunder** rewards kills with mass, a "lucky drop" without a random number: the winner of a big fight gets a share of the prize as well as the food.
- **Bonus mass** and **mend** as reward kinds are the smallest rewards that are still worth a trip: a mass dividend from the maze, a quarter of the snake's mass back from the turret (a mend grows with the snake, bonus mass does not).
- Not done, on purpose: revive at a body segment (a life already keeps half the mass; a second respawn rule would be a second rule to teach), damage reflect (needs the shooter's body in a shot hit; the armor and the shield already answer the same need).

## Icons

Icons for perks, achievements (badges) and custom events come from three sets, written with their Iconify prefix:

| Set | Name | Licence | Drawn |
|---|---|---|---|
| [game-icons.net](https://game-icons.net) (Lorc, Delapouite and contributors) | `game-icons:magnet` | CC BY 3.0, credited on the credits page | on 512, from `src/game/gameIcons.json` |
| [Pixelarticons](https://github.com/halfmage/pixelarticons) (Gerrit Halfmann) | `pixelarticons:trophy` | MIT | on 24, with `shape-rendering="crispEdges"` so the pixel art is never smoothed |
| [Phosphor](https://github.com/phosphor-icons/core) | `ph:crown-fill` | MIT | on 256 (the `-fill` and `-bold` variants read best small) |

Each built-in effect has its own game icon. None of the packs is shipped: only the icons the game uses are. The names live in
`src/game/gameIconNames.json` (game-icons) and `src/game/extraIconNames.json` (`{ "pixelarticons": [...], "ph": [...] }`), and
**`npm run icons`** writes from them, reading the dev dependencies `@iconify-json/game-icons`, `@iconify-json/pixelarticons` and `@iconify-json/ph`
(pinned; the old all-in-one `@iconify/json` is not used for this):

- `src/game/gameIcons.json` and `src/game/extraIcons.json` (each set with its own `width`/`height`): the bodies, which every icon takes the text colour from (`currentColor`);
- `src/Application/Application.Manager.Api/Mcp/ShippedIcons.json`: the names of all three sets, which the manager embeds for its `icons` MCP tool ([MCP.md](MCP.md)).

The script stops with a message on a name that is not in its pack, is listed twice, or is one the server could not store (see below). Commit the
lists and the three generated files. A test of the client (`extraIcons.spec.ts`) and one of the manager (`McpIconTests`) fail when the manager's list and the
client's lists differ, so run `npm run icons` after changing either list.

A name is a set prefix (`game-icons:`, `pixelarticons:`, `ph:`) or `mdi-`, then small letters and digits joined by single dashes (at most 40 characters for a
perk, 128 for an achievement, `CustomEventLimits.MaxIconLength` for an event). The server checks that shape only, in one place (`IconNames`, used by the
achievement catalog, `PerkRules` and `CustomEventRules`); it does not know which names ship. Any Material Design Icons name (`mdi-skull`) can be typed; a name in a
known set that does not ship, or in no known set, is shown as a star.

On the admin page an icon is chosen with **`IconPicker.vue`** (achievements, perks and custom events): a text field with a preview, where a name can be typed, and a
button that opens a searchable grid of every shipped icon grouped by set, each with its name. Its logic (the groups and the search) is `src/game/iconPicker.ts`.

## Perks, prizes, rewards and events per room

The administrator **creates** things (perks, rewards, prizes, world events) and the defaults (the Gameplay tab); a room only **toggles** them. A perk, a prize, a reward or a world event is on in a room by default as the administrator set it (`Enabled`), and every room can switch single ones **on or off for itself**. A perk with a script is the one thing that starts **off** in every room: it works in a room only once that room switches it on. A thing the administrator disabled stays off everywhere: a room cannot bring it back. The master switches (perks, prizes, world events) stay global too.

- **Rooms tab, the Configure button of a room (admin):** one dialog with the perks, prizes, rewards and world events the administrator made. Each is *Default*, *On* or *Off* for that room, with a note of what default means there; the storms, the turret and the vault also have a strength (calm, on, wild), and there are master choices for all perks and all prizes. The same dialog can start an event in the room right now.
- **Create private room (anyone):** the same panel. A host only chooses among what exists (`GET /gameplay/toggles`, public, no scripts, no room names); the manager takes at most 64 single choices, and a choice for something that does not exist does nothing.
- On the wire a room's choices are one map: the features (`perks`, `prizes`, `lightning`, `meteors`, `turret`, `zone`, `vault`: `inherit`, `off`, `calm`, `normal`, `wild`) and the single things as `kind:id` to `on` or `off` (`perk:magnet`, `prize:gold`, `reward:life`, `event:maze`; the events are `lightning`, `meteors`, `turret`, `zone`, `fruit_shower`, `bounty`, `mine_field`, `sugar_rush`, `maze`, `vault`). See [WORLD_EVENTS.md](WORLD_EVENTS.md#gameplay-per-room).
- Rooms are forgotten when the game server restarts, and so are their choices: a room is configured for as long as it lives.

**The old room lists.** Perks, prizes and events used to carry *Only in these rooms* / *Not in these rooms* lists (`Rooms`, `ExcludedRooms`; a room is named by its invite code, its name or its id). The editors do not show them any more, but **they are still obeyed** for a room that made no choice about that thing, so nothing runs somewhere else than it did: the room's own toggle beats the lists, the lists beat the default. A thing that still has a list shows an *old room list* note on the Gameplay tab and in the room dialog (where the default already follows the list), and a button to forget the lists once rooms have been configured. A list that names a room that no longer exists does nothing.

## Editing it while the game runs (admin page)

Everything above, the perks and the prize, can be edited on the admin page (`/admin`, tab **Gameplay**) with the admin key. Save,
and every game server applies it within a few seconds; no restart, and players already in a room keep playing.

- The manager keeps the config and the game servers fetch it (`GET /gameplay`, every 5 s). **The manager's config wins** over
  the `PerkConfiguration` and `PrizeConfiguration` sections of the game server's `appsettings.json`, which only apply until the
  first fetch.
- Values the game could not run (a perk that needs 0 foods, a prize that never appears) are refused when you save, with the
  reason shown, and nothing changes.
- **Load defaults** puts the built-in perks and prize in the form; **Undo edits** goes back to what is saved. Neither saves.
- The config is kept in the file named by `GameplayConfiguration__StorePath`, so it survives restarts when that file is on a
  volume. The home lab deploy does this (a small volume at `/data`, see `deploy/homelab/README.md`). Without a path, a restart
  goes back to the built-in defaults.
- Players see their perks as icons with tooltips; the names and effects come from `GET /gameplay/perks` (public, with no scripts and no room names).
- A perk can have several effects and a script: see [PERK_SCRIPTS.md](PERK_SCRIPTS.md), which also says how to give a perk an icon and a description.
- Each perk has a **Perk on** switch. A perk that is off stays in the list but nobody gets it, not even from a prize; the room dialog shows it as off.
- The **Gameplay** tab is the defaults and what only the administrator can create: the perks and their settings, the **Rewards** catalog, the prizes, the world events and the boss, and the private room timeouts. It does not say which rooms have what; that is done per room on the **Rooms** tab.
- The **Private room timeouts** card sets how long private rooms live: minutes an empty one stays open (`emptyPrivateRoomMinutes`, default 10) and the longest any private room lives (`maxPrivateRoomMinutes`, 0 is no limit). See [ROOMS.md](ROOMS.md).

- The **World events** card sets lightning, the first world event. See [WORLD_EVENTS.md](WORLD_EVENTS.md).

## The prize

Every so often a prize appears at a random spot of a room. It is worth a lot of mass and counts as several foods toward perks, so snakes fight over it. The HUD shows an arrow and the distance to the nearest prize. If nobody takes it, it disappears and the next one comes after the interval. A room needs at least `MinPlayers` players for a prize to appear.

There can be up to 10 **kinds** of prize (`Prizes` list), each with its own timing, mass, colour and rooms. A room has at most one prize of each kind on the map. `Enabled` on the section switches all kinds off; each kind has its own `Enabled` too. A kind can **give a perk** (`GrantsPerk`, the id of a perk): the snake that eats it gets that perk whatever foods it has eaten, as long as the perk is on and works in that room. Saving is refused when the perk does not exist. The old single-prize fields are still read and become one kind named `prize`.

Fields of a kind (`PrizeConfiguration:Prizes`):

| Field | Default | Meaning |
| --- | --- | --- |
| `Id`, `Name` | prize | Unique id, shown name. |
| `Enabled` | true | Turn this kind off with `false`. |
| `Color` | #ffd23f | Hex colour of the prize on the map. |
| `GrantsPerk` | none | Perk id given to the snake that eats it. |
| `RewardIds` | none | The catalog rewards it gives, all of them: see [Rewards](#rewards). |
| `Rooms`, `ExcludedRooms` | all | **Old room lists**, no longer edited: see [the old room lists](#perks-prizes-rewards-and-events-per-room). A room switches a prize on or off for itself. |
| `SpawnIntervalSeconds` | 60 | From a prize being taken or lost to the next one. |
| `LifetimeSeconds` | 45 | How long an untaken prize stays. |
| `Value` | 20 | Mass gained by eating it. |
| `FoodsCredit` | 8 | Foods it counts for, toward perks. |
| `MinPlayers` | 2 | Players needed in the room. |

The prize of the [maze](WORLD_EVENTS.md#maze) is a prize too (food of kind prize, with its own `foodsCredit` and optional perk), but not one of these kinds: its id `maze` is reserved, so no kind in the list may use it, and `PrizeSpawner` leaves it to the maze.

Rules live in `Domain/Domain.Game/Rules/PerkRules.cs` and `PrizeRules.cs`; `PrizeSpawner` applies them to a room once a second from the food generator worker.

## Controls

How a player steers (keyboard, mouse aim, head and face, or eyes), the sound and what the game shows are chosen once on the "How you play" page and every game starts that way ([ACCOUNTS.md](ACCOUNTS.md#control-preferences-how-a-player-prefers-to-play)); keyboard, controller and touch always work next to the choice.

Left click shoots and holding the right mouse button boosts, next to Space and Shift. A game controller works as well: left stick steers, d-pad turns, A / bumper / right trigger shoots, B / left bumper / left trigger boosts. `E` or `Q` (controller `X` or `Y`, the `POWER` button on a touch screen) uses the cooldown perks, see [Cooldown perks](#cooldown-perks).
