# Game Design: Damage Model and Server Loop

Status: built. Sections 6 to 8 keep the record of how the server loop was planned and built. All numbers are starting values, kept in one
options class each and tuned by playtest.

## 1. Vocabulary

| Term | Meaning |
|------|---------|
| mass `m` | Float. Fruits eaten and not yet spent. Source of truth for size, boost and shoot. |
| length `L` | Body segment count = `S0 + floor(m / F)`. `S0` = initial size (5), `F` = mass per segment (1). |
| segment | One body part. The head is the last of the path (tail first). A segment has no hit points of its own: the snake's mass is its life (section 3). |
| shot | Projectile fired by a snake. Costs `c` mass: 1, or 0.5% of the shooter's mass if that is more (section 2). |

## 2. Economy (fruits)

- Eat fruit of value `v`: `m += v`. Mass is life, so eating is also how a snake heals (section 3).
- Boost: while held and `L > S0`, spend `b` mass per second (start 2.0). Speed multiplier `x1.8`. Stops when `L == S0`.
- Shoot: cooldown 250 ms. Not allowed with no mass. **Each shot of a volley costs 1 mass, or 0.5% of the shooter's mass rounded down, whichever is
  more** (`ShotCostRules`; `SnakeRulesOptions.ShotCostMass = 1`, `ShotCostShare = 0.005`). The price is worked out once per volley, from the
  mass before it fires; a volley of `n` shots costs `n` times that, and every volley of a burst pays the same way (none is free). A snake fires
  **only the shots it can pay for**: with mass for 2 of its 3 shots it fires 2, laid out as a volley of two; with mass for none it does not
  fire, and the pull of the trigger costs nothing and starts no cooldown. A burst ends when the snake cannot pay for one shot. Mass never
  goes below 0. Free shots (`FreeShots`: a power-up, or a perk's script) stay free and fire the whole volley. Shooting still ends the
  protection a snake is born with (section 5a). The more a snake has, the more each shot costs it, so a big snake with a triple shot does not
  shoot for next to nothing.
- Shooting spends mass, which is consumed. **Boosting leaves half of what it spends behind the tail, as food** in the snake's own colour
  (`SnakeRulesOptions.BoostTrailShare = 0.5`, 0 to 1; 0 leaves no trail). What is owed is kept as a fraction per snake
  (`IPlayer.BoostTrailOwed`, never sent to clients) and a pellet of whole mass drops, at the tail, whenever at least 1 is owed; it starts
  again when the snake dies or is born. A free boost (a sugar rush) spends nothing and leaves nothing. The pellet is dropped whatever the
  room's food limit, like the mass a hit takes (the limit only slows the food the room makes). Half, not all, so that a snake cannot boost
  in circles for ever eating its own trail: a round trip always loses mass.
- These numbers (shot cost, cooldown and range, boost speed, cost and trail, turn rate, size, spawn protection: every `SnakeRulesOptions`
  setting) are the defaults; an admin tunes them live, from the next tick, on the admin Rules tab or with the MCP tool
  `change_game_settings` (keys `snakeRules.*`, docs/research/CONFIG_ENGINE.md).

Worked examples (a shot costs `max(1, floor(mass x 0.005))` at the mass before the volley):

| Mass | One shot | Double (2) | Triple (3) | Burst of 3 volleys, one shot each |
|------|----------|------------|------------|-----------------------------------|
| 50 | 1 | 2 | 3 | 3 (1 + 1 + 1) |
| 400 | 2 | 4 | 6 | 4 (2 at 400, 1 at 398, 1 at 397) |
| 2000 | 10 | 20 | 30 | 28 (10 at 2000, 9 at 1990, 9 at 1981) |

A snake with mass 2 and a triple shot fires 2 shots and ends with 0. A snake of 50 that boosts for 10 seconds spends 20 mass (2 a second,
`BoostTicksPerMass = 30`) and leaves 10 pellets of 1 behind its tail: at most half comes back, however it runs. With the efficient-boost
perk (`BoostLengthFactor` 1.5) one mass lasts 45 ticks, so the same 10 seconds spend 13 and leave 6 pellets (with half a mass still owed).
- Death (a hit that takes the last of `m`, or finds none, or the head running into a body): all of `m` drops as pellets around the body, spread along its segments. Pellet count capped (for example 40): pellet value = `m / count`, so food entities stay bounded. Killer gets nothing automatically; they must collect.

## 2a. Length, width and size

- A snake grows one segment per `massPerSegment` of mass **up to its full length**: **half the width of its room**, the head included,
  with `maxLength` (192 segments, half the width of the full map) as the ceiling (`SnakeRulesOptions`, `SnakeSizeRules.TargetLength`
  with the room's limit from `RoomSizeRules.SnakeLengthLimit`). A room for fewer people has a smaller map ([ROOMS.md](ROOMS.md#the-map-of-a-room)),
  so its snakes stop sooner: 76 segments in a room for two, 100 for eight, 140 for sixteen. Past it the mass it eats makes it no longer: a
  huge snake does not cover the screen.
- It gets **wider** with the square root of its mass, up to `maxWidthScale` (6 times a new snake, at a mass of 2500), and a wider snake
  is easier to hit.
- Its **size** is what the damage rules compare, the `Ls` and `Lt` of section 4: its segments while it can still get longer, and from its
  full length on the length its mass would give it with no limit (`SnakeSizeRules.SizeOf`). So a snake at full length goes on
  getting tougher as it eats: a smaller share of its mass lost to a hit (section 4).
- A segment of a snake at full length **holds more mass**: its mass spread over its body segments (`SnakeSizeRules.SegmentMass`).
  That is what a strike costs it for each segment it reaches, and what the stat of segments broken off counts a shot's mass by
  ([ACHIEVEMENTS.md](ACHIEVEMENTS.md)). A snake at full length that loses mass gets thinner first, and shorter only once its mass is under
  what its length needs.

## 3. Mass is life

A snake has one life: **its mass** (`IPlayer.Score`). There are no hit points per segment (there were until 2026-12-01, see the
decisions in section 7). Everything that hurts a snake takes mass, everything that heals it gives mass, and a snake whose mass runs out
by a hit is dead.

- **Eating** is gaining life, and nothing else: a fruit of value `v` adds `v` to the mass.
- **A hit** (a shot, a strike, a mine, the zone) takes mass, which falls as food where it hit (section 4).
- **A shot that takes the last of the mass kills, by that shot.** So does any shot on a snake that has no mass left (a new snake, or one
  that spent it all), and so does a strike of lightning or a meteor on the head. A strike on the body and a mine never kill; the zone
  kills a snake left with no mass at its next payment ([WORLD_EVENTS.md](WORLD_EVENTS.md)). A snake born a moment ago cannot be hurt for 3 seconds (section 5a). An extra life saves a snake from a hit that
  would kill it, once for each life, keeping half of the mass it had before that hit ([PERKS.md](PERKS.md#extra-lives)).
- **A head that runs into another snake's body dies at once**, whatever its mass (section 5).
- **Nothing is cut.** Losing mass makes the snake shorter from its tail, the way spending it on shots and boosting does; a snake at its
  full length gets thinner first, and shorter only once its mass is under what its length needs (section 2a).
- Nothing turns red and no head cracks: the size of a snake says how much life it has.

## 4. Shot damage

A shot takes a share of the mass of the snake it hits, **about three times as much on the head as on the body**, scaled by the size of the
shooter against the size of the target (`MassDamageRules`, numbers in `MassDamageOptions`, both in `Domain.Game/Rules`, pure and tested):

```
share = min(most, base * (Ls / Lt) ^ 0.5)
lost  = min(mass, max(1, round(max(least, share * mass) * factor)))
```

| Hit | `base`: share between snakes of the same size | `least`: at least | `most`: at most |
| --- | --- | --- | --- |
| Body | 8% | 3 mass | 20% |
| Head | 25% | 10 mass | 60% |

- `Ls` and `Lt` are the **sizes** of the shooter and the target (section 2a, `SnakeSizeRules.SizeOf`): their segments, and from full
  length on what their mass would make of them, so a snake at full length that keeps eating keeps getting tougher. A new snake is 6, and
  so is the turret, whose shots hit as a new snake's.
- `factor` is what the target's perks spare it (`PerkEffects.DamageFactor`: armor, a script's `damageFactor`), for the body and the head
  alike, never below a fifth. It lowers the least a hit takes too, so armor can keep a small snake alive through a hit that would have
  taken its last mass.
- The mass taken **falls as food where the shot hit**: on the stretch of body around the segment it hit (by the head for a hit on the head),
  as many segments as the mass fills, in at most 40 pellets (`DeathDropRules`). Then the snake is shorter, or thinner (section 3).
- A hit that takes all the mass left, or finds none, **kills**: the snake dies and all its mass falls along its body, as in any death.
- The numbers are the starting values, one place to tune them (`MassDamageOptions`, validated: shares from above 0 to 1, the most never
  under the base, minimums not negative). A `HeadMaxShare` of 1 lets a big enough shooter kill with one hit on the head. They are tunable
  live, from the next tick, on the admin Rules tab or with the MCP tool `change_game_settings` (keys `massDamage.*`).

**Worked examples** (sizes in the full room: a snake of mass `m` that has grown into it is `6 + m`; the shots to kill count the target
getting smaller as it is hit, the shooter as it is):

| Shooter | Target | First hit on the body | Hits on the body to kill | First hit on the head | Hits on the head to kill |
| --- | --- | --- | --- | --- | --- |
| 20 | 20 | 3 (8% is 1.6, the least is 3) | 7 | 10 (25% is 5, the least is 10) | 2 |
| 200 | 200 | 16 | 24 | 50 | 7 |
| 2000 | 2000 | 160 | 34 | 500 | 10 |
| a new snake (0) | 2000 | 9 (0.44%) | 381 | 27 (1.4%) | 120 |
| 2000 | 20 | 4 (the most, 20%) | 7 | 12 (the most, 60%) | 2 |

A new snake cannot shoot at all, having no mass to spend: the fourth row is what any very small snake does to a huge one.

### Head hits, range, and what a shot reaches

- **Range.** A shot flies `shotRange` world units (900: two seconds of flight, the length of 60 segments) and is gone, from a snake
  or from the turret. The world wraps for it as for a snake: a shot that leaves on a side comes back on the other
  (`ShotRangeRules`, `SnakeRulesOptions`). Before it had a range a shot ended at the edge, so a snake by the edge could not shoot across it. What a snake has may add to the range of its
  shots (`PerkEffects.ShotRangeFactor`; nothing sets it yet, it is there for the skills of [PROGRESSION.md](PROGRESSION.md)), but never
  past `maxShotRangeFactor` times the base (2, so 1800 units). **And never past 40% of the smaller side of the room**
  (`RoomSizeRules.ShotRangeLimit`), whatever adds to it, so a shot never comes round the world at its shooter: 1296 on the full map (the
  base 900 is under it), 528 in a room for two, 672 for eight ([ROOMS.md](ROOMS.md#the-map-of-a-room)). The turret's shots too.
- **The body shields the head.** A shot is spent on the first part of a snake it reaches: of the segments it touches, the one nearest
  to where it was a tick before (`BodyShotRules.FindHit`, `cameFrom`); the head only wins a tie. So a snake coiled round its head
  takes the shot on its body, which costs it a third of what the head would.
- A **piercing** shot is not stopped: it hits the body of a snake once, goes on, and can still hit its head, once.
- Lightning and meteors on a head take what a shot of a new snake on the head would, less the snake's event resistance, and kill when that
  is the last of its mass ([WORLD_EVENTS.md](WORLD_EVENTS.md)). On the body they cost the mass of the segments they reach.
- A snake just born cannot be hurt for its first 3 seconds, unless it shoots (section 5a).
- Friendly fire: a shot never hits its own shooter.

### Healing

Healing gives mass, never more than that: there is no most a snake can heal to.

- **Regeneration** (a perk, a power-up, a script's `regenPerSecond`) gives `points * 0.05` mass a second, the parts adding up until they
  make a whole one (`MassDamageRules.RegenerationPerSecond`, `IPlayer.RegeneratedMass`). The built-in perk has 3 points: 0.15 a second,
  9 a minute, far less than eating; tier III, 18 a minute.
- **A heal pulse** (the cooldown perk, and a script's `heal` from `onEat` or `onKill`) gives at once what a hit on the body by a snake of
  the same size would take, once for every 40 points (`MassDamageRules.HealMass`): the built-in 60 points give one and a half such hits,
  at least 5 mass, 24 to a snake of 200, and never more than 40 (`healMost`): a heal answers a hit, it is no way to grow, and without the limit a snake of 2000 would get 240 every 25 seconds.
- **A mend** (a reward) gives at once what a hit on the head by a snake of the same size would take (`MassDamageRules.MendMass`): a
  quarter of the mass, at least 10.

### On the wire

The snapshot sends no health (`health` is gone from each snake). A client from before reads a server that sends none as a snake in full
health; a client of now ignores the `health` a server from before still sends. A hit is told as `DamageDealt` with the mass it took
(`hit`), or with all the snake had when it killed (`kill`); `broke` is no longer sent.

### On the HUD

- **The life bar** sits at the bottom centre, right above the perks (`LifeBar.vue` inside `BottomDock.vue`, which holds the bar and the
  perk list, `PerkList.vue`, as one block). It is a small pixel bar with the mass as a number next to it, shown from the first second of
  a life, with no perk yet as well, and it lets touches through, so on a phone it never takes the thumb of the stick; on a narrow screen
  the block stays between the leave button and the round buttons of the touch controls. It measures the mass against the most this life
  has had (`game/lifeBar.ts`): green while most of it is there, amber under 40% of that best, red at 10 mass or less (one shot on the
  head may be the last), `role="meter"` with the label "Life". It used to be a thin line in the player panel, which no longer has it.
- **The tally of this life** sits in the player panel at the top left, under the score (`LifeTally.vue`, `game/lifeTally.ts`): a small icon
  and number each for **snakes killed**, **turrets brought down**, **vaults opened**, **prizes taken** and **bounties claimed**, in that
  order. A counter shows only once it is above zero, so a new life starts with a clean HUD, and its number pops when it goes up (not
  with `prefers-reduced-motion`). The death screen shows the score only, so there is nothing for it to agree with.
- The server counts it (`GameStateService.TallyOf`, kept with the rest of the life of each snake, with an account or without, and gone
  when the life ends) and the client only shows it. A turret and a vault count for the snake whose shot was the last; a prize is a food of
  kind prize (the prize of the maze among them); a kill counts as a kill of the stats does, and the bounty comes with its kill.
- **On the wire**, `me` in the snapshot a player is sent: `{ k, t, v, p, b }` for kills, turrets, vaults, prizes and bounties, each key
  left out while it is zero and the whole object left out while all are, so a snapshot of a snake that has done nothing is byte for byte
  what it was. It is put in the snapshot of the player it is about after it is cut to its view (`SnapshotBuilder.WithTally`), never in
  the one of the room and never about another snake, so it cannot tell a bot from a person. A client from before ignores it. At most
  about 35 bytes (`"me":{"k":9,"t":9,"v":9,"p":9,"b":9}`), and nothing for a snake that has done none.

## 5. Collision rules (non-shot)

- Head vs another snake's body segment (any index >= 1): head owner dies.
- Head vs own body: ignored (slither rule). Revisit if it feels odd.
- Head vs head: both die. Deterministic and simple; tie-break by length is the alternative.
- Head vs fruit: eat. Fruit pickup radius slightly larger than head (+50%) for feel and for eye control.
- World edge: wrap-around today. Slither kills at the edge. Decision needed; wrap is easier for beginners and for eye control.

## 5a. Being born

A snake used to be born at a random point of the room with a random heading, and now and then it died at once: on another snake's body,
outside a closing safe zone, under a strike. Now every snake, a person's or a bot's (open `BOT_` ones too), is born through one rule,
`SpawnRules` (`Domain.Game/Rules`, pure and tested), called by `GameStateService.CreatePlayerInRoom` once per join.

- **Where.** 32 or more spots are drawn, one at a random place in each cell of a grid over the room (7 x 5 on the smallest map, 8 x 4 on the
  full one), so no part of the room is missed; while a safe zone is on, 8 more inside the circle it will end at. A spot is **clear** when:
  - it is at least the **snake clearance** from every segment of every living snake, plus half the width of that snake and of a new one
    (a snake up to 6 times as wide is owed that much more room). The clearance is 20 heads (300 units, over a second of travel), or a
    quarter of the side of the square each snake would get if the room were shared out evenly, whichever is less, and never under 4 heads
    (60): 300 in any room with few snakes, about 155 in the smallest room with 30 snakes in it;
  - it is well inside the safe zone, while one is on: 10 heads (150) inside its edge now, or half its radius if that is less;
  - it is out of every strike about to fall, the blast of every mine, the turret and the vault (half the diagonal of their square), and a
    maze, by their reach plus the new body and two heads (8 heads, 120 units).
- **Which.** Of the clear spots, one inside the circle the zone will end at wins, then the one farthest from the nearest snake; ties (an
  empty room) are drawn. When no spot is clear, the least bad: one inside the zone if any, then the one with the most room to spare from
  its nearest danger. It never fails. Distances are the short way round the world, which wraps.
- **First heading**: of the four directions, never one that lays the new body (behind the head) on another snake, unless every one does;
  then the one with the most free way ahead, up to 24 heads, where a snake, a strike, a mine, the turret, the vault, a maze or the edge of the
  zone ends it; then the one most towards the middle of the zone; then the draw. The body is laid out behind the head, tail first, and
  wraps round the edges (before, it was laid out in front of the head, which then ran over it).
- **Protection at birth** (`SnakeRulesOptions.SpawnProtectionSeconds`, 3, from 0 to 30; 0 is none). For its first 3 seconds the snake
  cannot be hurt: shots (a snake's or the turret's), lightning, meteors, mines and the zone do nothing to it, and maze walls cost it nothing, as for any
  invulnerable snake (`ProtectedUntil`; everyone sees the blinking ring, `prot` in the snapshot). On top of that it is **out of the
  collisions both ways**: running head first into a body does not kill it, and a snake that runs into its body does not die either,
  since nobody could see it coming. It ends **the moment it shoots** (a shot really fired), so it is no cover for an attack; a longer
  protection from something else (a shield, a power-up) is kept. Other protections (an extra life, a shield, the invulnerable power-up)
  work as before: the snake cannot be hurt, and a snake that runs into its body still dies.
- It runs once per join and looks at every snake then; nothing is added to the work of a tick but one comparison per snake in the
  collisions.

## 5c. A life in keeping (lost link, restart)

The owner's wish: "Imagine that I lost connection, or the server closed for maintenance. It would be nice to be able to reconnect to it when it
gets back, maybe in another room, but with my current perks and etc. Same number of points."

**What happened before** (checked in the code, 2026-12-02):

- *A link dropped*: `GameHub.OnDisconnectedAsync` queued a `LeaveCommand`, so the snake left the world at once, its life ended and its stats
  were reported. The page's SignalR client retried (0, 2, 10, 30 s) and on getting back sent `JoinRoom` with its snake's id, but the snake
  was gone: the server answered nothing, and the page sat on a frozen picture saying "connected". (A server only notices a dead link after up
  to 30 s without a word; until then the snake ran on with its last input.) Worse, anyone who knew a snake's id (every snapshot has it) could
  take a living snake over with that same call.
- *The server stopping* (a deploy sends SIGTERM): nothing in the game listened for it; the hub's links closed, each closed link was a leave
  (above), and the pod was given the Kubernetes default of 30 seconds. The page saw its link close and showed an error.
- *Leave*: the life ends; unchanged.

**What is kept** (`KeptLife`, `Domain.Game/Keeping`, a versioned value; `KeptLifeCodec` writes it and reads it back whole or not at all): the
mass and the best mass of the life, the foods eaten (perk progress), the perks it was given and the tiers rewards lifted, extra lives (given
and used), the parts of a mass the boost trail and regeneration still owed, the HUD tally (kills, turrets, vaults, prizes, bounties), the
seconds alive, and for a signed-in snake the stats of its life (`LifeStats.Export`). **Not kept**: where it was and its body (it is born again
the usual safe way, 5a), the power-ups that were running (gone), the cooldowns (they come back ready), the bounty mark (a wanted snake that
leaves ends the bounty, paid to nobody), the scripts' memory. A kept life of a version the build does not know, or with a number no life can
have, is dropped and the player starts fresh.

**A dropped link: the grace.** Unfairness lurks here: if a snake vanished when its player unplugged and came back whole, everyone about to die
would pull the plug. So when a link drops the snake **stays in the world for `keptLives.graceSeconds` (10)**, going straight on (no
steering, no boost), and can be shot and die like any other snake; nobody sees anything special. If it dies, it is dead: the life ends and is
reported as any death. If the page comes back in time (SignalR's own retry, or a fresh join through the manager) it takes **the same snake over
where it is**. Once the grace is over a snake still alive **leaves the world without dropping its mass** (it is not dead) and its life goes
into keeping. A coasting snake gets no protection, so no chain of graces and births can make a snake hard to kill: a snake coming back gets the
normal 3 seconds once, and shooting ends them as usual. A grace of 0 is the old way.

**Taking a snake over needs its key.** A page makes a random key once (`snake.keepKey` in `localStorage`, 32 bytes) and sends it with every
`JoinRoom` (`keepKey`); the server keeps only its SHA-256 per snake. Taking a snake over by its id needs that key; a snake of an older page (no
key) is taken over by its id as before.

**The server going away.** On SIGTERM, `KeepLivesOnShutdown` (stopped before the game loop and the hub) asks each room to put every living
person's life into keeping (`KeepLivesCommand`), hands them to the manager (trying for up to 12 s, the manager may be restarting too), and tells
each player `ServerRestarting { kept }`: "The server is restarting. You will be put back with what you had." Nobody is at fault, so nothing is
lost. The app waits up to 25 s for this (`HostOptions.ShutdownTimeout`); the pod is given 45 (`terminationGracePeriodSeconds`,
`deploy/homelab/values/game-server.yaml`; 30 for the other workloads, the Kubernetes default). A server killed without the signal keeps
nothing; every life already at the manager is a whole row, never half of one.

**Whose it is, for how long, held where.** A kept life belongs to the account when the snake is signed in, otherwise to the device (`d:` and the
hash of its key). The manager holds it (`kept_lives`, [DATABASE.md](DATABASE.md)) for `keptLives.keepMinutes` (10); one owner has at most one
(a newer one ends the older); it is taken once. Bots have no link to lose and keep no life.

**Coming back.** When its owner joins a room again, the game server takes the kept life that may come back there and gives it to the snake
just born there (`ILifeKeeper.ResumeLife`, after the safe spawn and the birth protection), and tells the page `LifeResumed { score, perks }`:
"Back with 240 points and your 3 perks." Where: a life of an open room comes back into any open room (the page asks for the same room first,
then any); a life of a private room only into that same private room while it exists (its host's rules are its own); a survival run is not
kept in this first version. A life that cannot come back where the player joined stays kept until it expires.

**One life.** A kept life sends no report when it leaves; it carries the report it would have made. Taken, the same life goes on (the stats are
resumed with the time away left out) and is reported once when it really ends. Never taken, the manager applies that report when it expires,
so nothing earned is lost. Coins and experience are given per report, so they are earned once either way. If the manager cannot keep a life
(it is down, or has no table), the life ends as a snake that left always did: reported then.

**The page.** On a lost link the HUD says "Reconnecting..." while SignalR retries; when the server says it is restarting, or there is no snake
to take back (`NotInRoom`), or the link is lost for good, the page gets back in through the manager by itself ("Getting you back in..."),
waiting 1.5, 3, 5, 10, 20, then 30 s between tries (5 s first after a restart), and after 3 minutes stops and offers a button. Once back it
says what came back, or once that nothing could.

**Bots cannot be told by it.** A coasting snake is a person's (a bot never drops); that it went straight for a few seconds tells nobody whether
any other snake is a bot, and bots treat a coasting snake as any other. The snake that comes back has a new colour and a new place, as any
new snake.

## 5d. Stepping away on purpose (a pause)

The owner's words: "Imagine that I want to pause. I know it is a multiplayer game, but if I'm playing in my free time and something comes up, I
wouldn't like to lose my progress." It is the third way a life goes into keeping (5c), on the same mechanism.

- **Asking.** A **Step away** button above Leave (two clicks, like Leave; the first says what happens: the snake stays a few seconds, can still be
  hit, then is kept until tomorrow; Leave would end it), or the **P** key (P again calls it off). On a phone the button is there too. The hub
  call is `StepAway` (answer `{ started, reason, seconds }`), `CancelStepAway` calls it off.
- **The countdown, and why it exists.** A pause must not be an escape from a fight. So after asking, the snake **stays in the world for the same
  grace** (`keptLives.graceSeconds`, 10; 10 also when the grace is 0), **steered as before, still able to be shot and to die**; the player's own HUD
  says "Stepping away in 7... keep clear" with a **Stay** button. **Shooting and boosting do not call it off** (decided): the snake is exposed for the
  whole countdown whatever it does, so the countdown is no free dodge, and there is no button that makes a snake vanish under fire. If the snake dies
  meanwhile, it is dead as usual. The countdown is only in the player's own snapshot (`aw`, milliseconds left), never about another snake.
- **Refused, with a plain reason**: while the snake is the bounty's **wanted** snake ("no stepping away while the bounty is on you"; a snake that
  becomes wanted during its countdown stays and plays on); within **`keptLives.pauseCooldownMinutes` (3)** of its last return from a step away
  (kept across a restart), so nobody blinks in and out of the room to shake off pursuers; when its life cannot be kept (a survival run, a guest whose
  browser keeps nothing); and when its owner **already has a life waiting** ("stepping away now would replace it"). The last one cannot happen in
  practice, since coming back takes the kept life; if one appears between the check and the end of the countdown, the newer replaces the older and
  the older's report is applied (nothing is lost silently; tested).
- **Kept longer.** A life put away on purpose is kept **`keptLives.pausedHours` (24)**; one lost to a dropped link or a restart
  `keptLives.keepMinutes` (10). These four are game settings, category Kept lives ([GAME_SETTINGS.md](GAME_SETTINGS.md)). Still one kept life per owner (the account, or the device for a guest), taken once.
- **Once away** the page says "You stepped away: your snake is waiting for you" (`SteppedAway { kept }`) with **Continue** (joins again and takes it
  back) and Back. The snake has left the world: it is in no snapshot, on no minimap and not counted in its room's players.
- **Coming back from the lobby.** The lobby shows its owner "You have a snake waiting: 240 points, 3 perks, kept until Thu 14:00" (`GET
  /kept-lives/mine`, as the account of the device token, else the device by its key in `X-Keep-Key`; only those numbers, never the life) with
  **Continue** (same room rules as 5c; a private room's life goes to that room) and **Start fresh** (two clicks; `DELETE /kept-lives/mine` ends it
  for good and counts its stats once).
- **Abuse, each with a test**: no free dodge (hittable all along, shooting does not cancel); no blinking (3 minutes between a return and the next
  step away); time away is not time alive (the stats resume without it); coins, experience and achievements are earned once (one report per life,
  5c); the room and the minimap stop showing the snake once it left; never while wanted.

## 5b. The minimap

A small map in the HUD, under the player panel (top left; a phone shows it half as big). It is the shape of the room (rooms differ in
size and shape, [ROOMS.md](ROOMS.md#the-map-of-a-room)), 96 pixels on its longer side, and shows:

- **you**: a green square, drawn last so nothing covers it, and a white frame where the screen is (two or four frames where the screen
  goes over an edge, the world wraps);
- **the safe zone**: the circle it has now (filled, light), and, dashed, the circle it will close to; during the warning, when it covers the
  whole room, only the dashed one (where it will close). A circle over an edge shows on the other side too;
- the **turret** (pink), the **vault** (gold), the **prize** (a gold diamond; at the end of the maze while one stands), the **wanted
  snake** of a bounty (red, only while it lives: the HUD already tells everyone of it) and the **area of each running custom event**, in the colour its
  look says (dashed while it only warns), each with the colour its hint in the HUD has;
- **the other snakes, as plain dots.** Every living snake's head, the same dot for all: no name, no size, no score, no mark of a bot or a
  person or of a snake under birth protection. This is new information for a player (a screen only shows what is near it), and
  deliberate: it is what the minimaps of the genre show, so a player can tell where the crowd is and go to it or away from it, and the
  game is better for it. It is kept coarse: see below.

**How coarse.** The server lays a grid of 64 columns over the room (cells are square, 90 units across on the full map, 100 on a
6400-wide one) and sends the cell each head is in, never the place. A dot is drawn in the middle of its cell: it says "about there", and
two snakes in one cell are two dots in one spot. The list is sent about twice a second, so a dot is up to half a second old; the client
keeps the last list and stops drawing it after 3 seconds without news. The cells are listed in order, so the order of the list says nothing of
who is who (the order of the room's players would say who joined last, and bots join in their own way).

**On the wire.** An optional field `mm` of the snapshot ([PERFORMANCE.md](PERFORMANCE.md#the-minimap-list-cost)): the number of
columns, then the cells of the heads from the lowest up, each as the step from the one before; a cell is `row * columns + column`. Built
once for the room for each time it is sent, and the same for everyone in it. Left out of the snapshots in between, and when no snake is
alive; a snapshot without it is exactly what it was before, and a client from before ignores it. A player that joins is sent it with its
first snapshot so the map is not empty. `MinimapHeads` builds it, `MinimapGate` times it.

**Survival rooms.** The swarm is not on the minimap: the enemies a client is told of are only those near its screen (the list is cut
to the view), so there is nothing whole-room to draw from without a new list. Left out on purpose; the dots are the snakes as in any room.

**The switch.** A button next to the details button (bottom left) and the **M** key turn it on and off; the choice is kept on the device
in `localStorage` under `snake.minimap` (`true` by default). It is not drawn at all while hidden, and not while the page is in the
background; it is redrawn four times a second, from what the page already has, never per frame.

**No room option.** A private room's host cannot turn the dots off: that would be a new choice in the room's gameplay, its create dialog,
the toggles endpoint and the `rooms` tool, which is more than the minimap is worth. Everyone who plays sees the same map.

## 6. Server game loop

### Findings in current code (`GameWorkerService`, `GameStateService`)

1. `ProcessRooms` launches one `Task.Run` per player and calls `MoveObstacles` inside it, so every projectile moves N times per tick (N = player count).
2. Score and full `GameState` are broadcast per player per tick (`ScoreUpdated` inside the per-player task, N times). Wasteful.
3. Shared mutable state (`Players`, `Obstacles`, `Foods` dictionaries) is mutated from parallel tasks without locks.
4. Tick cadence is `Task.Delay(TickRate)` after processing, so effective rate drifts with load. No fixed timestep.
5. Collisions: only head vs fruit and head vs projectile. No head vs body. Projectiles kill on any contact. No HP.
6. Movement is 8-direction discrete, one path point per tick, tail removed with `Path.Remove(First())`. Growth only changes score, not length.
7. Death calls `DisconnectPlayer`, which also removes the player, so the client cannot show a death screen with a final state.

### Target design

One loop per room, single-threaded per room, rooms in parallel. Zero locks inside a room because only the loop touches its state; hub methods only enqueue input.

```
fixed timestep: sim 30 Hz (dt = 33.3 ms), snapshot broadcast 15 Hz, accumulator + Stopwatch
(no Task.Delay drift; if behind, run several sims, cap at 5 to avoid spiral)

per sim step (room):
 1. drain input queue          -> set desired direction / angle, boost flag, shoot flag
 2. apply abilities            -> boost spends mass, shoot spawns projectile (cooldown, mass check)
 3. move snakes                -> advance head, shift segments, apply growth/shrink from mass
 4. move projectiles           -> advance, expire by range/lifetime
 5. rebuild spatial hash       -> cell size ~ 2 * HeadSize, rebuilt each step
 6. resolve collisions         -> collect events first, apply after (order independent):
                                  a. projectile vs head       -> takes mass (section 4), kills at none
                                  b. projectile vs body       -> takes mass (section 4), kills at none
                                  c. head vs body / head vs head -> mark kill
                                  d. head vs fruit            -> eat event
 7. apply events               -> damage (mass lost, as food), eats (grow), kills (drop pellets)
 8. spawn food                 -> top up to MaxFoods (fold in FoodGeneratorWorkerService)
 9. every 2nd step: build and broadcast snapshot
```

Why events-then-apply: with parallel or sequential in-place mutation, who dies in a head-to-head depends on iteration order. Collecting then applying makes outcomes order independent.

### Network

- Input messages: `{ angle | direction, boost, shoot, seq }`. Eye tracking client sends gaze angle (continuous), so add angle input next to the 8 discrete directions. Server clamps turn rate per step (`RotationSpeed` already in README config), which also smooths noisy gaze.
- Snapshot: tick id, snakes (id, head pos, segment positions, length; no health since mass is life), projectiles, fruits as add/remove deltas, leaderboard top 10 at 1 Hz. Binary (MessagePack, already supported by SignalR) over JSON.
- Interest management: a public room is 5760x3240 (a private one for fewer people is smaller, [ROOMS.md](ROOMS.md#the-map-of-a-room)), several screens, so a player is sent the snakes, shots and foods of its own view
  (the screen it reported with `SetView`, plus a margin) and not of the whole room. Strikes, mines, the zone, the boss, the vault and the maze
  are few and are sent to everyone. So is `mm`, the heads of all the snakes as coarse cells for the minimap, about twice a second
  ([the minimap](#5b-the-minimap)).
- Foods go out as changes: a client that sends `foodChanges: true` with `SetView` gets every food of its view once (`FoodsUpdated`
  with `foods`), then only what appeared (`add`) and where the ones that went were (`del`: x, y of each). The server keeps what each
  connection was told (`FoodsTold`); changes that pile up behind a slow connection are merged into one message, never skipped. A
  client that does not ask gets the whole list each time.
- What seldom changes of a snake goes out when it changes: a client that sends `snakeChanges: true` with `SetView` gets `id`,
  `name`, `color`, `direction`, `perks` and `pt` of a snake when the snake comes into its snapshots and when one of them changes;
  in between the snake comes without all six (no `id` is how to tell) and the client keeps what it heard, by guid. A snake that is
  not in a snapshot is forgotten on both sides. The server keeps what each connection was told (`SnakesTold`), carries it over
  when a snapshot is skipped for a slow connection, and tells everything again every 150 snapshots (5 seconds). A client that
  does not ask gets every snake in full each time.
- Death event carries final score, then the player becomes a spectator for a respawn prompt instead of being disconnected at death.

### Proposed code shape (follows `/develop:dotnet8`: rules in Domain, recipe-style orchestrator)

- `Domain.Game/Rules/DamageCalculator` and `SegmentHealth`: pure, static-free services, unit tested against the table in section 4 (since decision 7, `MassDamageRules` and `MassDamageOptions`).
- `Domain.Game/Services/RoomSimulation.Step(dt)`: orchestrator, one level of nesting, calls steps 1-8 above.
- `GameWorkerService`: only schedules timesteps and snapshot sends per room. No game logic.
- Snapshots go to each player on its own through `LatestOnlySender`: one send in flight per connection, and only the newest snapshot waits behind it. A player on a slow link skips snapshots instead of queueing seconds of them (the ping, an invoke answered on the same connection, was 17 to 28 s for a 90+ point snake before), and it cannot hold the room's loop back. The size of a snapshot still grows with the snakes (about 5 KB for four snakes of 100 segments); the path of a snake is sent as the tail in tenths then one small step per segment (`pd`), which cuts a 100 segment snake from about 1.3 KB to under 1 KB. Culling by view buys little (a room is about two screens), so the next step, if the link is still the limit, is a binary protocol (MessagePack).
- `IPlayer` gains `Mass`, `Segments` (hp per segment), `Boosting`; `Score` becomes derived (or kills + mass, decision needed).
- Tests first: damage table, heal targeting, order-independent head-to-head, projectile moved exactly once per step. `src/Tests` is empty today, so this adds the first test project.

## 7. Decisions (accepted defaults, 2026-10-17)

1. Segment break: ~~remove that single segment, body closes up~~ ~~since 2026-11-29 a shot that breaks a segment cuts the snake there~~
   since 2026-12-01 nothing breaks and nothing is cut: a snake's mass is its life (decision 7).
2. Head vs own body: ignored.
3. World edge: wrap-around.
4. Head vs head: both die.
5. Movement: free-angle simulation, pixel-art rendering on the client.
6. Leaderboard score: current mass.
7. **Mass is life** (2026-12-01). The owner's words, translated: "Your life depends on how many points you have. A shot on the head does more damage
   and drops more food. But in general, for somebody to die its life has to reach 0. Or else, by hitting its head on the body of an
   enemy." Of the two readings shown, the owner chose one life, the mass. It replaced the hit points per segment (`SegmentHealth`,
   `BodyHealer`, `DamageCalculator`), the cut of a broken segment, the mark on a hurt head and the red of a hurt body. Why: one number to
   read (the size of a snake is its life), a shot always pays the shooter back in food to fight over, and a big snake is worn down
   instead of being cut in two by a lucky run of hits on one segment. The numbers (section 4) are a first guess to tune.

## 8. Suggested implementation order

1. Test project + `DamageCalculator`/`SegmentHealth` (pure, quick, validates the formula; both gone since decision 7, the rule is now `MassDamageRules`). **Done**: `src/Domain/Domain.Game/Rules` (`DamageModelOptions`, `DamageCalculator`, `SegmentHealth`, `BodyHealer`), tests in `src/Tests/Domain.Game.Tests`, section 4 table asserted in tests.
2. `RoomSimulation` with fixed timestep, moving existing behaviors over and fixing findings 1-4, 7. **Done**: `Domain.Game/Simulation` (`FixedTimestepClock`, `RoomSimulation`), `GameWorkerService` now only schedules. Sim step = `ITickRateService.TickRate` (60 Hz today, movement math depends on it), snapshot every 2nd tick (30 Hz), max 5 catch-up steps. Dead players are reported by the step, notified, then removed by the worker. **Input queue done**: `GameHub` direction, shoot, join, rejoin and leave enqueue `IPlayerCommand`s into `IRoomInputQueue`; `RoomSimulation` drains at the start of each step (FIFO, cap 256 per drain). Join, rejoin and leave hub calls await the command result (3 s timeout). Rooms with only pending input are still processed so a first join works. Server polish since then: `OnDisconnectedAsync` now queues a `LeaveCommand` (not tied to the aborted connection token) and tells the room; direction and boost commands implement `ICoalescableCommand`, so several of them from one connection in the same drain collapse into the last; `GameHub` is no longer registered as a singleton (SignalR must create one per call, a shared instance mixed up `Context` between concurrent calls). Still open: hub reads in `GetConnectionData` still touch shared state from the hub thread.
3. Mass/length model, body collision, death drops. **Done**: mass is `IPlayer.Score` (pellets carry `IFood.Value`); length = `Path.Count` = initial + floor(mass / `MassPerSegment`), grows one segment per step and shrinks at once. `SnakeCollisionRules` kills a head touching any segment of another snake (head-on kills both, own body ignored, evaluated on a frozen picture after everyone moved). `DeathDropRules` drops `min(mass, 40)` pellets spread along the body with total value equal to the mass; the old 'shooter steals victim score' rule is gone and a shot that kills is consumed. (The tick-per-segment gap noted here is fixed in step 4.)
4. Shoot-vs-body damage, healing, boost. **Done** (its hit points per segment, breaking and healing were replaced by decision 7: a snake's mass is its life). Segment model: `IPlayer.Path` is now the real body, one point per segment ordered tail to head, spacing `HeadSize`. The head moves each tick and `SnakeBodyRules` pulls every follower along like a rope (only when farther than the spacing, distances measured the short way around the wrapping world). New segments appear stacked on the tail, one per tick, until length matches mass. `IPlayer.SegmentHealth` holds one HP ratio (0..1) per segment, aligned with `Path`; max HP comes from `DamageCalculator.MaxSegmentHp(length)`. A shot on the head kills; on the body it takes `ShotDamage(shooterLength, targetLength)` HP from the nearest-to-head segment it overlaps and is consumed. A segment at 0 HP breaks (removed, body closes up, one `MassPerSegment` of mass lost and dropped as a pellet) only while the snake is longer than its initial length; initial segments just stay at 0 HP (fully red) until healed. Eating a pellet heals `HealPerFruit * value` HP, most damaged segment first. Boost (`BoostRequest { Active }` on the hub, held) multiplies speed by 1.8 and burns 1 mass per 30 ticks (2/s at 60 Hz); it stops when mass is 0. Shot cooldown is done: 250 ms counted in ticks (`ShotCooldownRules`, 15 ticks at 60 Hz), ticked down in `MovePlayer`. Not done: `HeadSize` edge cases for collisions across the world wrap, and client rendering of the HP gradient (send `segmentHealth` ratios as `lerp(snakeColor, red, 1 - ratio)`).
5. Angle input, then client rendering of hp gradient, then eye tracking.

   **Angle steering (server) done**: `IPlayer.Heading` / `TargetHeading` in radians (0 = right, positive = clockwise on screen, up = -PI/2). Hub call `Steer { angle }` (coalescable per connection) sets the target and marks the direction `angular`; `MovePlayer` turns the heading toward it by at most `TurnRateDegreesPerSecond` (default 360, so 6 degrees per tick at 60 Hz) the short way round, and rebuilds `Direction.Axis` as the unit vector. Keyboard `ChangeDirection` still snaps instantly and sets heading and target together. Spawn now sets `CurrentDirection` and the heading from the spawn axis (before, `CurrentDirection` stayed at its default, so pressing that default direction was ignored). `ChangeDirection` with `angular` is rejected without side effects. Shots fly along the snake axis, so they can go at any angle; their end point is now the ray/room border intersection (`ShotRangeRules`) for every direction. The old up/down end check was inverted, so upward shots never expired. Snapshot JSON gains `heading` and `targetHeading` (pinned by `SnapshotContractTests`).
