# Bot snakes

Computer players that keep a room alive, so nobody plays alone. They live in the game server, inside the game loop of each room.

## What they do

- The first person in a room finds it running: all of its bots come in at once (`FillAtOnce`), each with a random mass up to `MaxStartScore`, as if it had played a while. After that, and with `FillAtOnce` off, bots come in one at a time (every `SpawnIntervalSeconds`). The room holds `TargetSnakes` snakes, people and bots together. The more people, the fewer bots: each person that joins takes the place of a bot at once (the smallest bot leaves), and bots never keep a person out.
- A room is never filled beyond the people it holds: with a capacity under `TargetSnakes` it is filled up to its capacity, so a room full of people has no bot at all.
- A room for fewer people than the server takes has a smaller map ([ROOMS.md](ROOMS.md#the-map-of-a-room)), so it is filled in proportion: up to `TargetSnakes` times its capacity over `MaxPlayersPerRoom`, rounded up (8 snakes in a public room of 30, 5 in a room for 16, 3 for 8, 1 for 2; `BotOptions.BotsWanted`). Public rooms are all of the full capacity, so this only changes private rooms with `InPrivateRooms` on.
- A bot is a player like any other to the rules: it eats, grows, earns perks, boosts, shoots, dies and drops its mass. It is in the ranking under its name (the built-in names are the kind of nickname people type in: `luca_07`, `Mari`, `pedro.h`), and world events (bounty, zone, mines, lightning) treat it like a person. Killing a bot counts as a kill.
- A bot never has the name of a person in the room: it picks a name nobody there uses, and when a person comes in under the name a bot has (case does not matter), that bot leaves.
- A bot never has the name of a real player either: the game server asks the manager every five minutes which of the bot names are the username or display name of an account (`POST accounts/names/in-use`, API key) and leaves those out. With every name out, a bot gets one with a number.
- Bots differ: each gets a random skill (how far it sees, how fast it reacts, how aggressive it is), so some are easy to trap and some are not.
- When the last person leaves or dies, the bots play on for `LingerSeconds`, so a player who comes back finds the room as it was. After that they leave and the empty room costs nothing.
- Private rooms (joined by invite) get no bots unless `InPrivateRooms` is on.

## What they do not count for

- **Room capacity**: bots take no place. `MaxPlayersPerRoom` and the host limit count people only, and a person can always join while the room is not full of people, however many bots are in it.
- **The empty-room sweep**: the count that closes abandoned private rooms is people only. The lobby is told both: the people, and the snakes a person that joins plays with (`BotRunner.BotsFor`), and it shows the snakes ([ROOMS.md](ROOMS.md)).
- A person's kill of a bot is counted for the person.

## Bot accounts

A bot is a disguise of a player, so it has what a registered player has: an account, with stats, achievements and a place on the rankings
([ACHIEVEMENTS.md](ACHIEVEMENTS.md)).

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
  the rankings, like a player that quit (`accounts.bot_retired_at`), and nothing says it was a bot. Settings: section `BotCareer` of the
  manager (`Enabled`, `MaxAchievements`, `MaxBestScore`, `MaxGames`, `Spread`).
- **Nothing above rare.** A bot unlocks no achievement of the epic tier or above, and never a unique one
  ([ACHIEVEMENTS.md](ACHIEVEMENTS.md), Tiers): those are for people.
- **Each plays since a day of its own.** Bot accounts are made many at once, so the same "playing since" day on all of them would give
  them away. The page of a bot shows a moment up to 30 days before its account was made, worked out from the account id
  (`BotAccountService.PlayingSince`): always the same for a bot, and nothing stored changes, so it holds for the bots made before this too.
- **A new bot takes its place, under a new name.** The name of a bot that stopped is never played under again. The game server learns
  the retired names with the accounts (`POST accounts/bots` answers `retired`), keeps them out like the names of people, and asks for one
  more name for each one used up: after the 50 built-in names come made-up ones of the same kind (`BotNames.Pool`: `dani_42`, `Hugo`,
  `xteox`, `juca2012`...), a list without end that is the same on every server. Names given in `BotConfiguration:Names` are never added
  to: when those run out, bots get a name with a number.
- **A bot earns nothing for time played.** It is in a room whenever a person is, so the hours come to it for nothing, and a badge for them
  would be unfair next to a person who earned it: a bot account never unlocks an achievement on `playSeconds`
  (`AchievementService.NotEarnedByBots`). The time is still counted, like everything a bot does in a life, so the stats of a bot on its
  player page read as a player's.
- **A bot earns coins and wears what it buys** ([COSMETICS.md](COSMETICS.md)): by the same rules as a person, and after a life that gave
  coins it sometimes buys something others see (a skin, a glow, eyes, a trail, a burst) that it can afford and wears it, so bots do not all look plain next to people who shop. The game
  server learns what each wears with its account.
- Nothing is sent to a bot: no snapshots, scores or events.

## How a bot decides

`BotBrain` (pure, no state, no randomness) is asked a few times a second, per bot:

1. Where it wants to go: the middle of the safe zone when it is near its edge or outside; else the food worth most for the way (value over distance, so a prize or what a dead snake left wins over a crumb); else it wanders.
2. It looks at eleven ways around its heading and drops the ones with something in them as far as it sees: bodies of other snakes and where their heads are going, shots and their line, mines, pending strikes, the boss. A blocked way is taken only when every way is blocked.
3. It boosts to a rich food when it has mass to spare and likes a chase.
4. It shoots, sometimes, when another snake is straight ahead in range and it has mass to spend (`ShotChance`, scaled by its aggression).

Distances are the short way round the world, which wraps. Maze walls are not avoided: they cost mass, they do not kill.

## Code

| What | Where |
| --- | --- |
| Settings, names, telling a bot from a person (`BotIdentity`) | `src/Domain/Domain.Game/Rules/BotOptions.cs` |
| The decision | `src/Domain/Domain.Game/Rules/BotBrain.cs` |
| Bringing bots in and out, acting on decisions | `src/Domain/Domain.Game/Services/BotRunner.cs` |
| Called every frame, per room | `GameWorkerService.ProcessRoomAsync` |
| People-only counting | `PlayerRoomService.CountPlayers`, `IsRoomFull`, `ConnectPlayer` |

A bot is a player whose id (the connection id of a person) starts with `bot:`. `BotRunner` runs in the loop of the room, like the world event runners, because it reads and changes the room: a separate worker would race the simulation.

Tests: `BotBrainTests`, `BotRunnerTests` (Domain.Game.Tests), and `BotPlayTests` (Application.Game.Server.Tests), which steps a real room with one person for two minutes and checks that the bots come, eat and mostly stay alive.

## Settings

Section `BotConfiguration` of the game server's `appsettings.json` (env vars: `BotConfiguration__TargetSnakes=12`, ...). Read at startup.

```jsonc
"BotConfiguration": {
  "Enabled": true,             // one switch for every bot
  "TargetSnakes": 8,           // snakes a room is filled up to, people and bots together (never above the room capacity)
  "MaxBotsPerRoom": 8,         // never more bots than this
  "InPrivateRooms": false,     // bots in rooms joined by invite
  "SpawnIntervalSeconds": 4,   // from one bot coming in to the next
  "FillAtOnce": true,          // the first person in a room finds all of its bots there
  "MaxStartScore": 40,         // the most mass a bot that fills a room starts with (random up to it)
  "LingerSeconds": 60,         // how long bots stay after the last person left or died
  "MinScoreToShoot": 6,        // mass a bot keeps before it spends any on shots
  "ShotChance": 0.1,           // 0 to 1: how eager bots are to shoot; 0 = never
  "MinScoreToBoost": 15,       // mass a bot keeps before it spends any on boosting
  "Names": []                  // names bots play under; empty = the built-in list
}
```
