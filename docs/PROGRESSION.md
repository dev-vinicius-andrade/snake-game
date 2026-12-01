# Progression: experience and levels

A player with an account earns **experience** (XP) by playing, and its experience makes its **level**. This is the first round of the
progression system: levels are shown, and change no rule of the game yet. The rounds that follow (a skill tree bought with a point per
level, rooms that ask for a level) are at the end.

## Experience

Experience is given by the manager when a game server reports a life (`POST /accounts/{id}/stats`, [ACHIEVEMENTS.md](ACHIEVEMENTS.md)),
the same way as coins ([COSMETICS.md](COSMETICS.md)). The game server counts nothing new and a client never says what it earned.

| For | Experience (`XpRules`) |
|---|---|
| A life | 1 for every 2 foods eaten, 15 per kill, 30 per feat of an event (a bounty claimed, a vault opened or a maze prize taken, a zone survived, a turret brought down), 1 for every 12 seconds played (5 a minute); at most 400 for one life |
| An achievement the life unlocked | 100 each |
| The first life reported in a UTC day | 100 |

- A report that was already applied gives nothing.
- Like the coins, the experience is added right after the stats of the report are saved, not in the same transaction, and a failure to
  give it is logged and never fails the report. Reading is not as forgiving: the profile, the players pages and the rankings ask for
  levels, so the table (the migration below) must be there before a manager with experience starts.
- **Guests earn nothing**: nothing is kept for a snake without an account.
- The numbers are a first guess from a life of about 3 minutes, 70 foods and 1 kill (about 65 experience). They are constants of
  `XpRules`, not yet settings.

## Levels

Going from level `n` to `n + 1` takes `100 × n` experience, so a level is reached at 0, 100, 300, 600, 1000... (`XpRules.XpToReach`).
The highest level is 30 (43 500 experience); experience is still counted beyond it. At about 65 a life: level 5 in under an hour,
level 10 in about 3.5 hours, level 30 in about 33 hours.

## Bot snakes

A bot is a disguise of a player ([BOTS.md](BOTS.md)), so it earns experience on its account **by exactly the same rule as a person, the
time played included**. The stats of every account are public, so a level that did not follow from them would tell a bot from a person.
(The one thing a bot does not get for time played is the achievement, as before, and so not the 100 experience of that unlock: that is
the same for any account that did not unlock it.) Nothing in any answer says which accounts are bots.

## What is told, and to whom

| Where | What |
|---|---|
| `POST /accounts/{id}/stats` (api key) | the answer has `xp: { earned, total, level, intoLevel, forNext, leveledUp }` when the report gave experience, else `null` |
| Game hub event `XpEarned` | the same object, to the connections of the account only, next to `CoinsEarned` |
| `GET /accounts/me/profile` (bearer) | `progress: { total, level, intoLevel, forNext }` |
| `GET /players`, `GET /players/{key}`, `GET /leaderboard` (anyone) | `level` of each account; left out on the rankings for a snake without an account |

`intoLevel` is the experience earned since the level was reached and `forNext` what the level takes; both are 0 at the highest level.
**Only the level is public.** The experience itself is told to its owner alone.

A game server or a manager that does not know experience leaves the field out or ignores it, so the two can be deployed in any order.

## Site

- The death screen says the experience the life gave, shows the bar of the level, and says when a level was reached
  (`SessionOverlay`, `components/progress/LevelBar.vue`).
- The profile shows the bar of the level above the stats.
- The rankings of the lobby, the list of players and the page of a player show the level next to the name
  (`components/progress/LevelTag.vue`).
- Not yet: the level on the ranking inside a room. The game server is not told levels at join; that comes with the rooms that ask for one.

## Storage

With a database: `progress` (`account_id`, `xp`, `last_daily_on`, `version` as a concurrency token). Migration `Progression`: it creates
the table and **fills it for every account from the stats it already has** (hand-written SQL in the migration: foods / 2, 15 a kill, 30
a feat, play seconds / 12, 100 an achievement unlocked; the cap of a life and the daily experience cannot be known from totals and are
left out). People and bots alike. It changes nothing else. **Ready, not applied; apply it before the new manager starts** ([DATABASE.md](DATABASE.md)).

Without a database: memory only, gone at restart.

Code: `Accounts/Progression.cs` (`XpRules`, `ProgressionService`, `IProgressStore`), `Persistence/EfProgress.cs`.

## Rounds to come (design, not built)

1. **Done:** experience and levels.
2. A skill tree: a point per level, spent on small permanent bonuses made of the effects perks already have ([PERKS.md](PERKS.md)).
3. The game server applies the skills of a snake, capped by the room.
4. Room tiers: a room asks for a level, caps how much skills count (none in the open room, so a new player and a guest play the game as
   it is today), and gives more experience and coins.
5. What makes a tier harder: sharper bots, wilder events, rewards that are only there.
6. Skills that need new effects (base speed, a head start).
