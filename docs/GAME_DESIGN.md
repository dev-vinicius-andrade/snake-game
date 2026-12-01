# Game Design: Damage Model and Server Loop

Status: proposal, nothing implemented. All numbers are starting values, expose them in `SnakeConfiguration` and tune by playtest.

## 1. Vocabulary

| Term | Meaning |
|------|---------|
| mass `m` | Float. Fruits eaten and not yet spent. Source of truth for size, boost and shoot. |
| length `L` | Body segment count = `S0 + floor(m / F)`. `S0` = initial size (5), `F` = mass per segment (1). |
| segment | One body part. Has `hp` and derived `maxHp`. Index 0 is the head. |
| shot | Projectile fired by a snake. Costs `c` mass. |

## 2. Economy (fruits)

- Eat fruit of value `v`: `m += v`, then heal (section 4).
- Boost: while held and `L > S0`, spend `b` mass per second (start 2.0). Speed multiplier `x1.8`. Stops when `L == S0`.
- Shoot: spend `c` mass per shot (start 1.0), cooldown 250 ms. Not allowed when `L == S0`.
- Spent mass is not dropped (it is consumed). Boost may leave a small trail pellet worth 50% of spend (optional, tune later).
- Death: all of `m` drops as pellets around the body, spread along its segments. Pellet count capped (for example 40): pellet value = `m / count`, so food entities stay bounded. Killer gets nothing automatically; they must collect.

## 2a. Length, width and size

- A snake grows one segment per `massPerSegment` of mass **up to its full length**: **half the width of its room**, the head included,
  with `maxLength` (192 segments, half the width of the full map) as the ceiling (`SnakeRulesOptions`, `SnakeSizeRules.TargetLength`
  with the room's limit from `RoomSizeRules.SnakeLengthLimit`). A room for fewer people has a smaller map ([ROOMS.md](ROOMS.md#the-map-of-a-room)),
  so its snakes stop sooner: 76 segments in a room for two, 100 for eight, 140 for sixteen. Past it the mass it eats makes it no longer: a
  huge snake does not cover the screen.
- It gets **wider** with the square root of its mass, up to `maxWidthScale` (6 times a new snake, at a mass of 2500), and a wider snake
  is easier to hit.
- Its **size** is what the damage rules compare, the `L` of sections 3 and 4: its segments while it can still get longer, and from its
  full length on the length its mass would give it with no limit (`SnakeSizeRules.SizeOf`). So a snake at full length goes on
  getting tougher as it eats: more HP per segment, less damage from a shot, a smaller share of its mass lost to a hit on the head.
- A segment of a snake at full length **holds more mass**: its mass spread over its body segments (`SnakeSizeRules.SegmentMass`).
  That is what it loses with each segment that is cut or broken off. It then grows back to its full length, thinner.

## 3. Segment HP

`H0 = 100` is the base segment HP. Bigger snakes get sturdier segments, so a big snake is slow to dismantle:

```
maxHp(L) = H0 * (1 + gamma * ln(max(L, S0) / S0))        gamma = 1.0
```

Each segment stores `hp` in `[0, maxHp]`. When `maxHp` rises because the snake grew, `hp` ratio is preserved (`hp = ratio * newMaxHp`) so growing does not silently heal nor hurt.

## 4. Shot damage

Damage applied to the hit **body** segment:

```
raw   = B * (Ls / Lt) ^ alpha          B = 40, alpha = 0.5
dmg   = clamp(raw, dMin, capFrac * maxHp(Lt))      dMin = 5, capFrac = 0.5
```

- `Ls` = shooter length at fire time, `Lt` = target length at hit time.
- Cap guarantees **no single shot can break a segment** (needs at least `ceil(1/capFrac) = 2` hits on the same segment). Because the cap scales with `maxHp(Lt)` big targets are never one-shot.
- Shots to break one segment (equal `hp = maxHp`):

| Shooter L | Target L | dmg | maxHp | shots |
|-----------|----------|-----|-------|-------|
| 10 | 10 | 40 | 169 | 5 |
| 40 | 40 | 40 | 308 | 8 |
| 5 | 40 | 14 | 308 | 22 |
| 20 | 80 | 20 | 377 | 19 |
| 80 | 20 | 80 | 239 | 3 |
| 40 | 5 | 50 (capped) | 100 | 2 |

Small snakes can still harass big ones, but cannot realistically cut them down. Big snakes shred small ones fast, which is fair because small ones die anyway on head collisions.

### Breaking a segment

When `hp <= 0` the snake is **cut** there: the broken segment and everything behind it fall off and lie as food where they were
(`BodyShotRules`, `ShotDamageOutcome.Fallen`), and the snake loses their mass, `massPerSegment` each. A snake never falls under its
starting length: one too short to lose all of it loses what it can from the tail, and the broken segment stays, whole again. A break
still takes several shots on the same segment (section 4), more the bigger the target, so a big snake is not cut by one shot.

Lightning, meteors and mines do not cut: they break the segments within their reach, one by one, and the body closes up
([WORLD_EVENTS.md](WORLD_EVENTS.md)).

### Head hits

- Shot overlaps a head: the target loses a share of its mass, `share = min(1, headShotMassShare * (Ls / Lt)^alpha)`, with the lengths
  of the shooter and the target, the `alpha` of the body damage (0.5) and `headShotMassShare` 0.6 (`DamageModelOptions`,
  `DamageCalculator.HeadShotShare`). The mass lost is `ceil(mass * share)`, at least 1, and falls as food along the tail.
- The target **dies** (death rules in section 2) when it has no mass to lose (a snake at its starting length), or when the share is 1:
  a shooter about 2.8 times its length or more.
- So: equal lengths, 60% of the mass; a new snake (6) against one of 60, 19%; against one of 24, 30%. A big snake cannot be killed by
  one shot of a small one, and a small one still is by a big one.
- A shot of the turret counts as a shot of a new snake. A perk that lessens damage lessens the share.
- Lightning and meteors on a head follow the same rule, as a hit by a new snake; a resistance perk lessens the mass lost.
- A hit on the head that did not kill **leaves a mark**: the head has a health like any segment, and loses the share of it that the
  snake lost of its mass. It changes no rule. Every player sees it: the head fades to the damage colour and has a crack down its
  middle. Food heals the head before the body.
- `headShotMassShare` of 1 or more makes a hit by a snake of the same length lethal again; a very large one, every hit.
- A snake just born cannot be hurt for its first 3 seconds, unless it shoots (section 5a).
- Friendly fire: a shot never hits its own shooter.
- **Range.** A shot flies `shotRange` world units (900: two seconds of flight, the length of 60 segments) and is gone, from a snake
  or from the turret. The world wraps for it as for a snake: a shot that leaves on a side comes back on the other
  (`ShotRangeRules`, `SnakeRulesOptions`). Before it had a range a shot ended at the edge, so a snake by the edge could not shoot across it. What a snake has may add to the range of its
  shots (`PerkEffects.ShotRangeFactor`; nothing sets it yet, it is there for the skills of [PROGRESSION.md](PROGRESSION.md)), but never
  past `maxShotRangeFactor` times the base (2, so 1800 units). **And never past 40% of the smaller side of the room**
  (`RoomSizeRules.ShotRangeLimit`), whatever adds to it, so a shot never comes round the world at its shooter: 1296 on the full map (the
  base 900 is under it), 528 in a room for two, 672 for eight ([ROOMS.md](ROOMS.md#the-map-of-a-room)). The turret's shots too.
- **The body shields the head.** A shot is spent on the first part of a snake it reaches: of the segments it touches, the one nearest
  to where it was a tick before (`BodyShotRules.FindHit`, `cameFrom`); the head only wins a tie. So a snake coiled round its head
  takes the shot on its body.
- A **piercing** shot is not stopped: it hurts the body of a snake once, goes on, and can still hit its head, once.

### Healing

On eating a fruit of value `v`: heal pool `P = healPerFruit * v` (start 30 HP per fruit). Apply to the **head** first when it is hurt, then to the segment with the **lowest `hp / maxHp` ratio** (tie: nearest the tail), each up to its `maxHp`; leftover `P` flows to the next most damaged segment (`BodyHealer`). Regeneration and the heal pulse heal in the same order. Growth and healing both happen on the same fruit.

### Rendering contract

Server sends per-segment `hp` quantized to 0..255 of `maxHp` (one byte). Client colors segment `lerp(snakeColor, red, 1 - ratio)`. Server never sends colors for damage.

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
                                  a. projectile vs head       -> mark kill
                                  b. projectile vs body       -> damage event (formula section 4)
                                  c. head vs body / head vs head -> mark kill
                                  d. head vs fruit            -> eat event
 7. apply events               -> damage (break segments), eats (grow + heal), kills (drop pellets)
 8. spawn food                 -> top up to MaxFoods (fold in FoodGeneratorWorkerService)
 9. every 2nd step: build and broadcast snapshot
```

Why events-then-apply: with parallel or sequential in-place mutation, who dies in a head-to-head depends on iteration order. Collecting then applying makes outcomes order independent.

### Network

- Input messages: `{ angle | direction, boost, shoot, seq }`. Eye tracking client sends gaze angle (continuous), so add angle input next to the 8 discrete directions. Server clamps turn rate per step (`RotationSpeed` already in README config), which also smooths noisy gaze.
- Snapshot: tick id, snakes (id, head pos, segment positions, per-segment hp byte, length), projectiles, fruits as add/remove deltas, leaderboard top 10 at 1 Hz. Binary (MessagePack, already supported by SignalR) over JSON.
- Interest management: a public room is 5760x3240 (a private one for fewer people is smaller, [ROOMS.md](ROOMS.md#the-map-of-a-room)), several screens, so a player is sent the snakes, shots and foods of its own view
  (the screen it reported with `SetView`, plus a margin) and not of the whole room. Strikes, mines, the zone, the boss, the vault and the maze
  are few and are sent to everyone.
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

- `Domain.Game/Rules/DamageCalculator` and `SegmentHealth`: pure, static-free services, unit tested against the table in section 4.
- `Domain.Game/Services/RoomSimulation.Step(dt)`: orchestrator, one level of nesting, calls steps 1-8 above.
- `GameWorkerService`: only schedules timesteps and snapshot sends per room. No game logic.
- Snapshots go to each player on its own through `LatestOnlySender`: one send in flight per connection, and only the newest snapshot waits behind it. A player on a slow link skips snapshots instead of queueing seconds of them (the ping, an invoke answered on the same connection, was 17 to 28 s for a 90+ point snake before), and it cannot hold the room's loop back. The size of a snapshot still grows with the snakes (about 5 KB for four snakes of 100 segments); the path of a snake is sent as the tail in tenths then one small step per segment (`pd`), which cuts a 100 segment snake from about 1.3 KB to under 1 KB. Culling by view buys little (a room is about two screens), so the next step, if the link is still the limit, is a binary protocol (MessagePack).
- `IPlayer` gains `Mass`, `Segments` (hp per segment), `Boosting`; `Score` becomes derived (or kills + mass, decision needed).
- Tests first: damage table, heal targeting, order-independent head-to-head, projectile moved exactly once per step. `src/Tests` is empty today, so this adds the first test project.

## 7. Decisions (accepted defaults, 2026-10-17)

1. Segment break: ~~remove that single segment, body closes up~~ since 2026-11-29 a shot that breaks a segment cuts the snake there (section 4, breaking a segment).
2. Head vs own body: ignored.
3. World edge: wrap-around.
4. Head vs head: both die.
5. Movement: free-angle simulation, pixel-art rendering on the client.
6. Leaderboard score: current mass.

## 8. Suggested implementation order

1. Test project + `DamageCalculator`/`SegmentHealth` (pure, quick, validates the formula). **Done**: `src/Domain/Domain.Game/Rules` (`DamageModelOptions`, `DamageCalculator`, `SegmentHealth`, `BodyHealer`), tests in `src/Tests/Domain.Game.Tests`, section 4 table asserted in tests.
2. `RoomSimulation` with fixed timestep, moving existing behaviors over and fixing findings 1-4, 7. **Done**: `Domain.Game/Simulation` (`FixedTimestepClock`, `RoomSimulation`), `GameWorkerService` now only schedules. Sim step = `ITickRateService.TickRate` (60 Hz today, movement math depends on it), snapshot every 2nd tick (30 Hz), max 5 catch-up steps. Dead players are reported by the step, notified, then removed by the worker. **Input queue done**: `GameHub` direction, shoot, join, rejoin and leave enqueue `IPlayerCommand`s into `IRoomInputQueue`; `RoomSimulation` drains at the start of each step (FIFO, cap 256 per drain). Join, rejoin and leave hub calls await the command result (3 s timeout). Rooms with only pending input are still processed so a first join works. Server polish since then: `OnDisconnectedAsync` now queues a `LeaveCommand` (not tied to the aborted connection token) and tells the room; direction and boost commands implement `ICoalescableCommand`, so several of them from one connection in the same drain collapse into the last; `GameHub` is no longer registered as a singleton (SignalR must create one per call, a shared instance mixed up `Context` between concurrent calls). Still open: hub reads in `GetConnectionData` still touch shared state from the hub thread.
3. Mass/length model, body collision, death drops. **Done**: mass is `IPlayer.Score` (pellets carry `IFood.Value`); length = `Path.Count` = initial + floor(mass / `MassPerSegment`), grows one segment per step and shrinks at once. `SnakeCollisionRules` kills a head touching any segment of another snake (head-on kills both, own body ignored, evaluated on a frozen picture after everyone moved). `DeathDropRules` drops `min(mass, 40)` pellets spread along the body with total value equal to the mass; the old 'shooter steals victim score' rule is gone and a shot that kills is consumed. (The tick-per-segment gap noted here is fixed in step 4.)
4. Shoot-vs-body damage, healing, boost. **Done**. Segment model: `IPlayer.Path` is now the real body, one point per segment ordered tail to head, spacing `HeadSize`. The head moves each tick and `SnakeBodyRules` pulls every follower along like a rope (only when farther than the spacing, distances measured the short way around the wrapping world). New segments appear stacked on the tail, one per tick, until length matches mass. `IPlayer.SegmentHealth` holds one HP ratio (0..1) per segment, aligned with `Path`; max HP comes from `DamageCalculator.MaxSegmentHp(length)`. A shot on the head kills; on the body it takes `ShotDamage(shooterLength, targetLength)` HP from the nearest-to-head segment it overlaps and is consumed. A segment at 0 HP breaks (removed, body closes up, one `MassPerSegment` of mass lost and dropped as a pellet) only while the snake is longer than its initial length; initial segments just stay at 0 HP (fully red) until healed. Eating a pellet heals `HealPerFruit * value` HP, most damaged segment first. Boost (`BoostRequest { Active }` on the hub, held) multiplies speed by 1.8 and burns 1 mass per 30 ticks (2/s at 60 Hz); it stops when mass is 0. Shot cooldown is done: 250 ms counted in ticks (`ShotCooldownRules`, 15 ticks at 60 Hz), ticked down in `MovePlayer`. Not done: `HeadSize` edge cases for collisions across the world wrap, and client rendering of the HP gradient (send `segmentHealth` ratios as `lerp(snakeColor, red, 1 - ratio)`).
5. Angle input, then client rendering of hp gradient, then eye tracking.

   **Angle steering (server) done**: `IPlayer.Heading` / `TargetHeading` in radians (0 = right, positive = clockwise on screen, up = -PI/2). Hub call `Steer { angle }` (coalescable per connection) sets the target and marks the direction `angular`; `MovePlayer` turns the heading toward it by at most `TurnRateDegreesPerSecond` (default 360, so 6 degrees per tick at 60 Hz) the short way round, and rebuilds `Direction.Axis` as the unit vector. Keyboard `ChangeDirection` still snaps instantly and sets heading and target together. Spawn now sets `CurrentDirection` and the heading from the spawn axis (before, `CurrentDirection` stayed at its default, so pressing that default direction was ignored). `ChangeDirection` with `angular` is rejected without side effects. Shots fly along the snake axis, so they can go at any angle; their end point is now the ray/room border intersection (`ShotRangeRules`) for every direction. The old up/down end check was inverted, so upward shots never expired. Snapshot JSON gains `heading` and `targetHeading` (pinned by `SnapshotContractTests`).
