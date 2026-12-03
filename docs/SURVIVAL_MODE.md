# Survival mode: waves of enemies coming at you

Status: **design approved; step 1 of the build plan built** (section 8, "Step 1 as built"), not yet on the lobby. The owner's decisions are
in section 9; the build plan is at the end (section 8). The public description already lists "survival mode: waves of enemies coming at you" as in preparation.

The idea taken from the genre: you survive a swarm that grows with time, and you get stronger as you go by picking upgrades. Nothing else
is taken from any other game: the enemies, names, pictures and levels here are this game's own.

All numbers are **starting values**, kept in one options class (`SurvivalOptions`) and tuned by playtest, as every other number of the
game (`MassDamageOptions`, `WorldEventOptions`). Costs in section 6 are **estimates** worked out from the measured numbers of
[research/PERFORMANCE.md](research/PERFORMANCE.md) and from the real snapshot format; step 1 of the build plan replaces them with a
measurement.

## The design in one page

| Question | Recommended answer |
| --- | --- |
| What is a run? | One life. You, alone or with up to 3 friends, in a room of its own. You live until your mass is gone. A won run takes 12 minutes. |
| Where? | A **private room with a rule**: `mode = survival`, picked in the create dialog or with a **Play survival** button that makes a room for one. No strangers: co-op is by invite. |
| Enemies | Five kinds that are **not snakes** (Mite, Gnat, Husk, Wisp, Cell) and a boss (the Warden) every 5 waves. A swarm is plain data in arrays, never `IPlayer`. |
| How they hurt | A bite takes **mass** (mass is life, `MassDamageRules`). Small enemies bite once and break; big ones bite again. |
| How they die | Your **shots** (a shot spends 1 mass, a kill gives back more), **ramming with the head** (boost rams harder), and new body perks (**Thorns**, **Pulse**). |
| Waves | A wave is 30 seconds. Enemies alive grow from 12 to about 160 in 10 minutes; hard cap 300 per room. More players: more enemies, more hit points. |
| Getting stronger | Kills fill a bar; each **run level** offers 3 cards (an existing perk, a tier up, mass), picked in 8 seconds, the game never pauses. |
| Rewards | Own coin and experience rules, per run capped (40 coins, 400 experience), **nothing added to normal kills and foods**, own score boards. |
| Cost | About 0.7 KB, 2 KB and 3.3 KB per snapshot for 100, 300 and 500 enemies (a naive format would be 13, 38 and 63 KB). Server time under 0.15 ms a tick at 500. |
| Database | **None needed** (new stat keys and board names are free text). One thing to verify, see section 7. |

## 1. What a run is

### Who and where

| Choice | Recommendation | Alternative |
| --- | --- | --- |
| Party | **Solo, or co-op for up to 4** (2 to 4 by invite link, as private rooms work today, [ROOMS.md](ROOMS.md)); the most is the setting `survival.maxPlayers` (4, for rooms made after a change, [GAME_SETTINGS.md](GAME_SETTINGS.md)). | Solo only for the first release: co-op only changes numbers (section 3) and one rule (teammates pass through each other), so it is cheap to include. |
| Where it happens | **A room of its own**, made as a private room whose gameplay says `"mode": "survival"`. It travels with the other choices of the room (`RoomGameplay`, the way `bots` does), so the manager, the registry and the heartbeat need no new idea. | **(a)** the same switch inside the existing **Create private room** dialog: the same thing, only a second way in. **(b)** a timed horde inside normal rooms: **not recommended** for now. It would put 100+ enemies on 30 people who did not ask, change the balance of the normal mode, and cost 30 snapshots per tick. The swarm engine can be reused for it later. |
| Map | The map a room of that capacity gets (`RoomSizeRules`: 2280 x 1320 for 1 to 4), world wraps as today. Small on purpose: the swarm finds you. | |
| Matchmaking | None. A public survival queue would need a way to fill empty seats, and the only thing that does that today is the disguised snakes of public rooms, which must never appear here (section 10). | |

### Start, play, end

1. **Start.** Solo: the run starts 5 seconds after the snake is born (birth protection of 3 seconds, [GAME_DESIGN.md](GAME_DESIGN.md), 5a, is
   the same). Co-op: the host presses **Start** when the friends are in, or it starts by itself 30 seconds after the second person joined.
   People cannot join after the start (the invite page says the run has begun).
2. **You begin with** a mass of 60 (so you can shoot at once; a new snake of 0 cannot) and nothing else. The food generator is turned down to
   a floor of about 15% of the normal foods of the map (`RoomSizeRules.FoodsFor`), so a first food is always near; the rest of the mass in
   the room comes from the enemies.
3. **No world events** except the Warden. Lightning, meteors, mines, the zone, the vault and the bounty are off in this mode (they are all
   already switchable per room, [WORLD_EVENTS.md](WORLD_EVENTS.md#gameplay-per-room)).
4. **A dead snake is out** for the run (it watches a teammate; solo, the run is over). No respawn: the life is the run.
5. **The run ends** when every person is dead (**defeat**) or when the final Warden falls at 12:00 (**victory**). After victory a snake may
   choose **keep going** (endless, for the score board only; no more coins or experience, section 5).
6. The summary screen (waves, time, level, enemies defeated, bosses, coins and experience, the board place) is the existing death screen
   ([`SessionOverlay`](../src/Application/Application.Ui/src/components)) with a survival block. The room closes 60 seconds after the end
   (the reaper of empty private rooms would take 10 minutes).

**How long a good run lasts:** a new player dies around minutes 3 to 5 (the first Husks and the first Warden), a good player reaches 8 to 10,
a very good one wins at 12 to 13. A run is never shorter than about 90 seconds by design (the first wave is 12 slow enemies).

## 2. Enemies

### What an enemy is, in this game's terms

Not a snake and not a player. A swarm is **structure of arrays** in the state of the room (`IGameState.Swarm`, next to `Boss` and `Vault`,
JSON-ignored): `float[] x, y`, `byte[] kind`, `short[] hp`, `ushort[] id` and a few timers, sized to the cap and **allocated once**, so a
tick makes no garbage (the lesson of S4 in [research/PERFORMANCE.md](research/PERFORMANCE.md)). It has no `IPlayer`, no `Path`, no name, no
id of the `bot:` family, and it is never in the ranking, the lobby counts or a stat that a snake has.

### The kinds

Sizes are the radius of the hit circle in world units (a head is 15). Speed is against a snake's base 225 units a second (boosting 405).
"Mass" is what a kill leaves as food (it is the heal and the growth, section 4). Hit points are for one player, before the scale of section 3.

| Kind | Role | Speed | Size | Hit points | Behaviour | Bite (body / head) | Leaves | Run xp |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **Mite** | the swarm, chaser | 0.8 (180) | 8 | 1 | walks straight at the nearest snake head, **bites once and breaks** (no drop) | 2 / 4 | 2 | 1 |
| **Gnat** | fast and frail | 1.3 (290) | 6 | 1 | comes in **packs of 8** from one side, zig-zags (a sine on its heading), bites once and breaks; a pack is announced by an arrow 2 seconds before | 1 / 3 | 2 | 1 |
| **Husk** | tough and slow | 0.4 (90) | 20 | 12 | walks at you, **bites again** every 1.2 seconds while it touches, hurts the most | 8 / 16 | 18 and a **crate** (a power-up, [PERKS.md](PERKS.md#power-ups), 1 in 3) | 10 |
| **Wisp** | ranged | 0.6 (135) | 10 | 3 | keeps about 300 units from the nearest head and every 2.5 seconds fires one slow bolt at where it is; the bolt is a shot owned by the swarm (as the turret's, 0.5 speed, dodgeable, red) | the bolt: 3 / 6 | 5 | 4 |
| **Cell** | splitter | 0.55 (125) | 12 | 6 | walks at you; when it dies it **splits into 3 Mites** (they spend no wait: they come out running) | 3 / 6 | 8 | 4 |
| **Warden** | boss, every 5th wave (2:00, 4:30, 7:00, 9:30, **12:00 final**) | 0.15 (35) | 45 square | 80, 120, 170, 230, 320 | the turret's body ([WORLD_EVENTS.md](WORLD_EVENTS.md#turret-boss)) that **walks** at the nearest snake: volleys of 4 arms that turn, then 6, then 8 below half its hit points, and every 6 seconds it calls 6 Mites; touching it is safe, as with the turret | the volley: 4 / 8 | 120 in a ring and a catalog reward (below) | 150 |

Bites are flat starting values chosen to sit under what a new snake's shot does today (3 on the body, 10 on the head): the swarm bites
**often**, so each bite is small. Real numbers are in `EnemyBiteOptions`; the last-mass rule of [GAME_DESIGN.md](GAME_DESIGN.md#3-mass-is-life)
is kept: **a bite that takes the last mass kills**, an extra life saves once, birth protection and a shield burst stop it.

### How they hurt, in the terms of "mass is life"

- A bite takes mass from the **body segment it touched** (or from the head), falls as food where it happened (`DeathDropRules`, at most
  40 pellets), and the snake gets shorter from the tail or thinner at full length. Nothing is cut and nothing turns red, as always.
- The head costs about **twice** the body (not three times as with shots: the swarm walks at the head, so the head would take nearly every bite).
- A snake is bitten **at most once every 150 ms** (about 4 ticks), so a pile of 20 Mites is not 20 bites in one tick: at most 6 or 7 bites
  a second, which is 14 mass a second on a body, and the pile breaks as it bites.
- Strength does not change what a bite costs, but the swarm is **hit points and numbers** that grow with time (section 3). A snake rich in mass
  has more life to lose, which is what mass is.
- Armor (`Armor` perk) and event resistance do not apply to a run any differently: armor spares bites too, `EventResistance` does not
  (they are not events).

### How they die, and what they drop

| Way | How it works | Cost to the snake |
| --- | --- | --- |
| **A shot** | Hits the first enemy it reaches and is spent (a **piercing** shot goes on and hits each once). One hit point per shot; extra shots, burst and twin shot work as they do. | 1 mass per volley, as always |
| **A head ram** | The head touching an enemy deals 1 damage to it, at most once per 150 ms per enemy. A Mite or Gnat (1 hit point) **dies before it bites**, so running through the swarm cleans it. **Boosting through** deals 3. | the boost's mass only |
| **Pulse** (new perk) | A ring round the head, every 1.5 seconds, damages every enemy inside `Amount` units by 1. | none |
| **Thorns** (new perk) | The body segments damage enemies they touch: 1 per 300 ms per enemy. A snake coiled round a pile is a trap. | none |

An enemy never takes damage from other enemies and the Warden's volleys never hurt it (as the turret's never hurt the turret). When an enemy dies
it leaves **food** worth the "Leaves" column, put on the ground at its spot (the same `AddPellet` as a dead snake's). Those foods are ordinary
food: they heal, they grow the snake, and they are the only mass income besides the floor of foods. Their `FoodsCredit` is 0: **eating does
not earn perks in this mode**, the cards do (section 4). A shot costs 1 mass and a Mite's drop is 2, so killing pays about **1.5 to 2 times what it
costs**, the same promise as the turret's ([WORLD_EVENTS.md](WORLD_EVENTS.md#vault)). The 5 and 18 of the Wisp and the Husk pay for the
3 and 12 shots they take.

## 3. Waves and difficulty

### The rule

A wave lasts 30 seconds. The director (a `SurvivalDirector`, pure rules plus a small runner, in the style of `EventSchedule`) holds the
**target of enemies alive** `A(t)`, `t` in minutes, for one player:

```
A(t)        = round(12 + 6 t + 0.9 t^2)                 (t = minutes since the start)
spawns/s    = at most 1.5 + 0.4 t                       (never more than the gap to the target)
for n people: A x (1 + 0.6 (n-1))      hit points x (1 + 0.25 (n-1))      Warden hit points x n^0.9
hit points    x (1 + 0.1 t) for every kind, rounded (a Mite has 2 hit points from minute 5)
hard cap      300 alive per room, whatever the party
```

Enemies appear on a ring **just outside what the screen shows** of a random living snake (the view plus the margin the snapshot already
uses, 250), never closer than 200 units to any head, so nothing is born on top of you. The ring wraps with the world. An enemy farther than
1500 units from every snake is **moved back to the ring** instead of killed: the count stays, the pressure stays, and a snake that runs
away does not make the swarm vanish. After a Warden falls there is a **calm** of 8 seconds with no spawns, the time to pick cards.

**At the cap.** The room does not hold more than 300. A spawn that would pass it is not made; instead the hit-point scale grows 1% for each
one skipped, so the swarm gets **harder, not bigger**. In co-op of 4 the target is 2.8 times the solo one, so it reaches the cap near
minute 8 (solo: never in 10 minutes).

### The first 10 minutes, for one player

| Minute | Alive target | Spawns/s at most | Hit points scale | Mite | Gnat | Husk | Wisp | Cell | Events |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 0 | 12 | 1.5 | x1.0 | 100% | | | | | calm start |
| 1 | 19 | 1.9 | x1.1 | 80 | 20 | | | | first Gnat pack, 1:00 |
| 2 | 28 | 2.3 | x1.2 | 70 | 25 | 5 | | | **Warden 1 at 2:00** (80 hp) |
| 3 | 38 | 2.7 | x1.3 | 60 | 20 | 8 | 12 | | |
| 4 | 50 | 3.1 | x1.4 | 50 | 20 | 8 | 12 | 10 | **Warden 2 at 4:30** (120 hp) |
| 5 | 65 | 3.5 | x1.5 | 45 | 20 | 10 | 12 | 13 | |
| 6 | 80 | 3.9 | x1.6 | 40 | 20 | 12 | 14 | 14 | |
| 7 | 98 | 4.3 | x1.7 | 38 | 20 | 14 | 14 | 14 | **Warden 3 at 7:00** (170 hp) |
| 8 | 118 | 4.7 | x1.8 | 35 | 20 | 15 | 15 | 15 | |
| 9 | 139 | 5.1 | x1.9 | 33 | 20 | 16 | 15 | 16 | **Warden 4 at 9:30** (230 hp) |
| 10 | 162 | 5.5 | x2.0 | 30 | 20 | 18 | 16 | 16 | the final Warden (320 hp) at 12:00 |

Shares are of the new spawns, not of what is alive. In co-op the same table is read with the party multipliers above.

What this asks of a player: at minute 5, 65 enemies for a snake that has shot a few hundred times, with twin shot and a magnet; at minute 10,
160 with 2 times the hit points, which is a snake with 5 or 6 perks at tier II to III. The levels of section 4 are made so a player that kills
well is there about then.

## 4. Getting stronger during a run

### Run levels and cards

- Every enemy killed gives its **run xp** (last column of the table of section 2) to the snake that did the killing blow, and a quarter of it to
  each other living snake of the party (so a co-op friend that shoots from afar is not left behind).
- To go from level `L` to `L+1` takes `round(10 x 1.2^(L-1))` xp: 10, 12, 14, 17, 21, 25, 30, 36, 43, 52, 62, 75... A good run reaches level
  14 to 18 by minute 10: about one card every 30 to 40 seconds.
- On a level up the server offers **3 cards** (`CardsOffered` to that connection only, with an id and 8 seconds). The player picks with a
  tap, the keys 1 to 3, a controller button, or by **dwelling the gaze** on a big card (this game's eye control: the cards are large, and
  there is nothing else to aim at). **The game never pauses** (it is a room shared with friends). Unpicked in 8 seconds, the first card is
  taken; the setting for slow control gives 12.
- A card **is** a reward of the existing catalog ([PERKS.md](PERKS.md#rewards)): "new perk" (`GrantsPerk`), "tier up" (`TierSurge` of 1 on a
  named perk), "mass" (`BonusMass` or `Mend`). So **nothing about perks, tiers, scripts or room toggles is rebuilt**: a card for a perk the room
  switched off is never offered, and an administrator who edits a perk edits the card.
- The offer: 50% a perk the snake does not have, 35% a tier up of one it has (not past tier V in a run), 15% mass or a mend. A snake holds at
  most **6 perks**; with 6 it is offered tier ups and mass only. Offers never repeat within a draw.
- Foods do **not** earn perks in this mode (`FoodsCredit` 0), so nothing is gained by farming food; the **cards are the progress**.

### What is reused and what is new

| Reused as it is | Why it fits |
| --- | --- |
| Perks and tiers: extra shots, burst, auto fire, piercing, magnet, armor, regeneration, extra life, plunder, the cooldown abilities (shield burst, dash, heal pulse, vacuum) | the whole [PERKS.md](PERKS.md) list, tiers I to III (then IV and V as surge tiers) |
| Power-ups from crates (Husk, Warden) | [PERKS.md](PERKS.md#power-ups): faster shots, invulnerable, magnet for some seconds |
| Extra lives | a card; **one life saved is the whole "second chance" of a run** |
| Perk scripts ([PERK_SCRIPTS.md](PERK_SCRIPTS.md)) | an administrator can write a survival-only perk without code |
| Birth protection, `SpawnRules` | the same safe birth |

| New in this mode | What |
| --- | --- |
| `Pulse` (perk effect) | the ring round the head of section 2; `Amount` is its reach (starting 120, x1.5 per tier) and it hits 1 per tier |
| `Thorns` (perk effect) | body segments damage enemies; at higher tiers the damage and the range grow (tier II: 2 damage) |
| **Swarm compass** | 8 small numbers in the snapshot (how many enemies lie in each direction beyond the screen), drawn as arrows on the edge of the screen, so a player knows where the pile is without seeing it (section 6) |
| **Wave and run HUD** | wave, time, the bar of the run level, the cards |
| **Teammates pass through each other** | in this mode `SnakeCollisionRules` is not applied between snakes (a friend's body is not a trap, a head-to-head is not a double death) |
| The Warden walks | the turret's code, with a movement step and a summon (section 7) |

Cards are never cosmetics and never touch coins or experience: a run's strength lasts the run, as perks do (they are lost on death).

## 5. Rewards and records

### Rules that keep it from being farmed

The normal rewards were measured for a life of about 3 minutes with 70 foods and 1 kill ([COSMETICS.md](COSMETICS.md),
[PROGRESSION.md](PROGRESSION.md)). A run of 10 minutes eats **hundreds** of foods and kills **hundreds** of enemies, so the normal formulas
would pay it 5 to 10 times a normal life (`CoinRules.ForLife` caps at 60 per life, but it would hit the cap every run). So:

1. A life reported by a survival room carries `mode = "survival"` (`POST /accounts/{id}/stats`, the same call). The manager reads the mode
   and uses **`SurvivalRules`** (coins and experience), and **does not add** the life to the normal counters (`kills`, `foods`, `playSeconds`,
   `bestScore`, `longestLife`): enemies are not kills, survival foods are not foods. The achievements and titles of the normal game
   (for example the 300 foods of the pioneer title) cannot be reached by farming a swarm.
2. A server that does not send the mode, or a manager that does not know it, behaves as today (the field is left out, and each side
   ignores what it does not know, as with `xp` and `coins`).
3. A run shorter than **90 seconds** gives nothing (no quit-and-restart loop). A run with no input for 20 seconds in a row stops the
   clock for rewards (the "idle" second is not counted).

### Coins and experience

| For | Coins | Experience |
| --- | --- | --- |
| Time | 1 per 40 seconds survived | 5 per minute (as `XpRules`) |
| A Warden brought down | 4 | 30 |
| Victory (the final Warden) | 10 | 100 |
| Enemies defeated | 0 | 0 (their xp is the run's, not the account's) |
| Foods | 0 | 0 |
| Cap for one run | **40** (`CoinRules.MaxPerLife` is 60) | **400** (`XpRules.MaxPerLife`) |
| Achievement the run unlocked | 25 each | 100 each (as today) |
| The first coin-giving life of a UTC day | the daily 20 stays **one per day, for any mode** | the daily 100 likewise |

A 10-minute run (four Wardens down) is 15 + 16 = 31 coins and 50 + 120 = 170 experience; a win (12 minutes, five Wardens) is 18 + 20 + 10 = 48,
cut to the cap of 40, and 60 + 150 + 100 = 310 experience. That is **about the rate of normal play**, no more: a normal life of 3 minutes
gives about 65 experience ([PROGRESSION.md](PROGRESSION.md)), so 10 minutes of either is about 200. The daily bonuses are per day, not per mode, so a second mode does not double them.
The numbers are constants of `SurvivalRules` (like `CoinRules`), not yet settings.

### Records

- **Run score** = seconds survived + 45 for each Warden brought down (so a win is at least 945). Ties break by enemies defeated.
- **Boards**: *Solo* and *Co-op (2 to 4)*, each *all time* and *today*, ten places on the lobby (`TopScores`, a third card), built like the
  existing boards (best 100 kept, one entry per account, the day board dropped after two days, [ACHIEVEMENTS.md](ACHIEVEMENTS.md#leaderboard)).
  Only **people with an account** are on them (a guest earns nothing, as today). The party size is shown next to a co-op entry.
- **Stats** (new keys, free text in `stat_values`): counters `survivalRuns`, `survivalSeconds`, `enemiesDefeated`, `survivalBossKills`,
  `survivalVictories`, `thornKills`; maxima `bestSurvivalSeconds`, `bestSurvivalScore`, `bestEnemyKillsIn30s`, `bestPerkTiersInRun`,
  `bestBiteFreeSeconds`. They are public with the others, as every stat is.

### Achievements (starting list, each a stat and a threshold as in [ACHIEVEMENTS.md](ACHIEVEMENTS.md))

| Id | For | Stat | Tier |
| --- | --- | --- | --- |
| `ten-minutes` | live 10 minutes in a run | `bestSurvivalSeconds` 600 | rare |
| `wardens-end` | bring down a Warden | `survivalBossKills` 1 | uncommon |
| `a-hundred-in-a-breath` | 100 enemies defeated within 30 seconds | `bestEnemyKillsIn30s` 100 | epic |
| `untouched` | 60 seconds with no bite | `bestBiteFreeSeconds` 60 | rare |
| `full-house` | 6 perks, each at tier III or more, in one run | `bestPerkTiersInRun` 18 | epic |
| `dawn` | win a run (the final Warden) | `survivalVictories` 1 | legendary |

Each needs its id in `achievementIds.json`, its texts (en and pt) in `achievementTexts.ts`, its icon in `gameIconNames.json`, and the new
stat keys in `STAT_KEYS`, as the doc of achievements says.

## 6. Cost

### What the snapshot is today

Read from the code: the simulation runs at **60 ticks a second** and a snapshot goes out after every 2nd tick, **30 a second**, to **each person
on its own** (`GameWorkerService`, `SnapshotEveryTicks = 2`, `LatestOnlySender`: a slow player skips snapshots, they never queue). It is
**JSON** over SignalR (`AddJsonProtocol`, no MessagePack). Each player gets the part of the room it sees: its screen plus a margin of 250
(`ViewArea`, `SnapshotBuilder.ForViewer`). A shot, the closest thing to an enemy today, is an object
`{"guid":"<36 chars>","x":1234.5,"y":2345.6,"size":3,"owner":"<36 chars>"}`: **about 126 bytes**. The measured size of the snapshot of a
room of four snakes of 100 segments is about 5 KB. Server time: a full room of 30 people has a tick p50 of 0.9 ms (a tick has 16.7 ms), of which the JSON of the snapshots is about a
third, **about 2 to 3 ns per byte written**.

### How the swarm travels

**Not as shots.** Three changes, all cheap:

1. **One flat list of whole numbers**, `en`, four numbers per enemy (the way the path of a snake already is, `pd`): `dId` (the id minus the
   id of the previous enemy in the list: ids go up, so it is 1 or 2 digits), `x`, `y` in whole world units (no decimals: an enemy that
   moves 3 to 10 units per snapshot does not need tenths), and `m`, one number that packs the kind (3 bits), the hit points left in 16 steps (4 bits,
   for the bar of a Husk and the hit flash), the heading in 16 steps (4 bits, for the picture) and a flag (hit just now): at most 4095. About
   **17 bytes** an enemy, against 126.
2. **Only what the player can see, and not every enemy every time.** Enemies **inside the screen** go out at **15 a second**, half of them in
   each snapshot (by the parity of the id, so a snapshot is never fat), the client blending between them as it already does for snakes
   (`snapshotBuffer`). Enemies in the **250 margin** go out at 7.5 a second. Further ones are not sent. A swarm hugs the player, so in a
   small room 85% of it is sent: 70% inside, 15% in the margin.
3. **No delete messages.** The client keeps an enemy until five snapshots (167 ms) went by with no word of it, and plays the pop at its last
   place (the convention of the strike warnings: gone from the newest snapshot means done). A small `ek` list (id and spot of the
   kills of the last tick, kind in the number) gives the sound and the particles at once; **nothing depends on it arriving**, so a skipped
   snapshot costs a missing sound at worst. Because nothing is told as a change, nothing has to be merged for a slow player (the
   `SnakesTold.Merged` and `FoodsTold.Merged` of today's senders are not needed).
4. **The compass**, `sw`: 8 numbers (the count of enemies beyond the margin in each direction, 0 to 99), about 25 bytes, every 2nd snapshot.
5. The enemy's shots (the Wisp's and the Warden's) are ordinary shots, owned by the swarm (their `owner` is the id of the swarm, so the client
   draws them red like the turret's). They are few (at most about 20 alive), 126 bytes each, and the existing path takes them.

### Bytes per snapshot, per player

"Per snapshot" is an average over the 30 a second.

| Alive | Naive: objects as shots, all, every snapshot | Flat list, all, every snapshot | **Proposed** (flat, in view and margin, half rate and quarter rate) | **Per second per player** (proposed) | Per second, naive |
| --- | --- | --- | --- | --- | --- |
| 100 | 12.6 KB | 1.7 KB | **0.7 KB** | 20 KB | 378 KB |
| 300 | 37.8 KB | 5.1 KB | **2.0 KB** | 59 KB | 1.1 MB |
| 500 | 63 KB | 8.5 KB | **3.3 KB** | 99 KB | 1.9 MB |

How the proposed column is worked out: `0.70 N x 17 / 2` for the inside (half per snapshot) `+ 0.15 N x 17 / 4` for the margin = `6.6 N` bytes. The
snapshot a player gets today is 1.5 KB (alone) to 5 KB (with 3 others), so **the swarm at 300 enemies is about +60 KB a second**, under a
megabit, which a phone on 4G carries. At 500 it is +100 KB a second, still fine, but 500 is not a number the room reaches (cap 300). The
**naive format at 300 would be 1.1 MB a second a player: not shippable**, which is why the format is part of the first step, not a later one.

Everything else of survival is small: foods that enemies leave go as changes (`FoodsEvent`, about 40 bytes a food, 10 kills a second is
under 1 KB a second), and `run` (wave, time left, level, xp) is 30 bytes in the snapshot, `CardsOffered` is a hub event once in half a minute.

### Server time

Per enemy per simulation step on one core, with the arrays and the grid below (**estimates**, 3 GHz, to be measured in step 1):

| Part | ns per enemy |
| --- | --- |
| rebuild the grid (counting sort into preallocated arrays) | 15 |
| steering to the nearest head (at most 4 heads, the short way round the wrap) and moving | 35 |
| separation from neighbours (3 x 3 cells; the pile round a head is the worst case) | 120 |
| touching heads and bodies (the body points of every snake in a second grid of the same cell) | 40 |
| shots against enemies (about 60 shots, each looks at its own 3 x 3 cells) | 10 |
| **together** | **about 220** |

The swarm is moved **every 2nd tick** (30 steps a second, twice the distance each), as the snapshots are: it does not need the 60 Hz that
shots and snakes do.

| Alive | One swarm step | Per tick (half of the ticks, with 2x for piles and cache) | Snapshots: cull and write, per player, per second | A room of 4 people, per second |
| --- | --- | --- | --- | --- |
| 100 | 22 us | about 25 us | 0.1 ms (3 us a snapshot) | about 0.5 ms of CPU, and 1.5 ms for the 60 ticks |
| 300 | 66 us | about 70 us | 0.28 ms (9 us) | about 1.1 ms and 4.2 ms |
| 500 | 110 us | about 120 us | 0.47 ms (15 us) | about 1.9 ms and 7.2 ms |

At 300 enemies the whole swarm is **under 0.1 ms of a 16.7 ms tick**, against the 0.9 ms p50 of a full normal room: a survival room is cheaper to
run than a public one. The snapshot figure agrees with the measured 2 to 3 ns per byte (3.3 KB x 2.5 ns = 8 us). Garbage: the swarm
allocates nothing per tick; the `List<int>` of a snapshot at 300 enemies is about 4 KB per player per snapshot, which an `ArrayPool` or a
list kept per player (the way `BotRunner` keeps lists per thread) turns into none.

### Measured in step 1

Measured on 2026-12-01 (commit `649f59b`), AMD Ryzen 9 5900X, .NET 8, Release, with a throwaway console program of the kind of
[research/PERFORMANCE.md](research/PERFORMANCE.md#how-it-was-measured): a real survival room of 2280 x 1320 stepped through the real
`GameStateService` (`MovePlayer`, `Shoot`, `MoveObstacles`, `ResolveSwarm`) and the real `SnapshotBuilder` and `GameJsonOptions`, 60 ticks a
second. The snakes have a mass of 400, circle, shoot every third of a second and cannot be bitten, so the swarm holds its number round them
(the cap and the target were raised to the number measured, and the spawn rate made high, for the measurement only). 15 simulated
seconds to fill and settle, then 60 measured. Only `ResolveSwarm` is timed (shots on the swarm every tick, the step every second tick); the
bytes are those of the snapshot of each person (its screen of 1067 x 600, the client's zoom, and the margin of 250) with `en` and without
it. The first run of a process is left out (the code is still being compiled then: it read up to twice these numbers).

| Alive | People | Swarm per tick (average) | One step, p50 / p99 | Allocated per tick | `en` per snapshot per person | Whole snapshot per person | Writing `en`, per person per second |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 100 | 1 | 20 to 36 us | 39 to 68 / 60 to 96 us | 0.4 KB | 0.6 KB | 1.7 KB | 0.2 to 0.5 ms |
| 300 | 1 | 62 to 90 us | 113 to 133 / 167 to 588 us | 0.8 KB | 1.7 KB | 2.7 KB | 0.7 to 1.0 ms |
| 500 | 1 | 94 us | 185 / 226 to 248 us | 1.1 KB | 2.9 KB | 3.8 KB | 0.8 ms |
| 100 | 4 | 33 us | 63 / 88 to 92 us | 0.4 KB | 0.26 KB | 3.1 KB | 0.13 ms |
| 300 | 4 | 77 to 79 us | 150 to 153 / 189 to 216 us | 1.0 KB | 0.79 KB | 3.4 KB | 0.29 ms |
| 500 | 4 | 128 us | 246 / 306 to 321 us | 1.5 to 1.9 KB | 1.3 KB | 3.9 KB | 0.47 ms |

Against the estimates above:

- **Server time: the average per tick is what was estimated** (25, 70 and 120 us for 100, 300 and 500; measured 20 to 36, 62 to 90 and 94 to
  128). **One step costs about twice the estimate** (22, 66, 110 us estimated; 40 to 68, 113 to 153, 185 to 246 measured): the 2x "for piles
  and cache" of the estimate was needed in full, on the step itself. At 300 the swarm is under 0.1 ms a tick on average and 0.2 ms at its
  99th percentile, against the 0.9 ms p50 of a full public room: **a survival room is still cheaper than a public one**, as estimated.
- **Bytes: the estimate was right for one person and too high for co-op.** Alone, `en` is 0.6, 1.7 and 2.9 KB a snapshot (estimated 0.7,
  2.0 and 3.3), about 15% under. With 4 people the swarm is split between their screens, so each gets 0.26, 0.79 and 1.3 KB, a third to a
  half of the estimate, which counted every enemy as near the one player.
- **Garbage: the estimate was wrong.** The swarm's arrays allocate nothing, but a tick still allocates 0.4 to 1.9 KB: the food each dead
  enemy leaves (an object, as every food), the enumerators of the dictionaries of players and shots, and the list of a few shots spent.
  In the measurement the snakes ram enemies all the time and the swarm is refilled at once, so it is high; in play it is less. It is small
  next to the 67 MB a second of the typical room of [research/PERFORMANCE.md](research/PERFORMANCE.md).
- **Writing `en`** for one person is 0.2 to 1.0 ms a second (estimated 0.1, 0.28 and 0.47 ms): right in co-op, up to twice the estimate
  alone, where more of the swarm is on the one screen.

Not measured yet: the client (300 sprites a frame) and a phone, which the build plan wants with the F3 meter
([PERFORMANCE.md](PERFORMANCE.md)) before step 2.

### How the server moves them cheaply

- **No path finding.** An enemy walks straight at the **nearest snake head** (the short way round the wrap, among at most 4 heads),
  turning at a fixed rate (so the Gnat's zig-zag and the Wisp's circle are a sine and a distance, not a plan). The map has no walls here
  (the maze is off), so the straight line is the path.
- **Separation with a grid.** `FoodField` already keeps foods in cells of 160 units; the swarm gets its own grid with a cell of 48 (twice the
  biggest ordinary enemy), rebuilt each step from the arrays, so an enemy pushes away from the few it overlaps instead of the swarm
  folding onto one point. The Mites and Gnats that bite break at the touch, which also keeps piles short.
- **Contact** is a distance test against the heads and the body points (`PointPath`, already a flat array with a box,
  `SnakeCollisionRules`' way): only enemies inside the box of a body are tested against its points.
- **The room does not wake up for nothing**: with no person in the room there is no swarm step, as today's loop skips an empty room.

### On the client

The renderer draws each kind from a **pre-drawn pixel sprite** on an off-screen canvas (a few frames each), so 300 enemies are 300
`drawImage` calls: about 0.5 ms on a desktop and 2 ms on a phone by the ratio in
[research/PERFORMANCE.md](research/PERFORMANCE.md) (to be measured with the F3 meter, [PERFORMANCE.md](PERFORMANCE.md)). Past 150 enemies on screen
the farthest are drawn as one coloured pixel block. Parsing writes `en` into **typed arrays kept between snapshots** (no object per
enemy), and the blend between two snapshots walks the two id-ordered lists once (a merge), with no `Map` and no garbage. A **low detail**
switch in `SetView` (set by the same rule as the other performance switches, `render/perfSwitches.ts`) asks the server to drop the margin
tier and cap the sent enemies at 120.

## 7. What it touches

### Game server (`Domain.Game`, `Library.*`, `Application.Game.Server`)

| Add | Where |
| --- | --- |
| `SurvivalOptions`, `EnemyKindOptions`, `EnemyBiteOptions` (every number above, validated) | `Domain.Game/Rules`, bound from `appsettings` (`SurvivalConfiguration`) |
| `WaveRules` (pure: target alive, spawn rate and mix at `t` for `n` people), `RunLevelRules` (xp curve, the draw of cards) | `Domain.Game/Rules` |
| `SwarmState` (the arrays), `SwarmGrid` | `Library.Commons.Game.Domain/Entities`, `Domain.Game/Entities` |
| `SwarmRunner`, `SurvivalDirector`, `SurvivalRun` (per room: waves, calm, level, end) | `Domain.Game/Services`, called from `GameWorkerService.ProcessRoomAsync` next to `_turrets.Update` |
| `GameStateService.ResolveSwarmHits` (shots, rams, Pulse, Thorns, bites, drops, xp), next to `ResolveBossHits` and `ResolveVaultHits` | `Domain.Game/Services`, and one line in `RoomSimulation.StepAsync` |
| `PerkEffect.Pulse`, `PerkEffect.Thorns` and their reading in `PerkRules` | `Domain.Game/Rules` |
| `SnapshotEvent.En`, `Sw`, `Ek`, `Run`; `SnapshotBuilder.ToEnemies` and the cull in `ForViewer` | `Library.Commons.Game.Server`, `Application.Game.Server/Services` |
| Hub: `ChooseCard(offerId, index)`; events `CardsOffered`, `RunEnded` (with the summary) | `GameHub`, `IGameHubSendEvents` |
| `RoomGameplay.Mode` (wire key `mode`, value `survival`) | `Library.Commons.Game.Domain/Entities/RoomGameplay.cs`, `RoomNames`, `RoomsService.CreateRoom` (capacity 1 to 4, no bots, events off, food floor) |

| Change | What changes |
| --- | --- |
| `IGameState` and `GameState` | `Swarm`, `Run`, both nullable and `JsonIgnore`, like `Boss` and `Vault` (and every fake of `IGameState` in the tests) |
| `TurretRunner` / `WorldBoss` | the Warden is a boss that moves and summons (a `Walk` step and `Summon`); the **turret itself is unchanged** |
| `FoodGeneratorWorkerService` | the floor of foods for a survival room (the one place it reads `FoodsFor`) |
| `GameStateService.ResolveSnakeCollisions` | skipped between snakes of a survival room |
| `GameStateService.ReportStats` / `LifeStats` | the report carries `mode`, `waves`, `bosses`, `partySize`, `victory` |
| `BotRunner` | **must do nothing** in a survival room (`InPrivateRooms` or a host's `bots` must not apply): one condition, with a test |

### Manager (`Application.Manager.Api`)

| Add or change | Where |
| --- | --- |
| `mode` in `POST /rooms` and in the room created, the heartbeat and `GET /rooms/code/{code}` (an invite page that says "Survival") | `Rooms`, `JoinController`, `RoomGameplay` on the wire |
| `GET /gameplay/toggles` says `modes: ["survival"]` so a site that is not told offers none (as `bots` does) | `Gameplay` |
| `SurvivalRules` (coins and experience of section 5) next to `CoinRules` and `XpRules`; the stats report picks them by `mode` and skips the normal counters | `Accounts/Cosmetics.cs`, `Accounts/Progression.cs`, `Accounts/StatsContracts.cs` |
| New `StatKeys`, achievements (six) | `Library.Commons.Game.Domain/Entities/Achievements.cs`, `AchievementCatalog` |
| Survival boards (*solo*, *co-op*, each *all* and *today*) and `GET /leaderboard/survival` | `LeaderboardService`, `ScoreBoard`, `ScoreIntake` |
| `GET /rooms/summary` | a survival room counts in `rooms` and `players` totals but is never in `list` (it is private) |

### Client (`Application.Ui`; `Application.Ui.Angular` is left alone)

| Add or change | Where |
| --- | --- |
| `en`, `sw`, `ek`, `run` on `GameSnapshot`; parse into typed arrays | `types/game/index.ts`, `game/snapshot.ts` |
| the merge blend of enemies | `render/snapshotBuffer.ts` |
| `render/enemies.ts` (sprites per kind, atlas, hit flash, pops, LOD) and its call in `pixelRenderer.ts`; the compass arrows | `render/` |
| `SurvivalHud.vue` (wave, time, level bar, compass), `CardPicker.vue` (3 big cards, keys, controller, gaze dwell), a survival block in `SessionOverlay` and the summary | `components/game` |
| `game/survival.ts` (labels, card texts), texts en and pt, sounds (`SOUND.md`: a bite, a Warden volley, a level up, a card, a wave) | `game/`, `i18n`, `audio` |
| **Play survival** button and a **Survival** switch in the create-room dialog; the third card of the lobby for the boards; the line in the public description and in [ITCH.md](ITCH.md) | `components/lobby`, `views` |
| a **low detail** flag in `SetView` | `composables/useGameConnection.ts`, `render/perfSwitches.ts` |

### Stays untouched

The normal room's loop and rules, `SpawnRules`, `MassDamageRules` (reused, not edited; the bites live in their own options), the turret and the
vault, the disguise of the snakes of public rooms and everything that makes it (`BotRunner`, `BotBrain`, `BotIdentity`,
`BotAccounts`, `BotCareer`), the cosmetics shop, the normal leaderboard and normal stat counters, the orchestrator, `Application.Ui.Angular`.

### Database

**No migration is needed for the first release.** New stat keys are rows of `stat_values` (key and kind are free text); card rewards use
the existing `rewards` catalog; the new perk effects are names in `perk_effects`; `SurvivalOptions` live in `appsettings` first. **To verify in
step 5:** that `scores.period` is free text with no length limit or check that refuses names like `survival.solo.all`; if it is not, a small
migration (`SurvivalBoards`) is the only one. Later, editing survival from the admin page (kinds, curve, cards) would add a table like
`world_event_*` (one row), with the migration written and not applied, as the others ([DATABASE.md](DATABASE.md)).

## 8. Build plan

Every step ends in something that runs and can be played or measured. Sizes: S is a few hours in a few files, M a day or two, L more.

| # | Step | Ends in | Size |
| --- | --- | --- | --- |
| 1 | **A swarm of Mites in one room.** `mode = survival` on a room (by the room's gameplay, from a dev link; no UI), `SwarmState` and `SwarmGrid`, the director with the curve of section 3 (Mites only), steering and separation, bites, shots and rams killing, drops, the flat `en` list and the client drawing sprites, death ends the run. No levels, no rewards, no boss, no manager change. **Includes the benchmark**: the throwaway program of [research/PERFORMANCE.md](research/PERFORMANCE.md#how-it-was-measured) at 100, 300 and 500 enemies, and a phone check with F3. | **Playable** in a local run ([LOCAL_DEV.md](LOCAL_DEV.md)), and the estimates of section 6 replaced by numbers | M (the biggest risk is in it: the format and the grid) |
| 2 | **All kinds and waves.** Gnat, Husk, Wisp, Cell; the table of section 3, party scaling, the cap and the ring, the Gnat pack warning, the compass, the run HUD, the end screen. | a 10-minute run with the real mix | M |
| 3 | **Levels and cards.** Run xp, `CardsOffered` / `ChooseCard`, `CardPicker` (with gaze dwell), cards made of catalog rewards, `Pulse` and `Thorns`, crates. | a run that gets stronger, tuned by a few playthroughs | M to L (the UI and the hub are most of it) |
| 4 | **The Warden and co-op.** The walking boss with its volleys and summons (and its catalog reward), the final one and victory, **keep going**, co-op by invite for 2 to 4 with the party scaling and teammates passing through each other. | a full run, alone and with friends | M |
| 5 | **Rewards and records.** The `mode` in the stats report, `SurvivalRules`, the stat keys, the boards and the lobby card, the six achievements, the death screen with coins and experience. The check of `scores.period`. | a run that pays, and a board | M |
| 6 | **Door and polish.** The **Play survival** button and the create-dialog switch, texts en and pt, sounds, the public description and [ITCH.md](ITCH.md), a low detail flag, a pass on a real phone, telemetry of where runs end (a histogram of minute of death, to tune the curve), and the admin page for the options if wanted. | on the site | M |

### Step 1 as built

- **Way in, for testing only:** open the site with `?survival` (for example `http://localhost:5143/?survival` in a local run,
  [LOCAL_DEV.md](LOCAL_DEV.md)); the tab keeps it (`game/survivalDev.ts`, read at startup) until `?survival=off`. **Create private room**
  then shows a **Survival (test)** switch, on, which hides the bots and sends `mode: survival` with the room. Nothing on the lobby.
- **A survival room** is a private room whose gameplay says `"mode": "survival"` (`RoomGameplay.Mode`, any other value or none is the
  normal game). It takes 1 to 4 people (none said: 4) on the small map (2280 x 1320), has **no bot snakes of either kind** (`Bots` is 0 in it
  whatever is asked, `BotRunner` never runs there), **no world events**, and its mode is fixed when it is made (the admin's **Configure**
  cannot change it either way). A snake is born there with a mass of 60.
- **The swarm** (`SwarmState`, `SwarmGrid`, `SwarmRules`, `SurvivalOptions`, `GameStateService.ResolveSwarm`): Mites only, with the numbers
  of section 2 and the curve of section 3 (target and spawn rate, party share, cap 300); shots hit it every tick, it moves every second tick.
  Bites cost 2 mass on the body (armor counts), at most one every 150 ms a snake, never while it cannot be hurt; the last mass kills, an extra
  life saves. A head ram (1, boosting 3) kills a Mite before it bites, so **a Mite never bites a head**. A killed Mite leaves food of 2; a
  Mite that bites leaves none. With nobody alive the run is over; a snake born with nobody alive begins a new one.
- **A survival life counts for nothing** yet: its stats and best mass are not reported (no board, no coins, no experience), so nothing of it
  mixes with the normal game until step 5.
- **The wire:** `en` as in section 6, without `ek` and `sw`. **The client** keeps the enemies (`game/swarm.ts`, `SwarmKeeper`: dropped after
  5 snapshots without word, carried on along their motion for up to 2), blends them in `snapshotBuffer`, draws each Mite as one stamp of a
  4 x 4 sprite made once (`render/enemies.ts`), and the HUD says how many it knows of ("Swarm: N").
- **Not in it:** no hit point scale over time (a Mite always has 1), no food floor (the room has its usual foods), no `ek` (a Mite shot dead
  stays on screen for up to 5 snapshots, about 170 ms), no compass, no run HUD or end screen beyond the usual death screen.

- **MCP:** the manager's MCP server shows a room's `mode` in `rooms` and the defaults of `SurvivalOptions` in `survival_settings`, read only ([MCP.md](MCP.md#survival-mode-through-mcp)); nothing here is administered yet.

A reasonable first release is steps 1 to 4 behind the dev link, then 5 and 6. If time is short, **steps 1 and 2 alone already are a mode**
(no rewards, no board): a lobby button and a mode that does not pay.

## 9. Decided

The owner accepted every recommendation that was an open question here:

1. **Party:** solo or co-op up to 4, by invite only. No public survival queue.
2. **A dead friend does not come back** in the first release: dead means out and watching. A revive may come in a later release.
3. **The run ends and pays at the final Warden.** **Keep going** is offered after it, for the board only (no more coins or experience).
4. **Survival kills and foods are kept apart** from the normal stats, titles and achievements; survival has its own stats and achievements.
5. **Guests may play**, earn nothing and are on no board, as in the normal mode.
6. **Choosing a card never pauses the game.**

## 10. Risks

| Risk | What could go wrong | What the design does |
| --- | --- | --- |
| **Balance against the normal mode** | A mode that pays better or that makes the normal one look dull. The mass economy here is richer (enemies drop mass), so a snake could snowball and win at 12 minutes without risk. | Own rules and caps (section 5) and no mixing of stats. The snowball is checked in step 3 with two numbers kept in logs: mass at death, and mass at each wave. The lever, if needed, is the hit point scale by the **strength of the party** (a rich snake meets tougher enemies), and the 6 perk limit. Survival is a place where **strength grows**; the normal game is where it must not. |
| **Farming** | Quit and restart runs for coins; sit in a corner for time; coil-and-wait with Thorns; many accounts. | 90 seconds minimum, idle seconds not counted, a per-run cap of 40 coins and 400 experience, the daily bonuses once per day for any mode, the swarm **recycles** to the ring and the Mites **bite and break** (a corner-sitter gets 6 bites a second). No coins for enemies or foods. If it is still too generous, a daily cap on survival coins is the next lever, and it **would need a column** (the day and the amount), so it is held back. |
| **Performance on phones** | 300 sprites a frame; the 100 KB a second; the blend. | The format and the tiers of section 6, the LOD past 150, the low detail flag, the cap of 300, and a phone check in step 1, **before** any other step builds on it. The swarm does not come in the lobby or in normal rooms, so nothing else gets slower. |
| **Server load of many runs** | Hundreds of small rooms at once. | A survival room at 300 enemies costs about 1 ms of CPU a second per person, less than a public room; the rooms close 60 seconds after the end. The room cap per game server (`RoomsConfiguration`) is the guard. |
| **Anything that could reveal the disguised snakes of public rooms** | The public game never says that some snakes are not people, and a player must never be able to tell one from the other. A new mode is a new place to make a mistake. | **(a)** Survival rooms never have the snakes that fill public rooms, and a host's open `BOT_` snakes (private rooms) are **refused in a survival room** (the dialog does not offer them, the server ignores them): no teammate that is not a person in this mode. **(b)** An enemy is not an `IPlayer`, has no `bot:` id, no name, is not in the ranking or in any count of snakes or people (the `snakes` and `players` of the lobby), so nothing here **looks like** a snake that is not a person. **(c)** The survival boards and stats exist only for people; no snake of the disguised kind plays survival, so their accounts have none of these stats. A player who looks at profiles may notice that some accounts that play a lot have no survival run, but so do people who never tried it: **no field was added that tells them apart, and none must be** (do not extend `BotCareer` to play survival, and do not fake survival stats for them). **(d)** The player text of the mode never names them (the strings are "Survival", "Wave 7", "Level 12", "Choose a card", "The Warden is coming"). **(e)** The Warden and the swarm sound and look the same in every room, so a recording of a survival run tells nothing of the other mode. |
| **Accessibility** | Eye control cannot aim and choose quickly in a swarm. | The card picker is gaze dwell on big targets with a longer window on request, the unpicked card is taken, the abilities are used by themselves for eye control as today ([PERKS.md](PERKS.md#cooldown-perks)), the swarm compass says where to go, and auto-fire is a card that the first levels offer often. |
| **A run too hard or too easy** | The curve is a first guess. | One options class, a histogram of the minute of death (step 6), and the admin page for the numbers if wanted. |
