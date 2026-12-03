# Bot snakes

Computer players that keep a room alive, so nobody plays alone. They live in the game server, inside the game loop of each room.

## What they do

- The first person in a room finds it running: all of its bots come in at once (`FillAtOnce`), each with a random mass up to `MaxStartScore`, as if it had played a while. After that, and with `FillAtOnce` off, bots come in one at a time (every `SpawnIntervalSeconds`). The room holds `TargetSnakes` snakes, people and bots together. The more people, the fewer bots: each person that joins takes the place of a bot at once (the smallest bot leaves), and bots never keep a person out.
- A room is never filled beyond the people it holds: with a capacity under `TargetSnakes` it is filled up to its capacity, so a room full of people has no bot at all.
- A room for fewer people than the server takes has a smaller map ([ROOMS.md](ROOMS.md#the-map-of-a-room)), so it is filled in proportion: up to `TargetSnakes` times its capacity over `MaxPlayersPerRoom`, rounded up (8 snakes in a public room of 30, 5 in a room for 16, 3 for 8, 1 for 2; `BotOptions.BotsWanted`). Public rooms are all of the full capacity, so this only changes private rooms with `InPrivateRooms` on.
- A bot is born like a person, through the same rule and at the same moment it comes in: on a safe spot, heading into the open, and
  protected for its first seconds until it shoots ([GAME_DESIGN.md](GAME_DESIGN.md), 5a). A bot that fills a room with mass gets it after
  it is born, so it can shoot at once, which ends its protection.
- A bot is a player like any other to the rules: it eats, grows, earns perks, boosts, shoots, dies and drops its mass. It is in the ranking under its name (the built-in names are the kind of nickname people type in: `luca_07`, `Mari`, `pedro.h`), and world events (bounty, zone, mines, lightning) treat it like a person. Killing a bot counts as a kill.
- A bot never has the name of a person in the room: it picks a name nobody there uses, and when a person comes in under the name a bot has (case does not matter), that bot leaves.
- A bot never has the name of a real player either: the game server asks the manager every five minutes which of the bot names are the username or display name of an account (`POST accounts/names/in-use`, API key) and leaves those out. With every name out, a bot gets one with a number.
- Bots differ: each is born with a personality of its own (how far it sees, how fast it reacts, how bold it is, how well it aims, how greedy
  it is, how steady its hand is), drawn once from a seed of its own, so some are easy to trap and some are not, and no two play alike
  ([How a bot decides](#how-a-bot-decides)).
- When the last person leaves or dies, the bots play on for `LingerSeconds`, so a player who comes back finds the room as it was. After that they leave and the empty room costs nothing.
- Private rooms (joined by invite) get no bots unless `InPrivateRooms` is on, or their host asked for some (below).

## Bots a host asks for

The host of a private room may switch bots **on** when creating it (the **Create private room** dialog), and pick **how many** (1 up to the
max players minus one, 3 to start with) and **how good**: easy, normal or hard. Without that a private room has no bots, as before.

- **They are openly bots.** Each plays under `BOT_` and a name of the pool (`BOT_luca_07`, `BOT_Mari`; `OpenBots.NameFor`), and that name is
  all that tells them: no field anywhere says "bot". This is the one exception to bots passing for people, and it holds in that room only.
- **They exist only in that room.** No account (not the bot accounts, not any): so no stats, achievements, badge, coins or experience, and
  they are on no score board (`GameStateService.ReportScore` skips them, `OpenBots.IsOpenBot`). They are in the ranking of the room, under
  their names, like every snake in it. A person's kill of one counts for the person, like any kill.
- **They take the place they leave.** A room never holds more snakes than its capacity: with the host and the bots it asked for the room is
  at most full, and each person who comes in beyond that takes the place of a bot (`OpenBots.Wanted`). Bots never keep a person out. The game
  server keeps the number under the capacity minus one when it makes the room (`RoomsService`). `TargetSnakes` and `MaxBotsPerRoom` are for
  the bots that fill rooms by themselves and do not cap these.
- **Only in a private room.** A public room never has them, whatever its gameplay says (`OpenBots.Asked`), and its bots stay disguised. With
  `Enabled` off there are none at all.
- **The difficulty** (`BotDifficulties`, `Domain.Game/Rules/BotDifficulties.cs`) draws each trait of a bot's personality (`BotSkill`)
  from a band of its own:

  | Difficulty | Sees ahead | Senses food and heads | Aggression | Reacts in | Aim | Composure |
  | --- | --- | --- | --- | --- | --- | --- |
  | Easy | 140 to 196 | 350 to 508 | 0 to 0.3 | 266 to 350 ms | 0 to 0.35 | 0 to 0.35 |
  | Normal (as the bots of a public room) | 140 to 300 | 350 to 800 | 0 to 1 | 110 to 350 ms | 0 to 1 | 0 to 1 |
  | Hard | 244 to 300 | 642 to 800 | 0.6 to 1 | 110 to 194 ms | 0.65 to 1 | 0.65 to 1 |

  The bands do not overlap, so the best easy bot is worse than the worst hard one. Aggression also scales how often a bot shoots
  (`ShotChance`) and whether it chases rich food. Greed is a taste, not a skill: it is drawn from 0 to 1 at every difficulty.
- **Nobody else is named `BOT_`.** Account names and display names may not start with it (`UsernameRules`), nor guest nicknames (the manager's
  `GuestNicknames` and the client's `isGuestNicknameAllowed`), and a game server takes it off the name of any person who joins it some other
  way (`OpenBots.PersonName`, in `JoinNewPlayerCommand`). The bots that pass for people never take such a name either. Any case counts.

On the wire it travels with the other choices of the room, in its gameplay (`RoomGameplay.Bots`, `BotDifficulty`): `"bots": "3"` and
`"botDifficulty": "hard"` in `POST /rooms { gameplay }`, in the room created and in the heartbeat; both are left out of a room without bots.
`GET /gameplay/toggles` says a host may ask for them: `bots: { difficulties: ["easy", "normal", "hard"], defaultDifficulty: "normal", max: 63 }`;
a site that is not told offers none, and a server that does not know the keys ignores them. An administrator's **Configure** of the room keeps
the bots when it says nothing of them. Rooms are in memory, so nothing is stored and there is no migration.

## What they do not count for

- **Room capacity**: bots take no place. `MaxPlayersPerRoom` and the host limit count people only, and a person can always join while the room is not full of people, however many bots are in it.
- **The empty-room sweep**: the count that closes abandoned private rooms is people only. The lobby is told both: the people, and the snakes a person that joins plays with (`BotRunner.BotsFor`), and it shows the snakes ([ROOMS.md](ROOMS.md)).
- A person's kill of a bot is counted for the person.

## Bot accounts

A bot is a disguise of a player, so it has what a registered player has: an account, with stats, achievements and a place on the rankings
([ACHIEVEMENTS.md](ACHIEVEMENTS.md)). Not the bots a host asks for in a private room ([above](#bots-a-host-asks-for)): those are openly bots and
have no account.

- The manager makes one account per bot name the first time a game server asks (`POST accounts/bots`, API key, `BotAccountService`): the
  name as username, a random tag, no phrase and no device, so nobody can sign in to it.
- The account is marked `is_bot` in the database. **The mark never leaves the servers**: no api a browser can call says which accounts are
  bots, and the rankings list them like anyone.
- The game server asks every five minutes (`BotNamesSyncWorkerService`, with the name check below) and keeps the answer in `BotAccounts`.
  A bot that comes in under a name with an account plays on it (`AttachAccount`), so its lives are reported like a person's. A bot with no
  account yet (the manager did not answer, or the name has a number) plays as a guest does and is on the rankings by its name.
- The name of a bot account does not keep a bot from its own name: the name check counts the accounts of people only.
- **The career of a bot ends.** A bot plays far more than a person, so left alone it ends up with records and achievements no person
  has, which gives it away. Once it did enough it stops playing for good (`BotCareer`, checked by the manager at each report of its
  lives): past about 12 achievements, a best score of about 600, or about 300 lives, whichever comes first. Each bot has its own limits,
  between 60% and 140% of those, so they do not all stop at the same numbers. Its account stays, with what it earned and its place on
  the rankings, like a player that quit (`accounts.bot_retired_at`), and nothing says it was a bot. Settings: the owner-only game settings
  `botCareer.enabled`, `maxAchievements`, `maxBestScore`, `maxGames` and `spread` (category Bots, [GAME_SETTINGS.md](GAME_SETTINGS.md)),
  read at each report, so a change counts from the next one; nobody but the owner sees or changes them, and they never leave the manager but to
  the owner (not even to the game servers). They were the `BotCareer` section of the manager's appsettings before.
- **Nothing above rare.** A bot unlocks no achievement of the epic tier or above, and never a unique one
  ([ACHIEVEMENTS.md](ACHIEVEMENTS.md), Tiers): those are for people.
- **Each plays since a day of its own.** Bot accounts are made many at once, so the same "playing since" day on all of them would give
  them away. The page of a bot shows a moment up to 30 days before its account was made, worked out from the account id
  (`BotAccountService.PlayingSince`): always the same for a bot, and nothing stored changes, so it holds for the bots made before this too.
- **A new bot takes its place, under a new name.** The name of a bot that stopped is never played under again. The game server learns
  the retired names with the accounts (`POST accounts/bots` answers `retired`), keeps them out like the names of people, and asks for one
  more name for each one used up: after the 50 built-in names come made-up ones of the same kind (`BotNames.Pool`: `dani_42`, `Hugo`,
  `xteox`, `juca2012`...), a list without end that is the same on every server. Names given in code (`BotOptions.Names`, tests
  only) are never added to: when those run out, bots get a name with a number.
- **A bot earns nothing for time played.** It is in a room whenever a person is, so the hours come to it for nothing, and a badge for them
  would be unfair next to a person who earned it: a bot account never unlocks an achievement on `playSeconds`
  (`AchievementService.NotEarnedByBots`). The time is still counted, like everything a bot does in a life, so the stats of a bot on its
  player page read as a player's.
- **A bot earns coins and wears what it buys** ([COSMETICS.md](COSMETICS.md)): by the same rules as a person, and after a life that gave
  coins it sometimes buys something others see (a skin, a glow, eyes, a trail, a burst) that it can afford and wears it, so bots do not all look plain next to people who shop. The game
  server learns what each wears with its account.
- **A bot spends its skill points** ([PROGRESSION.md](PROGRESSION.md#bot-snakes)): every point its level gives, as a person who spends
  them all, worked out by the manager from its level and its account id each time a game server asks (`POST accounts/bots` answers
  `skills`), never stored. They count where a person's would: in full in an open room, as the host chose in a private one. The bots a host asks for have none.
- Nothing is sent to a bot: no snapshots, scores or events.

## How a bot decides

A bot plays like a person, faults included. `BotRunner` keeps a mind for each bot (`BotMind`: its personality, its own random numbers,
what it keeps from one thought to the next, the decisions it made and has not acted on yet) and feeds `BotBrain`, which is pure: the random
numbers are passed in (`BotDice`, seeded once per bot), so the same view, mind and seed give the same thought, and a test does not depend on
luck.

**Its personality** (`BotSkill`), drawn once at birth from its seed (`BotDifficulties.Draw`): the bots of a public room are normal, the open
bots of a private room of the difficulty its host picked (above).

| Trait | From, to | What it does |
| --- | --- | --- |
| Sight | sees ahead 140 to 300, senses food and heads 350 to 800 | how early it notices what is in its way, and how far it sees what there is to eat or to shoot |
| Aggression | 0 to 1 | how bold it is: how readily it shoots, chases, turns to a head |
| Reaction | 110 to 350 ms | how long it takes to act on what it sees, and the time between two thoughts, on average |
| Aim | 0 to 1 | how close to right it leads a moving target, and how small the error of its hand when it shoots |
| Greed | 0 to 1 | how much it cares for food and prizes (a taste: the same at every difficulty) |
| Composure | 0 to 1 | how little its hand shakes when it steers, and how seldom it slips |

**When it acts.** A bot thinks about once per reaction time, never on a clock: each gap varies by `ReactionSpread` (30%) either way. What it
decides is acted on a reaction time later (varied the same way): it acts on what it saw, not on what is. So it dodges late, shoots where a
snake was, and a slow bot is easier to trap. Measured from the moment something appears, a bot reacts in one and a half reaction times on
average: about 0.2 s for the quickest hard bot, half a second for the slowest easy one. While something is in the way it goes it is
startled, as a person is: it acts, and looks again, in 0.6 of the time.

**Its goals** (`BotGoals`). A bot does not decide from nothing at every thought: it keeps a goal for some seconds, and drops it when it is
done, when it is hopeless, when its time is up, or when something more urgent comes up. Staying alive comes first: being just born, a
strike over its head, the zone, then a snake to flee, are looked at every thought, in that order, and win over anything else. Otherwise, when its goal ends, it draws a new one among the ones it could
take, each the likelier the better it suits its personality and what it sees, so two bots in the same spot do not do the same; and at any
thought, one time in about sixteen (6%), it looks again at what else it could do, the goal it has counting twice.

| Goal | It can take it when | How likely | What it does | It drops it when |
| --- | --- | --- | --- | --- |
| Shelter (first) | it was just born and its protection lasts (3 s) | always | heads for open ground, away from the snakes within 400 (each pushes it off by one over its distance); it neither shoots (a shot would end its protection) nor boosts | its protection ends |
| Escape (next) | a strike is marked over its head (its reach and the width of a head) | always | straight out, away from its middle; it boosts, or dashes, when it would not get out 0.3 s before it falls | it is out, or the strike fell |
| Zone (next) | a zone is announced and it is far from the circle marked (200 farther than it wants to be); or one is closing and it is past 85% of its radius, or the edge, at the speed it closes, would reach it before it can get 75% into the circle it closes to, with 2 s to spare; or one holds and it is past 85% of it | always | heads for a spot of its own, up to 40% of the final radius from the middle, so the bots do not all pile on it; it boosts, or dashes, when it pays outside already or the edge would catch it | announced: it is 150 to 500 from the edge of the circle marked (the greedier, the farther out it stays: a person who has seen one close waits near the edge, inside, rather than pile on the middle); closing: it is 75% of the way in |
| Flee (next) | a snake bigger than it, by 1.2 to 2.5 times its mass and 10 more (the bolder, the bigger), comes at it within 260; or one points at it while it is being hurt (it lost 3 mass or more between two thoughts, in the last 1.5 s) | always | away from it, off straight by up to a third of a right angle either way | after 1.5 to 3 s (a timid bot up to half as long again), or the snake is out of sight |
| Feed | it senses food | (0.4 + greed) times (0.3 + what the pile is worth / 6, at most 1.5); the pile is the one worth the trip most, each other head within 250 of it halving, thirding what it is worth (a crowd is where snakes die) | goes for the food worth most for the way within 200 of the middle of the pile: what a dead snake left, a shower, a thick patch | the pile is eaten |
| Hunt | it has twice the mass to shoot, and senses a snake with no ring, of 10 mass or more (a newcomer drops nothing; any mass for the wanted one), at most 1.2 to 1.8 times its own (the bolder, the bigger) | aggression times 1.5 times what it is worth: its mass over the bot's (at most 1), less the farther, twice for the wanted one | goes after it wherever it is, leading it, and fires when its aim is on the head, twice as readily as at a snake it happens on; closer than 160 to 300 (the more composed, the farther) it breaks off to one side rather than run into it | it is out of sight, ringed, grown past 1.5 + aggression times the bot's mass, or the bot has no mass to shoot |
| Prize | there is a prize (every compass points at it) | (0.3 + greed) times 1.4, less the farther | goes to it | it is taken |
| Vault | there is a vault and it has `MinScoreForObjectives` (25) | (0.3 + half its greed and aggression) times 1.2, less the farther | goes to it; within the reach of its shots (at most 320) points at it and shoots it, `ObjectiveShotChance` (0.6) at each thought its aim is on it, and turns off round it when closer than 55% of that | it is gone, or its mass falls under half of that (it stops shooting there too) |
| Turret | the same, and it has aggression 0.4 or more | its aggression, less the farther | the same | the same |
| Wander | always | 0.15 | goes along a way that drifts a little at each thought, and eats what is within 120 on it | its time is up |

A goal lasts `GoalSeconds` (6) give or take 40%: a hunt half as long again, a prize four times, the vault six, the turret four, wandering
half. Nothing outside a zone is taken as a goal (farther than 150 from the circle announced, or past 85% of one closing), and a goal
there is dropped.

**Each thought:**

1. Where it wants to go: where its goal takes it. Feeding, wandering or racing to a prize, a bot that likes a fight (aggression 0.5 or
   more) and has the mass to shoot turns to the nearest head of another snake in range and within 30 degrees of its way that no body covers
   (a shot would reach it first) and that no protection rings.
2. It steers straight that way when nothing is in it, at any angle. Else it looks at eleven ways around its heading and takes the clear one
   nearest to the one it wants; a blocked way is taken only when every way is blocked. In the way are the bodies of other snakes and where
   their heads are going, shots and their line, mines, pending strikes; not the turret, which is safe to touch (its shots are not). It
   looks as far ahead as it sees, and as far again as it goes before it can react (1.8 times that while it boosts), up to twice that the
   more composed it is: a person who knows it is slow keeps its distance, and a careful one keeps more. A turn of more than 60 degrees
   sweeps the ground between: what lies within 110 halfway through the turn blocks it as much as what is at its end, so it turns the
   other way rather than through a body beside its head.
3. Its hand: the heading shakes by up to `SteeringNoiseDegrees` (4) either way for the least composed bot, not at all for the steadiest.
   Now and then it slips (`SlipChance`, 6% of the thoughts of the least composed bot, 0.15 of that for the most composed): it overshoots a
   turn by 15 to 40 degrees, never into more danger than the turn it meant, or it acts a beat late (half a reaction time to more than a
   whole one), and shoots late with it.
4. Its aim (`BotAim`): at a moving head it aims where the head will be when the shot gets there, as well as it judges it. The sharpest aim
   leads by the right amount; the clumsiest by 0.4 of it, give or take 0.2. And its hand is off by an error, about two shots in three within
   it: `MaxAimErrorDegrees` (8) at half the range of a shot for the clumsiest, 0.15 of that for the sharpest, more the farther the target
   (half as much again at the full range) and the faster it turns (twice as much for a snake that turns half a turn a second, as the bot saw
   it between two thoughts). It fires when its heading is as near to where it aims as the width of that head allows.
5. A shot straight ahead: it judges whether what is ahead is in line with the error of its aim (at a quarter of the range: a line straight
   ahead is easier to judge than a lead), so a clumsy bot now and then fires at what is not quite in line and holds fire at what is. It
   never fires at what is farther than its shots fly in that room ([GAME_DESIGN.md](GAME_DESIGN.md), Range: 40% of the smaller side of the
   room) nor farther than 420.
6. It fires, when a shot is lined up and it has mass to spend (`MinScoreToShoot`), with a chance of `ShotChance` times its aggression, and
   three times as readily (`HeadShotEagerness`, never past certain) when what its shot would reach first is a head: a snake's mass is its
   life, and a hit on the head takes three times what one on the body does ([GAME_DESIGN.md](GAME_DESIGN.md), section 4). Where a head is
   going is not a body, so it does not cover it. A small snake (under twice `MinScoreToShoot`) spends a shot only on a head. At the vault
   or the turret it is set on, see the goals above. **What a pull costs it.** A shot costs mass, more the more it has, and a volley and a
   burst cost a shot for each of their shots ([GAME_DESIGN.md](GAME_DESIGN.md), section 2). A bot works out what one pull of its trigger
   costs from its own mass and the perks it has (`BotView.ShotCost`, by `ShotCostRules`, the rule the game uses; the perks are worked
   out again when it eats or every 5 seconds), and every threshold above that is about shooting (`MinScoreToShoot`, twice it, and
   `MinScoreForObjectives` for the goals) is weighed against its mass less the cost beyond the one mass they were set for
   (`BotView.MassToSpend`). With a shot of 1 mass nothing changes; a bot of 10 mass with a triple shot and a burst of three (9 mass a pull)
   holds fire, and a big bot, whose mass dwarfs its pull, shoots as before. It knows only the perks of its foods, not a power-up or a script.
   A boost trail lying behind another snake's tail is no bait: the body in front of it is in the way, and the way a bot goes round a
   body is the same whatever lies behind it (a test in `BotBrainShotCostTests`).
7. It boosts only when it pays, never all the time, and only with the mass to spare (`MinScoreToBoost`) and a way clear as far as it would
   look boosting: away from the snake it flees once it is within 300; to close in on a snake it hunts that is in range and at most 0.6 of
   its mass, when it likes a chase; to a prize within 500 that another snake is about as near to; into a zone it pays outside of, or whose
   edge would catch it; out of a strike that would fall on it first; to a rich food when it likes a chase and no other head is within 250.
   Never just born. While a dash of its own is on, it looks as far ahead as boosting.
   During a sugar rush boosting is free, so it boosts, whatever its mass, whenever it goes somewhere (not when it wanders or circles an
   objective).
8. Its cooldown perks (shield burst, dash, heal pulse, vacuum burst): it knows which of its own are ready, as its HUD shows them, and
   presses the key when one would help; a press uses every ready one, as a person's does. A shield burst when a shot flies at its head and
   gets there within half a second; a dash to get away from the snake it flees within 300, to finish a snake it hunts that is in range and
   at most 0.6 of its mass, or into the zone or out of a strike when it would be late; a heal pulse within 3 s of being hurt, or now and then once ready (3% of
   its thoughts: a person remembers it now and then); a vacuum burst when four foods or more lie within its reach. With a dash ready
   that it does not want, it presses only for a shield: anything else would send it off fast where it did not mean to go.

Distances are the short way round the world, which wraps. Maze walls are not avoided: they cost mass, they do not kill. A bot that shoots
the vault earns its share of the pot, and the prize when its shot opens it, like anyone ([WORLD_EVENTS.md](WORLD_EVENTS.md#vault)).

**What it may know.** Only what a person in its place sees: the bodies, shots, mines and strikes near it (460 units, with the seconds
until each strike falls), the heads of the snakes
within what it senses with how big each is, where it goes, whether it boosts, whether a protection rings it and whether a bounty marks it
(all on everyone's screen), and its own mass, cooldowns and protection. Of what is farther, only what every player is pointed to: the nearest prize (the compass),
the vault and the turret (their banners), the zone (its circles, its phase and the seconds the banner counts). Never another snake's perks
or cooldowns.

**Trials.** `BotRunner.AddAsync` brings one bot of a given difficulty into a room, for duels: in `BotPlayTests` two bots alone in a room,
each from 20 mass, play until one dies or for a minute (then the bigger wins); over 144 duels a hard bot wins most of them (a little over half of the duels since shots cost more and a boost leaves food behind: it was about two in three, and the test only asks for more than half, 73 of 144, so it can fail now and then) against an easy
one. Against a normal bot it wins about three in five, which is not asserted: a normal bot is drawn anywhere in the
bands, so it is often as good as a hard one, and a test would need far more duels to tell that from an even draw.

## Code

| What | Where |
| --- | --- |
| Settings (`bots`, `botBrain`) | `src/Domain/Domain.Game/Rules/BotOptions.cs`, `BotBrainOptions.cs` |
| Names, telling a bot from a person (`BotIdentity`) | `src/Domain/Domain.Game/Rules/BotNames.cs` |
| The random numbers of a bot | `src/Domain/Domain.Game/Rules/BotDice.cs` |
| How a bot aims | `src/Domain/Domain.Game/Rules/BotAim.cs` |
| What a bot sets out to do, and for how long | `src/Domain/Domain.Game/Rules/BotGoals.cs` |
| The bots a host asks for: their names, how many, who may not be named so | `src/Domain/Domain.Game/Rules/OpenBots.cs` |
| What easy, normal and hard make of a bot | `src/Domain/Domain.Game/Rules/BotDifficulties.cs` |
| The decision, the personality (`BotSkill`), what a bot sees and keeps in mind | `src/Domain/Domain.Game/Rules/BotBrain.cs` |
| Bringing bots in and out, their minds, what each sees, acting on decisions a reaction time later | `src/Domain/Domain.Game/Services/BotRunner.cs` |
| Called every frame, per room | `GameWorkerService.ProcessRoomAsync` |
| People-only counting | `PlayerRoomService.CountPlayers`, `IsRoomFull`, `ConnectPlayer` |

A bot is a player whose id (the connection id of a person) starts with `bot:`. `BotRunner` runs in the loop of the room, like the world event runners, because it reads and changes the room: a separate worker would race the simulation.

Tests: `BotBrainTests`, `BotAimTests`, `BotGoalsTests`, `BotDiceTests`, `BotRunnerTests`, `OpenBotsTests`, `BotDifficultiesTests`, `BotSettingsTests` (Domain.Game.Tests); `BotSettingsWiringTests` (Application.Game.Server.Tests) and `BotSettingsOwnerOnlyTests` (Application.Manager.Api.Tests) for the settings groups; and `BotPlayTests` (Application.Game.Server.Tests), which steps a real room with one person for two minutes and checks that the bots come, eat and mostly stay alive, a private room for four whose host asked for three hard bots, and duels of a hard bot against an easy one.

## Settings

The bots are tuned from the **Rules tab** of the admin page (category Bots), the admin HTTP routes and the MCP server, like every game setting
([GAME_SETTINGS.md](GAME_SETTINGS.md)), and only by the **owner**: two settings groups, both owner only
([research/CONFIG_ENGINE.md](research/CONFIG_ENGINE.md), section 4). A plain admin, an MCP key that is not the owner's write key and the
browser never see a key, a value, a change-log line, a preset entry or a tool of them; the game servers get both in the config they fetch
(`GET /gameplay`, their API key) and play by them from the next tick. No setting names a bot or a player.

**`bots`** (`BotOptions`): what was the game server's appsettings section `BotConfiguration`, which is gone (each default is the value it had;
a variable that still sets it, `BotConfiguration__TargetSnakes=12`, is ignored).

| Key | Default | What |
| --- | --- | --- |
| `bots.enabled` | true | one switch for every bot |
| `bots.targetSnakes` | 8 | snakes a room is filled up to, people and bots together (never above the room capacity) |
| `bots.maxBotsPerRoom` | 8 | never more bots than this (the bots a host asks for are not capped by it) |
| `bots.inPrivateRooms` | false | bots in rooms joined by invite, without their host asking for them |
| `bots.spawnIntervalSeconds` | 4 | from one bot coming in to the next |
| `bots.fillAtOnce` | true | the first person in a room finds all of its bots there |
| `bots.maxStartScore` | 40 | the most mass a bot that fills a room starts with (random up to it) |
| `bots.lingerSeconds` | 60 | how long bots stay after the last person left or died |
| `bots.minScoreToShoot` | 6 | mass a bot keeps before it spends any on shots |
| `bots.shotChance` | 0.1 | 0 to 1: how eager bots are to shoot; 0 = never |
| `bots.headShotEagerness` | 3 | how many times as eager when a head is lined up, not a body (the chance never passes 1) |
| `bots.minScoreToBoost` | 15 | mass a bot keeps before it spends any on boosting |
| `bots.reactionSpread` | 0.3 | 0 to 0.9: how much its reactions and the gaps between its thoughts vary, either way; 0 = clockwork |
| `bots.maxAimErrorDegrees` | 8 | 0 to 45: how far off the clumsiest aim is at half the range of a shot (the sharpest: `botBrain.sharpestAimShare` of it) |
| `bots.steeringNoiseDegrees` | 4 | 0 to 30: how much the least composed hand shakes when it steers (the steadiest: none) |
| `bots.slipChance` | 0.06 | 0 to 1: how often the least composed bot slips (the most composed: `botBrain.steadiestSlipShare` of it) |
| `bots.goalSeconds` | 6 | 1 to 60: how long a bot keeps a goal, on average (a hunt 1.5 times, a prize 4, the vault 6: `botBrain.*SecondsFactor`) |
| `bots.minScoreForObjectives` | 25 | mass a bot keeps before it goes for the vault or the turret; under half of it, it stops shooting them |
| `bots.objectiveShotChance` | 0.6 | 0 to 1: how readily a bot set on the vault or the turret fires at it when its aim is on it |

The names bots play under are not a setting: the built-in list and the made-up ones after it (`BotNames`). `BotOptions.Names` is for tests only,
never stored nor sent.

**`botBrain`** (`BotBrainOptions`, every setting **Advanced**): the constants of the brain, each with the number it had in code as its default
(113 of them; the full list with labels, ranges and units is the schema). They are read by `BotBrain`, `BotGoals`, `BotAim`, `BotDifficulties`,
`BotSkill.From` and `BotRunner`, and by the manager for the skill points of a bot (`likedBranchWeight`). Some of them:

- the personality, drawn when a bot is born, so a change counts from the next bot (`nextLife`): `lookaheadLeast` / `lookaheadMore` (140 + 160),
  `senseLeast` / `senseMore` (350 + 450), `reactionLeastMilliseconds` / `reactionMoreMilliseconds` (110 + 240), and the bands of the difficulties
  `lowBandTop` (0.35), `highBandBottom` (0.65), `easyAggressionTop` (0.3), `hardAggressionBottom` (0.6);
- what it sees: `sightRadius` (460), the points of a head's way and a shot's line it keeps out of (`headWaySteps` 3 every `headWayStepHeads` 2
  heads, `shotWaySteps` 6 every `shotWayStepHeads` 3);
- how it steers and aims: `dangerWeight` (4), `dangerAtSight` (0.55), `widthMargin` (1.5), `aimConeDegrees` (30), `shotDistance` (420),
  `sharpestAimShare` (0.15), `clumsiestLead` (0.4);
- its goals: `reconsiderChance` (0.06), `stickiness` (2), `fleeReach` (260), the zone (`zoneEdgeShare` 0.85, `zoneDepth` 0.75,
  `approachLeast` / `approachMost` 150 / 500), and the weights and times of feeding, hunting, a prize, the vault and the turret.

Each least must stay at or under its most (`highBandBottom` over `lowBandTop`, `overshootMostDegrees`, `lateMostShare`, `approachMost`,
`fleeMostSeconds`, `goalMostShare`); a value out of its range is refused on its key, and a config that does not hold up is refused whole by the
game servers. What stays in code, on purpose (algorithm internals): the candidate headings the steering tries, the 11 patches of the grid
food piles are weighed on, the room for 4 decisions made and not acted on yet (a bot thinks about as often as it reacts, so it is seldom
full), and the 5 s a bot keeps what it knows of its own cooldown perks before working it out again (a cache: a new perk or food eaten
counts at once).

MCP: `rules_bots` and `change_rules_bots` (the generated pair of the category, with the bot careers too) are listed for the owner's write key
only; `game_settings` and the other generic tools show the groups to the owner alone.
