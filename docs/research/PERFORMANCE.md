# Performance: where the time and the bytes go, and what to do about it

Investigation of 2026-11-29, on commit `43d06da`. No product code was changed. Every finding says whether it is **measured** (with the
number and how) or **read from the code**. How to use the frame meter is in [../PERFORMANCE.md](../PERFORMANCE.md).

## Summary

The game server spends most of a tick on four things that have nothing to do with the rules being hard: testing shots against bodies
through LINQ, working out the perk effects of every snake again several times a tick, walking every food twice per snake, and making a
new object for every body and trail point of every snake. A typical room (1 person, 7 bots) costs 94 ms of CPU and 67 MB of garbage per
second of game; a full room of 30 people costs 619 ms and 512 MB, and with long snakes it no longer keeps 60 ticks a second.
Three small fixes, tried on a copy of the code, took the full room to 353 ms and 114 MB with every test still passing.

On the client, about three quarters of the time of drawing a frame is spent building colour strings, one or two per body segment per
frame, with a regular expression. It grows with the length of the snakes on screen, so with the score, which fits the ping that climbs
with play time on the iPhone.

On the wire, about 550 to 590 bytes of every snake in every snapshot are things that almost never change (ids, name, colour, the list of
perks), and the server still sends three kinds of messages that the client throws away, one of them 80 KB per join in a full room.

**Do first:** 1. the shot hit test (S1), 2. the perk effects kept per snake (S2), 3. the segment colours kept on the client (C1).

## Done since (same day)

S1, S2, step 1 of S3 and the colour part of C1 are in the working tree; nothing below them in the list is. Not deployed, and not
checked on a phone yet.

| What | Where | Measured after |
| --- | --- | --- |
| S1 shot hit test without LINQ, the path copied only when there is a shot | `GameStateService.FindShotImpact`, `BodyShotRules.FindHit` | shot hits 168 to 40 us per tick (1 person + 7 bots), 4619 to 687 (30 people, score 40), 33822 to 3842 (30 people, score 200) |
| S2 perk effects kept per snake, worked out again when foods eaten, granted perks, surges, the room's gameplay or the perk settings change | `GameStateService.KeptEffectsOf`, `PerkRules.SettingsToken` | with the two others: see the table below |
| S3 step 1: foods walked without copying, the reach worked out once per snake | `GameStateService.FoodUnderHead`, `PullFoodToward` | food pickup garbage 267 to about 21 KB per tick |
| C1 colours kept per (colour, amount) | `render/segmentColor.ts` | `drawFrame` 0.65 to 0.17 ms (6 snakes of 46), 2.50 to 0.44 ms (of 206), 4.68 to 0.75 ms (of 406), in Node |

| Scenario | CPU ms/s before | after | Garbage MB/s before | after | Tick p50 ms before | after |
| --- | --- | --- | --- | --- | --- | --- |
| 1 person + 7 bots, score 40 | 94 | 63 | 67 | 31 | 1.3 | 0.7 |
| 1 person + 7 bots, score 200 | 139 | 59 | 151 | 70 | 2.2 | 0.9 |
| 4 people + 4 bots, score 100 | 111 | 45 | 124 | 52 | 1.8 | 0.7 |
| 10 people, score 40 | 133 | 131 (one noisy run; prototype run gave 100) | 115 | 37 | 2.1 | 1.4 |
| 30 people, score 40 | 619 | 295 | 512 | 112 | 10.3 | 4.8 |
| 30 people, score 200 | 2540 | 568 | 2436 | 188 | 41.6 | 9.1 |

Tests: `Domain.Game.Tests` 1380 pass (two new: the perks configured again and foods eaten mid-life reach a snake whose effects were
kept), `Application.Game.Server.Tests` 246 pass, the UI's 1864 pass and `vue-tsc` is clean. "Before" is commit `43d06da`; "after" is
the working tree a few commits later, so the comparison is close but not exact.

Still open from C1: segments outside the screen are still walked, and `copies` still allocates per block.

### Then: the food grid (S3 step 2) and the unused messages (S8)

- **S3.** The foods of a room are now a `FoodField` (`src/Domain/Domain.Game/Entities/FoodField.cs`): the same dictionary to everyone
  who adds, removes or lists foods, and inside it a grid of 160 unit cells that follows every add and remove. `FoodUnderHead` and
  `PullFoodToward` ask it for the foods near the head; the magnet tells it of each food it moves. It is safe from several threads, as
  the dictionary it replaced was. Measured, food pickup per tick: 460 to 80 us (1 person + 7 bots, score 40), 586 to 32 (10 people),
  1336 to 111 (30 people, score 40), 1686 to 166 (30 people, score 200). The whole tick: 10 people 100 to 51 ms/s, 30 people at score
  40 295 to 226 ms/s with p99 20.5 to 9.3 ms; the other scenarios moved less than the noise between runs.
- **S8.** `FoodGenerated`, `PlayerJoined`, `PlayerLefted` and `ConnectedPlayersUpdated` are no longer sent, and the snapshot of a join
  goes to the player that joined only (`GameHub.SendFirstSnapshotAsync`). The client keeps its empty handlers for servers not yet
  updated. The methods are still on `IGameHubSendEvents`, unused.
- Tests: `Domain.Game.Tests` 1390 pass (10 new, on the grid), `Application.Manager.Api.Tests` 1090, `Application.Game.Server.Tests` 246.

The grid is not used yet by the two other things that walk every food: the foods signature of each person (S5) and what a bot sees
(S10).

### Then: the body as points (S4) and a box around each snake for the shots (S1's next step)

- **S4.** A body and its trail are now a `PointPath` (`src/Domain/Domain.Game/Entities/PointPath.cs`): the points the rules work out,
  in one array, read through the same list of positions as before, so nothing that reads `IPlayer.Path` had to change. The code that
  reads many points takes the array (`GameStateService.ToPoints`, `SnapshotBuilder.PathInSteps` and `IsInView`, `BotRunner.BodyOf`).
  `SnakeBodyRules.Move` no longer copies the trail to add the head to it, and makes one array for the body and one for the trail per
  tick; the health of the segments is kept as it is when the length did not change. A path has a fixed length: a body that grows or
  shrinks gets a new one, as it always did.
- **The box.** `PointPath.Bounds` is the box around the points, worked out once per path the first time it is asked for.
  `GameStateService.FindShotImpact` skips the shots outside it (widened by the reach of a hit) without a look at any segment.
- **Measured** (same benchmark, against the run after the food grid):

| Scenario | CPU ms/s | Garbage MB/s | Tick p50 / p99 ms | Shot hits us/tick |
| --- | --- | --- | --- | --- |
| 1 person + 7 bots, score 40 | 77 to 74 (noisy) | 31 to 8 | 1.1 / 3.5 | 40 to 36 |
| 1 person + 7 bots, score 200 | 66 to 33 | 74 to 13 | 0.5 / 1.4 | 151 to 46 |
| 4 people + 4 bots, score 100 | 43 to 25 | 55 to 12 | 0.4 / 1.1 | 77 to 30 |
| 10 people, score 40 | 51 to 32 | 38 to 12 | 0.5 / 1.8 | 209 to 27 |
| 30 people, score 40 | 226 to 130 | 112 to 51 | 2.1 / 5.7 | 687 to 156 |
| 30 people, score 200 | 589 to 269 | 194 to 77 | 3.4 / 11.5 | 3842 to 663 |

  Against the first baseline of this document: the full room went from 619 to 130 ms of CPU and from 512 to 51 MB of garbage per
  second, and the room of 30 long snakes, which could not keep its tick rate (41.6 ms a tick), now takes 3.4 ms.
- Tests: `Domain.Game.Tests` 1402 pass (12 new: the path, the box, a shot on a body that has moved, the health of the segments when
  the body grows and shrinks), `Application.Manager.Api.Tests` 1090, `Application.Game.Server.Tests` 246.

### Then: the foods of a view through the grid (S5)

- **What.** `SnapshotBuilder.FoodsSignature`, `FoodsById` and `BuildFoods` no longer walk every food of the room for every person:
  `FoodsToldOf` reads the cells of the `FoodField` that the view touches, on both sides of an edge when the view reaches over it, and
  adds the prizes, which the field now keeps apart (`FoodField.Prizes`). A view about as large as the room, and a room whose foods are
  not a `FoodField`, are walked as before. The answer is the same set of foods, so the signature is the same number.
- **Measured** (against the run after the body change), the "foods signature/diff" part per tick: 226 to 154 us with 10 people, 913 to
  485 with 30 people at score 40, 936 to 462 at score 200; its garbage 330 to 133 KB per tick in the full room. The whole tick of the
  full room: 130 to 108 ms/s, p99 5.7 to 4.8 ms.
- **What is left of it is not the look any more, it is the answer.** In a full room a player's foods change on almost every snapshot
  (about 25 food messages a second per person in the benchmark, where every snake has a magnet that moves the foods near it), and each
  change builds the whole set of the view again to compare it with the last one (`FoodsTold.News`). To go further, the field would
  have to say what changed (a list of adds, removes and moves since a version) so that a change costs what changed and not the view.
- Tests: `Application.Game.Server.Tests` 257 pass (11 new: for fixed and for 300 random views, the grid gives the foods a walk gives,
  over the edges too), `Domain.Game.Tests` 1402, `Application.Manager.Api.Tests` 1090.

Where the full room stands against the first baseline of this document: 619 to 108 ms of CPU and 512 to 40 MB of garbage per second,
tick p50 10.3 to 1.7 ms. The typical room (1 person, 7 bots): 94 to about 41 ms and 67 to 6.5 MB.

### Then: the food changes of a player from the changes of the room

- **What.** The `FoodField` keeps its last 4096 changes in order (a food added, removed, or moved from one place to another) and a
  version that goes up with each (`FoodField.ChangesSince`, `Version`, `Read`). `FoodsTold.NewsOf` keeps, per connection, the view and
  the version it was last told at, and tells it what the changes since did to its view: nothing to do when the version and the view
  are the same, else one look per change. Several changes of one food between two messages are told as one (from where the player has
  it to where it is), because the client takes away before it adds. When the view moves to another cell, the foods of the old and of
  the new view are read once, at one version, and the difference is told on top. When too much happened since the last message, or
  the foods were all cleared, every food of the view is sent again. A connection that does not take changes, has no view yet, or sees
  the whole room goes the older way (`FoodsTold.News`). What goes over the wire is the same messages as before.
- **Measured** (against the run before it), the "foods signature/diff" part per tick: 29 to 5 us (1 person + 7 bots), 154 to 15 (10
  people), 485 to 75 (30 people, score 40), 462 to 89 (score 200); its garbage in the full room 133 to 14 KB per tick. The whole tick
  of the full room: 108 to 87 ms/s, p99 4.8 to 3.8 ms. The food messages are as many and as large as before.
- Tests: `Application.Game.Server.Tests` 267 pass (10 new; one plays a client through 3000 rounds of foods added, eaten, pulled and
  cleared, a view that runs over the edges of the room and messages merged as for a slow connection, and checks after each that the
  client has exactly the foods of its view), `Domain.Game.Tests` 1407 (5 new, on the changes kept), `Application.Manager.Api.Tests` 1090.
- **To know.** A food whose position is changed without `FoodField.Moved` is not told to anyone (the older way caught it by the
  signature). Only the magnet moves foods, and it tells.

Where the full room stands against the first baseline of this document: 619 to 87 ms of CPU and 512 to 34 MB of garbage per second,
tick p50 10.3 to 1.2 ms.

### Then: boxes for the snake collisions and the view cut (S11), and the bots (S10)

- **Snake collisions.** `SnakeCollisionRules.FindCollisions` works out the box around each body once and tests a head against the
  segments of a snake only when it is at that snake's box, with plain loops instead of LINQ. Same answers: the first snake in the
  list whose body the head overlaps.
- **The view cut.** `SnapshotBuilder.ForViewer` no longer copies the players of the room for each viewer, and `IsInView` asks the box
  of a body first (`PathBounds.IsWithin` with the size of the world: the short way round, and a body that lies over an edge has a box
  as wide as the world, which is near everything).
- **The bots.** `BotRunner.FoodsNear` reads the foods a bot can sense from the cells around its head, on both sides of an edge,
  instead of every food of the room for each thought; `SnakesNear` skips the snakes whose box is out of sight; `BotBrain` finds the
  best food, the danger of a way and a lined up shot with plain loops. The brain decides as before: it gets a few foods beyond what
  the bot senses and measures them itself.
- **Measured** (against the run before it), per tick:

| Scenario | CPU ms/s | Garbage MB/s | Snake collisions us | View cut us | Bots us |
| --- | --- | --- | --- | --- | --- |
| 1 person + 7 bots, score 40 | 48 to 44 | 6.5 to 5.3 | 220 to 35 | 12 to 3 | 200 to 65 |
| 1 person + 7 bots, score 200 | 40 to 28 | 13.9 to 11.4 | 50 to 32 | 10 to 5 | 73 to 58 |
| 10 people, score 40 | 18.5 to 18.4 | 8.2 to 8.0 | 26 to 10 | 41 to 12 | - |
| 30 people, score 40 | 87 to 57 | 34 to 24 | 172 to 32 | 275 to 78 | - |
| 30 people, score 200 | 197 to 136 | 58 to 49 | 511 to 89 | 873 to 295 | - |

  (The "before" of the three parts is the run after the body change, the last one that printed them.)
- Tests: `Domain.Game.Tests` 1416 pass (9 new, on the box in a world that wraps; the 16 of the collision rules and the 71 of the bots
  pass unchanged), `Application.Game.Server.Tests` 267, `Application.Manager.Api.Tests` 1090.

Where the full room stands against the first baseline of this document: 619 to 57 ms of CPU and 512 to 24 MB of garbage per second,
tick p50 10.3 to 0.9 ms. The typical room (1 person, 7 bots): 94 to 44 ms and 67 to 5.3 MB.

What is left of the tick. In a crowded room: the JSON of each player's snapshot (about a third; S7 is what makes it smaller: less to
write), the body move, shot hits. In a room of bots: the body move is two thirds of what is left.

### Then: what seldom changes of a snake goes out when it changes (S7, the first part)

- **The wire.** A client that sends `snakeChanges: true` with `SetView` (the Vue client does) is told `id`, `name`, `color`,
  `direction`, `perks` and `pt` of a snake when the snake comes into its snapshots and when one of them changes. In between the snake
  comes without all six (no `id` is how a client tells) and the client reads them from what it kept, by guid
  (`parseSnapshot(raw, heard)`, `SnakesHeard`). A client that does not ask gets every snake in full, as before, so the order in which
  the server and the site are deployed does not matter.
- **The server.** `SnakesTold` keeps, per connection, the snakes of the last snapshot made for it. A snake that is not in it is
  forgotten, so it is told in full when it comes back. The snake without the six is made once per snapshot of the room and shared by
  every connection. A snapshot can be skipped for a slow connection (`LatestOnlySender`): the one that replaces it takes over what the
  skipped one said (`SnakesTold.Merged`), or a skipped snapshot would take with it the only telling of a name. Every 150 snapshots (5
  seconds) a connection is told everything again, so a client that lost what it kept is not left without it for long; until then such
  a snake is drawn with no name and the plain colour, not hidden.
- **Measured**, both sizes in the same run (two runs do not see the same snakes), JSON bytes per person per snapshot:

| Scenario | Snakes in a snapshot | In full | Sent | Saved | Per snake |
| --- | --- | --- | --- | --- | --- |
| 1 person + 7 bots, score 40 | 2.4 | 3101 | 2242 | 28% | 358 |
| 1 person + 7 bots, score 200 | 3.7 | 9788 | 8336 | 15% | 392 |
| 10 people, score 40 | 2.1 | 2961 | 2279 | 23% | 325 |
| 30 people, score 40 | 5.1 | 6771 | 5276 | 22% | 293 |
| 30 people, score 200 | 5.6 | 13496 | 11529 | 15% | 351 |
| 4 people + 4 bots, score 100 | 2.2 | 4670 | 3825 | 18% | 384 |

  About 300 to 390 bytes per snake per snapshot, 9 to 12 KB/s per snake on screen, before compression. Less than the 550 to 590 of the
  finding: the guid, the score, the foods eaten, the width and the cooldowns still go with every snapshot. The pinned scores of the
  benchmark give every snake many perks, so a new snake with none saves less (about 150 bytes).
- **Cost.** Keeping what was told: 2 to 18 us per tick, 1% of the tick. The time to write the JSON went down in most runs but within
  the noise between runs; no CPU gain is claimed.
- Tests: `Application.Game.Server.Tests` 286 pass (19 new: what is told when, the merge, and a client that keeps what it hears
  through 4000 snapshots with one in three skipped), `Domain.Game.Tests` 1416, `Application.Manager.Api.Tests` 1090; the UI 1892
  (7 new), `vue-tsc` clean.
- Not done of S7: the path in whole units, and the cooldowns (`ab`) that repeat the perk id as text in every snapshot.

### Then: bots that play like people (what it costs)

The bots got a personality, a reaction time, an aim with an error, goals they keep, their cooldown perks, the objectives and the zone
([BOTS.md](../BOTS.md#how-a-bot-decides)). What a thought does more: a goal (drawn only when one ends, or at one thought in sixteen: the
piles of food by patches of the grid of foods it already reads, the snakes it could hunt), the heads of the snakes it senses (one look at
each snake, no segment), the shots and strikes near it, its own cooldowns (worked out again only when their number changes or every
5 s), one more way to weigh (the one it wants, at any angle) and a look halfway through a turn of more than 60 degrees. What it does less:
the view is filled into lists kept per thread instead of new arrays and LINQ at every thought, and the mind of a bot is kept, not made
anew. Nothing is searched beyond what the bots read before (the cells of the food grid around the head, the boxes of the snakes).

- **Measured** with the same kind of throwaway program as below (a console program stepping a real room through the real services, the
  way `BotPlayTests` does: the shipped room, 5760 x 3240, 450 foods, 1 person and 7 bots, world events off, Release, 30 s of warm-up and
  120 s measured), the bots of the commit before (`11a95ee`) and of now, each twice, one after the other on the same machine. Per tick, the
  time and the garbage of `BotRunner.UpdateAsync`, and per thought:

| Scenario | Bots us per tick, before / now | Per thought us, before / now | Garbage per tick, before / now | Thoughts a second |
| --- | --- | --- | --- | --- |
| 1 person + 7 bots, scores as they come | 43 and 35 / 48 and 64 | 87 and 76 / 88 and 107 | 4.3 and 4.1 KB / 3.2 and 3.4 KB | 28 to 36 |
| the same, score 40 | 15 and 18 / 30 and 19 | 33 and 31 / 53 and 38 | 4.4 and 5.2 KB / 3.4 and 3.2 KB | 27 to 35 |
| the same, score 200 | 24 and 29 / 48 and 27 | 45 and 46 / 75 and 51 | 5.4 and 6.4 KB / 3.4 and 3.3 KB | 31 to 38 |

  A thought costs about a third more (5 to 20 us); the bots of a room cost 5 to 20 us more per tick, against a tick of 140 to 330 us of
  simulation in the same runs: a few percent of a tick, within the spread of the runs. They make about a third less garbage. They think
  about as often as before (once per reaction time on average, now never on a fixed beat). The p99 of a tick of the bots moves with the
  runs (120 to 540 us, before and now), so no claim is made on it.
- Tests: `Domain.Game.Tests`, `Application.Game.Server.Tests` and `Application.Manager.Api.Tests` pass (counts in the commits); the
  domain suite still runs in about a second, the duels of `BotPlayTests` (144 of a minute each, side by side) take about 3 s.

## How it was measured

- **Server.** A throwaway console program stepped a real room through the real services (`IGameStateService`, `BotRunner`,
  `RoomInputQueue`, `SnapshotBuilder`, `ViewArea`, `FoodsTold`, `GameJsonOptions`), the way `BotPlayTests` does, with the shipped room
  (5760 x 3240, 450 foods, 60 ticks a second, a snapshot every 2 ticks, built-in perks). It timed each part of the tick with
  `Stopwatch` and counted allocated bytes with `GC.GetAllocatedBytesForCurrentThread`. Release build, .NET 8, 30 simulated seconds per
  scenario after a warm-up. People steer about 10 times a second and shoot once every 4 seconds; scores are pinned to a floor so the
  snake lengths are known (score 40 is 46 segments, score 200 is 206); the pellets of the dead are trimmed to 600 foods, because pinned
  scores do not conserve mass. World events were off.
- **Prototypes.** The fixes marked "prototype" were made on a copy of the committed sources outside the repository and measured with
  the same program. `Domain.Game.Tests` (1375) and `Application.Game.Server.Tests` (244) pass on that copy.
- **Client.** `parseSnapshot`, `blendSnapshots` and `drawFrame` were bundled with esbuild and timed in Node 3000 times each, with a
  canvas that only counts `fillRect` calls. Node is V8 on a desktop: the shares hold on a phone, the milliseconds are several times
  larger there.
- **Load.** Sizes of the files in `dist/` (built today) and what the live site answers to `curl` (headers and transfer sizes only).
- **Limits.** One run per scenario on a desktop that was busy with other work: numbers move by about 15% between runs. No real phone and
  no browser profile: what Vue costs per snapshot is not measured here. The perks the live manager serves are not known; the built-in
  ones were used (14 perks at 40 foods, 21 at 200). A player with the auto fire perk sends `Shoot` every 90 ms, so real rooms can hold
  more shots than these scenarios.

The program, the client script, the raw results and the prototype diffs are in the shared notes folder of this group of sessions, under
`performance-benchmarks/`.

### Server baseline

CPU is per second of game on one core; garbage is what the room loop allocates per second.

| Scenario | CPU ms/s | Garbage MB/s | Tick p50 / p99 ms | Largest parts of the tick |
| --- | --- | --- | --- | --- |
| 1 person + 7 bots, score 40 | 94 | 67 | 1.3 / 5.4 | food pickup 38%, move 31%, shot hits 11%, bots 9% |
| 1 person + 7 bots, score 200 | 139 | 151 | 2.2 / 5.8 | shot hits 39%, move 29%, food pickup 17% |
| 4 people + 4 bots, score 100 | 111 | 124 | 1.8 / 4.3 | shot hits 34%, move 25%, food pickup 22% |
| 10 people, score 40 | 133 | 115 | 2.1 / 4.9 | shot hits 32%, food pickup 26%, move 17%, foods signature 13% |
| 30 people, score 40 | 619 | 512 | 10.3 / 18.0 | shot hits 45%, food pickup 21%, foods signature 12%, move 9% |
| 30 people, score 200 | 2540 | 2436 | 41.6 / 81.9 | shot hits 80% |

A tick has 16.7 ms. The last row cannot be played; the one before it has no room left for a slower machine.
Building and serializing the snapshots is 4 to 8% of the tick in every scenario.

### Server with prototypes S1 + S2 + the first step of S3

| Scenario | CPU ms/s | Garbage MB/s | Tick p50 / p99 ms |
| --- | --- | --- | --- |
| 1 person + 7 bots, score 40 | 76 (-20%) | 31 (-54%) | 0.8 / 4.1 |
| 1 person + 7 bots, score 200 | 68 (-51%) | 70 (-54%) | 1.1 / 2.8 |
| 4 people + 4 bots, score 100 | 61 (-45%) | 48 (-61%) | 0.9 / 2.4 |
| 10 people, score 40 | 100 (-25%) | 36 (-69%) | 1.5 / 4.5 |
| 30 people, score 40 | 353 (-43%) | 114 (-78%) | 5.7 / 15.0 |
| 30 people, score 200 | 737 (-71%) | 187 (-92%) | 11.5 / 23.3 |

## Findings, ranked by gain against effort

Effort: S is a few hours in one or two files, M is a day or two, L is more and touches many files.

| # | Finding | Evidence | Gain | Effort | Risk |
| --- | --- | --- | --- | --- | --- |
| S1 | Shot hit test uses LINQ with boxing per segment | measured, prototype | shot hits -75 to -86%; up to 80% of the tick | S | low |
| S2 | Perk effects worked out again 2+ times per snake per tick | measured, prototype | 8 to 12 us and 15.5 KB a call; most of the garbage | S | low |
| C1 | Colour strings built per segment per frame | measured | about 75% of the draw time | S | none |
| S8 | Messages the client throws away | measured sizes | 80 KB per join per client in a full room; 1.8 KB/s per client | S | low |
| S3 | Every food walked twice per snake per tick | measured, part prototype | food pickup is 21 to 38% of the tick | M | low |
| S7 | Unchanging fields of each snake in every snapshot | measured | 550 to 590 B per snake per snapshot | M | medium |
| C5 | The site is built without minifying | measured | entry script 248 to 195 KB gzip, 973 to 526 KB to parse | S | low |
| S4 | A new object per body and trail point per tick | measured | 27 to 62 MB/s of garbage in a typical room | M-L | medium |
| C2 | Vue is driven by the 30 Hz snapshot | read from code | unknown; the main suspect left on the phone | M | medium |
| S5 | Foods signature per person per snapshot | measured | 12 to 16% of the tick from 10 people up | S-M | low |
| S6 | Room state in concurrent dictionaries | measured (micro), prototype unclear | every walk copies; `Count` takes every lock | M | medium |
| C3 | The blend makes a new point per segment per frame | measured | small time, steady garbage | M | low |
| S10 | Bots copy every food and every segment to think | measured | 5 to 10% of a typical tick | S-M | low |
| S9 | Linear scans to find the player of a connection | read from code | under 1% of the tick today | S | low |
| S11 | Snake collisions and the view cut scan every segment | measured | 3 to 7% and 1 to 12% | S | low |
| C6 | Auto fire sends more shots than the server takes | read from code | two of three messages do nothing | S | none |

### S1. The shot hit test

- **Where.** `GameStateService.FindShotImpact` and `BodyShotRules.FindHit` (`src/Domain/Domain.Game`), called for every living snake
  every tick by `CheckObstacleCollision`.
- **Evidence (measured).** 11% of the tick in a quiet room, 32 to 45% from 10 people up, 80% with 30 long snakes. `FindShotImpact`
  copies the path into a `Point[]` for every snake every tick even when the room has no shot, then builds a LINQ chain with an
  anonymous object per shot. `FindHit` walks the body with `Enumerable.Range(...).Reverse().Cast<int?>().FirstOrDefault(...)`, which
  boxes one integer per segment per shot. The cost is snakes x shots x segments.
- **Change.** A plain loop over the shots that copies the path only when there is a shot to test, and a plain backwards `for` in
  `FindHit`. Next step if needed: keep a bounding box per snake per tick and skip the snakes a shot is nowhere near (the same box
  serves S11).
- **Prototype (measured).** The shot hits part went from 168 to 40 us per tick (1 person + 7 bots), 4619 to 923 (30 people, score 40)
  and 33822 to 4696 (30 people, score 200). Its garbage went from 5.3 MB to 54 KB per tick in the full room.
- **Risk.** Low: the same hits in the same order (head first, then the segment nearest the head). Covered by the existing tests.
- **Verify.** The benchmark's "shot hits" line; `GameStateServiceTests` and `BodyShotRules` tests.

### S2. Perk effects worked out again and again

- **Where.** `GameStateService.EffectsOf` -> `BaseEffectsOf` -> `PerkRules.HasScripts` and `PerkRules.EffectsFor`
  (`src/Domain/Domain.Game/Rules/PerkRules.cs`). Called from `MovePlayer` and `PullFoodToward` for every snake every tick, and again
  from `ResolveMines`, `CheckObstacleCollision`, `ResolveSnakeCollisions`, `Shoot`, `StrikeArea`, `ApplyZoneDamage`.
- **Evidence (measured).** One call of `HasScripts` + `EffectsFor` with the built-in perks: 1.4 us and 0.8 KB with no perk, 7.8 to
  12 us and 15.5 KB with 14 perks (40 foods), 10.9 to 19 us and 22.9 KB with 21 perks (200 foods). Each call filters the whole perk
  list twice, sorts the tiers of every perk again (`PerkDefinition.TiersInOrder` allocates and sorts), copies the granted perks and the
  surges (`GrantedOf`, `SurgesOf`), then sums the entries about twenty times. Eight snakes at two calls a tick is about 1000 calls and
  15 MB of garbage a second for an answer that only changes when a snake eats.
- **Change.** Keep the `PerkEffects` of each snake and work them out again only in `RefreshPerks` (which already runs on every change
  of foods eaten, granted perks and surges), when the room's gameplay choices change, and when `PerkRules.Reconfigure` runs (a version
  number on the settings). The 250 ms cache of scripted perks stays as it is. Also: sort the tiers once when the settings are built.
- **Prototype (measured, together with S1 and S3 step 1).** Garbage down 54 to 92%, see the second table.
- **Risk.** Low to medium: an effect that goes stale if a way to change perks is missed. Key the kept value on what it depends on
  (foods eaten, granted count, surges, gameplay reference, settings version) instead of trusting every caller to invalidate.
- **Verify.** The benchmark's garbage column and the "move players" line; the perk tests in `GameStateServiceTests`; change a perk in
  the admin page while playing and see it apply.

### C1. Colour strings per segment per frame

- **Where.** `drawSnake` in `src/Application/Application.Ui/src/render/pixelRenderer.ts`, with `segmentColor` and `shadeColor` in
  `render/segmentColor.ts`.
- **Evidence (measured, Node).** For every segment of every snake in the snapshot, every frame, `segmentColor` parses two hex colours
  with a regular expression and builds a new string, and `shadeColor` does it again for every other segment. With 6 snakes of 46
  segments `drawFrame` takes 0.65 ms, of which the colour work alone is 0.48 ms; with 6 snakes of 206 segments 2.5 ms, of which
  1.9 ms; it grows in step with the segments. The canvas itself gets about 300 `fillRect` calls a frame, which is nothing. Segments
  outside the screen pay the colour work too: they are only dropped later, in `copies`, which allocates several small arrays per block.
- **Why it matters.** The own snake is always on screen, so this cost grows with the score for as long as a life lasts. On a phone the
  same work is several times slower; a main thread that is busy drawing answers the `Ping` call late, which is what the ping number
  shows. This is the cheapest thing to rule in or out for the iPhone report.
- **Change.** Keep the strings: a `Map` from (base colour, health in percent, shaded or not) to the colour. Health is whole percents on
  the wire, so the map stays small. Then skip the segments that are not on the canvas before any work, and make `copies` return
  without allocating.
- **Risk.** None for the colours (same input, same output). The culling must keep the wrap around the world edges.
- **Verify.** `draw avg` on the `?perf` line at 40 and at 200 points, before and after; `pixelRenderer.spec.ts`.

### S8. Messages the client throws away

- **Where.** `FoodGeneratorWorkerService.AddFood` (`FoodGenerated` to the whole room for every food), `GameHub.JoinAsNewPlayer`,
  `JoinAsExistingPlayer` and `LeaveCurrentRoomAsync` (`PlayerJoined`, `ConnectedPlayersUpdated`, and a whole-room `Snapshot` to the
  whole group). In `useGameConnection.ts` the first three are bound to `ignored`.
- **Evidence (measured sizes).** `FoodGenerated` is 197 B and up to 9 go out per second per room (`FoodSupplyRules.FoodsToAdd`), about
  1.8 KB/s to every client, each parsed on the main thread and dropped. `ConnectedPlayersUpdated` carries every player entity with its
  whole path as objects: 80.7 KB in a room of 30, to each of the 30 clients, on every join and leave. The snapshot sent to the whole
  group on a join is the uncut room: 42.5 KB to each client. A full room where one person joins sends about 3.7 MB at once.
- **Change.** Stop sending `FoodGenerated`, `PlayerJoined`, `PlayerLefted` and `ConnectedPlayersUpdated` (the Vue client keeps its
  empty handlers for a while, for servers not yet updated). Send the join snapshot to the caller only; the others get theirs from the
  loop within 33 ms, cut to their view.
- **Risk.** Low. Only the Angular starter listened to them, and it is not used.
- **Verify.** Network frames in the browser on a join; `GameHubTests`.

### S3. Every food walked twice per snake per tick

- **Where.** `GameStateService.CheckFoodCollision` and `PullFoodToward`.
- **Evidence (measured).** Food pickup is 21 to 38% of the tick. Both functions walk every food of the room for every snake, 60 times
  a second, and both do it through `gameState.Foods.Values`, which on a `ConcurrentDictionary` takes every lock and copies the values:
  11.4 us and 3.7 KB per call for 450 foods (micro benchmark). With the copy removed (prototype) the garbage of this part fell from
  267 to 21 KB per tick, but the time stayed, because the walk itself is the cost: of the time left, about 55% is the magnet pull, 38%
  the search for a food under the head and 8% what happens on eating (80 to 180 us per food eaten, mostly `RefreshPerks`, which S2
  makes cheaper).
- **Change.** Step 1 (S, done in the prototype): walk the dictionary itself instead of `.Values`, and work out the reach once per
  snake instead of once per food. Step 2 (M): keep the foods in a grid of cells (240 units, the `FoodCell` the snapshots already use, is
  a natural size) kept up to date where foods are added, removed and moved, and look only at the cells the head, or the magnet's
  radius, touches. The same grid serves S5 and the bots (S10).
- **Expected gain.** Step 2 should take this part down by most of an order of magnitude (estimate: a snake then looks at a few tens
  of foods instead of 450 to 600).
- **Risk.** Low: a magnet moves foods, so a moved food must change cell.
- **Verify.** The benchmark's "food pickup" line; the food and magnet tests.

### S7. Unchanging fields of each snake in every snapshot

- **Where.** `SnapshotBuilder.ToSnake` and `PathInSteps`, `SnapshotEvent.cs`.
- **Evidence (measured).** A snapshot for one person in a typical room is 2.2 to 3.3 KB (66 to 99 KB/s), and 7.4 KB with long snakes.
  Per snake, at about 93 segments: 1382 B, of which the path is 750 B, the health 45 B and **everything else 586 B**: the guid (36
  characters), the connection id, the name, the colour, the direction, up to 16 perk ids as text, their tiers, the abilities. With
  about 320 segments: 2863 B, path 2110 B, everything else 548 B. Three snakes on screen is 1.7 KB per snapshot, 51 KB/s, of text
  that changes a few times a minute.
- **Change, in order of effort.**
  1. Send the unchanging fields of a snake only when they change: keep per connection what it was last told of each snake (as
     `FoodsTold` does for foods) and leave out what is the same; a snake that enters the view is told in full. (M)
  2. Send the path in whole units instead of tenths. The screen draws on a grid of 5 units, and the client blends between snapshots
     anyway. Measured: 750 to about 570 B and 2110 to about 1710 B, about -20%. It needs a flag the client sets (as `foodChanges` in
     `SetView`), because the server and the site are deployed apart. (S)
  3. Compress the web socket messages (`permessage-deflate`). Measured on single snapshots with the fastest setting: 2245 to 895 B
     and 7369 to 2093 B. To check first: that it survives the Cloudflare tunnel, and what it costs the server per message. (S to try)
  4. MessagePack instead of JSON. Not measured; small integers take 1 to 3 bytes instead of 3 to 5 characters, so about half of the
     number lists. It needs the MessagePack hub protocol on both sides. (M)
  5. Not sending bodies at all: a body is a function of the trail of its head, which the client could keep. The largest saving and the
     largest change. (L)
- **Risk.** Medium for 1: a client that reconnects, or misses a message because `LatestOnlySender` skipped it, must not keep stale
  fields. Snapshots are skipped by design, so what was told must be recorded when it is actually sent, or the fields re-sent now and
  then.
- **Verify.** `snap` on the `?perf` line and the frames in the browser; a contract test like `SnapshotContractTests`.

### C5. The site is built without minifying

- **Where.** `build.minify: false` in `src/Application/Application.Ui/vite.config.ts` (there since the commit that added the UI).
- **Evidence (measured).** Local build: the entry script is 973 KB, 248 KB gzipped; minified with esbuild it is 526 KB, 195 KB
  gzipped. The live site sends 302 KB (gzip) of entry script and 123 KB of CSS. A phone has to parse all 973 KB before the first
  screen. The CSS is 764 KB (97 KB gzipped) and the Material Design Icons font is 385 KB (woff2), loaded for a handful of icons.
- **Change.** Remove `minify: false`. Then, separately: icons from `@mdi/js` (only the ones used are bundled) instead of the web font
  and its stylesheet.
- **Risk.** Low. Error stacks become unreadable without source maps: emit them.
- **Verify.** Size of `dist/assets/index-*.js`; load time on the phone with the cache empty.

### S4. A new object per body and trail point per tick

- **Where.** `GameStateService.MoveBody`, `ToBodyState`, `ApplyBody`, and `SnakeBodyRules.Move`.
- **Evidence (measured).** After S2, "move players" still allocates 445 KB per tick for 8 snakes of about 46 segments and 1040 KB for
  8 of about 206: 27 to 62 MB per second in a typical room, and it is 25 to 44% of the tick that is left. Every tick each snake copies
  its path and its trail to `Point[]`, builds a new trail list, new segment and health arrays (several through LINQ), then turns
  every point back into a new `PointAxis` object for `Path` and for `Trail`. The trail has about four points per segment (a snake
  moves 3.75 units a tick, segments are 15 apart), so a snake of 46 segments makes about 230 objects a tick, plus the arrays.
- **Change.** Keep the body as it is computed: the trail as a list of `Point` structs that gets the new head appended and is trimmed
  at the front, the segments and health in arrays that are reused. Give out `IPointAxis` only where something still needs it, or move
  the readers (`SnapshotBuilder`, `BotRunner`, the collision rules) to the structs.
- **Risk.** Medium: `IPlayer.Path` is read in many places, some of which hold on to the list.
- **Verify.** The benchmark's garbage column; gen0 collections per minute in the running server; the body tests.

### C2. Vue is driven by the 30 Hz snapshot

- **Where.** `useGameConnection.ts` (the `snapshot` ref), `views/snake/2d/index.vue`, `GameStage.vue`.
- **Evidence (read from code; partly measured).** Every snapshot replaces `game.snapshot`, and the template of the view reads it, so
  the whole view is rendered again 30 times a second. Seven computed hints (`compass`, `boss`, `zone`, `strikes`, `bounty`, `maze`,
  `timed`) run again each time and return new objects, so a hint that is showing is patched 30 times a second; `GameStage` gets the
  snapshot as a prop and updates too; the sound watcher runs in the same turn. Measured in Node, the plain JavaScript of one snapshot
  is small (parse 0.03 to 0.26 ms, one hint 0.001 ms), so if the phone loses time per snapshot, it is in Vue's render and patch, which
  this investigation could not measure.
- **Change.** Hand the snapshot to the canvas buffer straight from the hub handler, with no ref. Give Vue a small state that changes
  only when what it shows changes (the own perks, lives and abilities; the hints a few times a second).
- **Risk.** Medium: the hints, the sounds and the session (`ownAutoFire`) read the snapshot today.
- **Verify.** The markers that exist already: play with `?perf=hide` and compare `view update starts/ends` and `stage update` in
  `GET /api/telemetry/perf` at low and high score. Do C1 first: it may be the whole answer.

### S5. Foods signature per person per snapshot

- **Where.** `GameWorkerService.SendFoodsThatChanged` -> `SnapshotBuilder.FoodsSignature` (and `FoodsById` when it changed).
- **Evidence (measured).** 13% of the tick with 10 people, 12 to 16% with 30. For every person, 30 times a second, every food of the
  room is copied out of the dictionary, tested against the view and hashed with its guid.
- **Change.** A version number on the room's foods, raised when one is added, removed or moved: a person whose view cell and whose
  room version are what they were needs no look at all. With the grid of S3, a look only visits the cells of the view.
- **Risk.** Low.
- **Verify.** The benchmark's "foods signature" line; `FoodsToldTests`.

### S6. Room state in concurrent dictionaries

- **Where.** `GameState` (`Players`, `Foods`, `Obstacles`), read through `IDictionary` everywhere.
- **Evidence (measured, micro).** `.Values` on a `ConcurrentDictionary` of 450 takes every lock and copies: 11.4 us and 3.7 KB a
  call. `.Count` takes every lock too: 5.5 us a call. A plain `Dictionary` walks its values in 3.1 us with no garbage. The code calls
  `.Values` and `.Count` in dozens of places per tick. The prototype that swapped them for plain dictionaries was within the noise in
  small rooms and went from 737 to 460 ms/s in the heaviest scenario (one run).
- **Change.** The room loop should own its state in plain collections. What writes from other threads today must then go through the
  room's input queue: `FoodGeneratorWorkerService` (adds foods, clears them, runs `PrizeSpawner` and `PerkWorld`) and the hub (reads
  `Players.Values` on join and leave).
- **Risk.** Medium: today the concurrent dictionaries are what makes those other threads safe.
- **Verify.** The benchmark; a soak test with joins, leaves and the food generator running.

### Smaller ones

- **C3. The blend.** `blendSnapshots` (`render/snapshotBuffer.ts`) makes two `Map`s, a new object per snake and a new point per
  segment on every frame. Measured: 0.016 to 0.12 ms per frame in Node, so the time is small; the garbage is steady (1236 segments on
  screen is 74 000 small objects a second). Reuse the arrays, and blend only what is on screen.
- **S10. Bots.** Measured 113 to 169 us per tick for 7 bots, 5 to 10% of a typical tick. Each thought (`BotRunner.ViewOf`) copies
  every food into a `BotFood[]` and every segment of every other snake into a `BotThreat` before filtering by distance, and
  `BotBrain.Danger` then walks the threats for each of 11 candidate ways. Filter by distance first, without LINQ; use the grid of S3
  for the foods.
- **S9. Finding the player of a connection.** Read from code. Every `Steer`, `Boost` and `Shoot` runs `GameHub.GetConnectionData`,
  which scans every player of the server (`PlayerService.Get(string)`), then every room (`PlayerRoomService.GetRoomTrackableId`), and
  the command scans again; `GameStateService.UpdatePlayer` then scans every room and stores the same reference back in three places.
  Up to 30 steers a second per player. In the benchmark the input part is under 1% of the tick, so this is tidiness more than speed:
  one dictionary from connection id to player and room, and `UpdatePlayer` can go.
- **S11. Scans of every segment.** `SnakeCollisionRules.FindCollisions` (3 to 7% of the tick, measured) tests every head against
  every segment of every other snake through LINQ after copying every path; `SnapshotBuilder.IsInView` (1 to 12%) walks every segment
  of every snake for every person. A bounding box per snake, made once per tick, answers both with a few comparisons.
- **C6. Auto fire.** Read from code. `useSnakeSession` sends `Shoot` every 90 ms (`AUTO_FIRE_MS`) while the server takes a shot every
  250 ms at most, shorter with a reload perk: about two of three messages do nothing. Send at the reload time of the snake.
- **Joining.** `createHubClient` lets SignalR negotiate first; `skipNegotiation` with web sockets only saves one round trip per join.

## Checked and found fine

- **What was already done holds.** `LatestOnlySender` never makes the loop wait; the food changes are small (106 to 300 B a message,
  2 to 7 KB/s per person); the view cut and the JSON of a snapshot together are 4 to 8% of the tick.
- **JSON as a CPU cost.** Serializing is 1 to 4% of the tick. MessagePack would be for the bytes, not for the server's time.
- **The loop itself.** A fixed step with at most 5 steps to catch up, rooms in parallel, a timer at half a tick. Nothing to change.
- **Bots think on a timer** (about once per reaction time, 110 to 350 ms each, varied by 30% either way), not every tick.
- **The canvas.** It is drawn at logical size (about 214 x 120 on a desktop, larger as the snake fattens) with about 300 rectangles a
  frame. The interpolation buffer and the jitter correction do little work.
- **The hints and the sound watcher** are cheap as plain JavaScript (about a microsecond each per snapshot).
- **The manager.** Joining publishes one message to RabbitMQ and one indexed lookup of the device token. The leaderboard is kept for
  30 seconds and asked for once a minute; the rooms summary comes from memory every 10 seconds; the account lookups use indexes.
- **Static files.** Hashed names with `immutable` caching, compressed, and the script editor (884 KB) and the face model are loaded
  only when asked for.
- **The pods have no CPU limit** (requests only), so the server is not throttled by the cluster.

## Not covered

- A profile on a real phone, and the cost of Vue per snapshot (C2).
- The perks, prizes and events the live manager serves, and how many shots a real evening has.
- The world events (they were off in the benchmark): `WorldEventRules.Resolve` copies every path too, but they run seldom.
- The garbage collector settings of the running server.

## Recommended first three

1. **S1, the shot hit test.** Two functions, the largest single cost as soon as shots fly, and the one that stops a full room from
   keeping its tick rate.
2. **S2, perk effects kept per snake**, with step 1 of S3 in the same change. Halves the garbage or better in every scenario.
3. **C1, segment colours kept on the client.** About three quarters of the draw time, growing with the score, and the first thing to
   try for the iPhone ping. Measure again with `?perf=hide` afterwards before taking on C2.

S8 (stop the unused messages) is an hour's work and can ride along with either server change.
