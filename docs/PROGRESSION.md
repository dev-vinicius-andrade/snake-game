# Progression: experience, levels and skills

A player with an account earns **experience** (XP) by playing, and its experience makes its **level**. Each level past the first gives a
**skill point**, spent on a small tree of permanent bonuses ([Skill tree](#skill-tree)). Skills count only in a room that lets them: **not
in open rooms**, so a new player and a guest play there the game as it always was. The rounds still to come (rooms that ask for a level)
are at the end.

## Experience

Experience is given by the manager when a game server reports a life (`POST /accounts/{id}/stats`, [ACHIEVEMENTS.md](ACHIEVEMENTS.md)),
the same way as coins ([COSMETICS.md](COSMETICS.md)). The game server counts nothing new and a client never says what it earned.

| For | Experience (`XpRules`, settings `progression.*`) |
|---|---|
| A life | 1 for every 2 foods eaten, 15 per kill, 30 per feat of an event (a bounty claimed, a vault opened or a maze prize taken, a zone survived, a turret brought down), 1 for every 12 seconds played (5 a minute); at most 400 for one life |
| An achievement the life unlocked | 100 each |
| The first life reported in a UTC day | 100 |
| Rule mechanics (`GiveXp`, [RULE_MECHANICS.md](RULE_MECHANICS.md#coins-and-experience-in-the-report)) | what the rules gave in the life, at most 400 a life and 2000 an account a UTC day |

- A report that was already applied gives nothing.
- Like the coins, the experience is added right after the stats of the report are saved, not in the same transaction, and a failure to
  give it is logged and never fails the report. Reading is not as forgiving: the profile, the players pages and the rankings ask for
  levels, so the table (the migration below) must be there before a manager with experience starts.
- **Guests earn nothing**: nothing is kept for a snake without an account.
- The numbers are a first guess from a life of about 3 minutes, 70 foods and 1 kill (about 65 experience). They are **game settings**,
  category Progression ([GAME_SETTINGS.md](GAME_SETTINGS.md)): `progression.maxPerLife` (400), `foodsPerXp` (2), `perKill` (15), `perFeat` (30),
  `secondsPerXp` (12), `perAchievement` (100), `daily` (100), `maxLevel` (30), `xpPerLevelStep` (100) and the formula `xpToReachFormula`.
  The manager reads them from the gameplay config at each report and each look at a level, so a change counts from the next one; the game
  servers never use them.

## Levels

Going from level `n` to `n + 1` takes `100 × n` experience, so a level is reached at 0, 100, 300, 600, 1000... (`XpRules.XpToReach`).
The highest level is 30 (43 500 experience); experience is still counted beyond it. At about 65 a life: level 5 in under an hour,
level 10 in about 3.5 hours, level 30 in about 33 hours.

The experience a level takes is the formula `progression.xpToReachFormula` (input `level`, 1 to 100), by default
`xpPerLevelStep * level * (level - 1) / 2`, which gives exactly the table above (a test compares levels 1 to 30). The first level always takes
0, whatever the formula says, and a change is refused when a level up to the highest would not take more than the one before. A level is
worked out from the experience an account has, so **changing the formula, the step or the highest level moves every account to the level its
experience now makes** at its next look; nothing stored changes. An account left with more ranks spent than its new level gives plays
without skills until it takes some back or levels up again ([Skill tree](#skill-tree), how skills reach a game server).

## Bot snakes

A bot is a disguise of a player ([BOTS.md](BOTS.md)), so it earns experience on its account **by exactly the same rule as a person, the
time played included**. The stats of every account are public, so a level that did not follow from them would tell a bot from a person.
(The one thing a bot does not get for time played is the achievement, as before, and so not the 100 experience of that unlock: that is
the same for any account that did not unlock it.) Nothing in any answer says which accounts are bots.

## What is told, and to whom

| Where | What |
|---|---|
| `POST /accounts/{id}/stats` (api key) | the answer has `xp: { earned, total, level, intoLevel, forNext, leveledUp, rules }` when the report gave experience, else `null`; `rules` is the part of `earned` rule mechanics gave |
| Game hub event `XpEarned` | the same object (`rules` left out when 0), to the connections of the account only, next to `CoinsEarned` |
| `GET /accounts/me/profile` (bearer) | `progress: { total, level, intoLevel, forNext }` |
| `GET /players`, `GET /players/{key}`, `GET /leaderboard` (anyone) | `level` of each account; left out on the rankings for a snake without an account |

`intoLevel` is the experience earned since the level was reached and `forNext` what the level takes; both are 0 at the highest level.
**Only the level is public.** The experience itself is told to its owner alone.

A game server or a manager that does not know experience leaves the field out or ignores it, so the two can be deployed in any order.

## Site

- The death screen says the experience the life gave, the part rule mechanics gave (**Bonuses**, when any), shows the bar of the level, and
  says when a level was reached (`SessionOverlay`, `components/progress/LevelBar.vue`).
- The profile shows the bar of the level above the stats.
- The rankings of the lobby, the list of players and the page of a player show the level next to the name
  (`components/progress/LevelTag.vue`).
- Not yet: the level on the ranking inside a room. The game server is not told levels at join; that comes with the rooms that ask for one.

## Storage

With a database: `progress` (`account_id`, `xp`, `last_daily_on`, `rule_xp_on` and `rule_xp_today`: the experience rule mechanics paid on a UTC
day, migration `RuleRewardsPerDay`; `version` as a concurrency token). Migration `Progression`: it creates
the table and **fills it for every account from the stats it already has** (hand-written SQL in the migration: foods / 2, 15 a kill, 30
a feat, play seconds / 12, 100 an achievement unlocked; the cap of a life and the daily experience cannot be known from totals and are
left out). People and bots alike. It changes nothing else. **Ready, not applied; apply it before the new manager starts** ([DATABASE.md](DATABASE.md)).

Without a database: memory only, gone at restart.

Code: `Accounts/Progression.cs` (`XpRules`, `ProgressionService`, `IProgressStore`), `Persistence/EfProgress.cs`; the settings record
`ProgressionOptions` (`Domain.Game/Accounts`).

## Skill tree

### Points

An account has **one point for each level past the first** (`SkillTree.PointsAt`): none at level 1, 29 at level 30. A point is spent on
one rank of one skill; **taking every point back is free** and can be done at any time. The tree holds 45 ranks, so a level 30 account
(29 points) must choose: no account can max everything.

### The tree

Every skill is an effect a perk already has ([PERKS.md](PERKS.md)), combined with the perks the way perks of the same effect combine
(strengths add up, shares take their part of what is left and never pass the floors of the perks). The first skill of each branch needs
nothing; the other two need **2 ranks** of it. Numbers are where skills count in full; a room scales them (below).

| Branch | Skill (`id`) | Effect | Per rank | Ranks | At the cap | Needs |
|---|---|---|---|---|---|---|
| Shooting | Steady aim (`aim`) | `Precision`: the shots of a volley closer together | 4% | 5 | 20% tighter fan | |
| Shooting | Quick hands (`reload`) | `FasterReload`: shorter wait between shots | 2% | 5 | 10% | aim 2 |
| Shooting | Long shot (`range`) | `ShotRange`: shots fly farther | 3% | 5 | +15% range | aim 2 |
| Body | Thick scales (`armor`) | `Armor`: less mass lost to shots | 2% | 5 | 10% | |
| Body | Mending (`regeneration`) | `Regeneration` points | 0.2 | 5 | 1 point: 3 mass a minute | armor 2 |
| Body | Weathered (`resistance`) | `EventResistance`: less mass lost to lightning, meteors, mines, zone | 4% | 5 | 20% | armor 2 |
| Harvest | Food sense (`magnet`) | `Magnet`: food pulled in around the head | 6 units | 5 | 30 units | |
| Harvest | Deep lungs (`boost`) | `EfficientBoost`: more boost per mass | 3% | 5 | 15% | magnet 2 |
| Harvest | Scavenger (`plunder`) | `Plunder`: share of a killed snake's mass taken at once | 1% | 5 | 5% | magnet 2 |

**A maxed tree is small on purpose.** Every skill maxed at once (which takes 45 points, more than anyone has) would give: a fan 20%
tighter, 10% faster reload, 15% more range, 10% less mass lost to a shot, 3 mass a minute, 20% less from events, a 30 unit magnet, 15%
more boost and 5% plunder. Compare single perks: the built-in armor perk alone is 20%, the magnet perk 60 units, the regeneration perk 9
mass a minute. `SkillTreeOptions.EnsureValid` refuses a skill that gives more than a quarter of any share (or of the range), 60 units of
magnet or 2 points of regeneration at its cap, a skill that is there twice, a prerequisite that is not another skill of the tree, one that
needs a skill that itself needs another (the tree is two steps deep), or more ranks of a prerequisite than it has.

- **Range** is still capped as it always was: never past `SnakeRules:MaxShotRangeFactor` times the base, and never past 40% of the
  smaller side of the room ([ROOMS.md](ROOMS.md#the-map-of-a-room)). In a small room a shot already flies as far as the room allows, so
  the range skill adds nothing there.
- **Aim** only changes anything for a snake that fires more than one shot a volley (the twin and triple shot perks).
- Skills that would need effects of their own (a faster base speed, a head start) are not in the tree: round 6.

The rule is `SkillTree` (`src/Domain/Domain.Game/Rules/SkillTree.cs`): the points of a level, checking an allocation (an unknown skill, a
rank over its cap, more points than the level gives, a prerequisite not met), spending one point, what counts of some ranks
(`Counted`), and what a set of ranks adds to the effects of a snake (`Apply`). The numbers are game settings (category Progression,
group `skillTree`, [GAME_SETTINGS.md](GAME_SETTINGS.md)): `skillTree.pointsPerLevel` (1), `skillTree.ranksNeeded` (2, the ranks of a
branch's first skill the others need), per skill `<skill>PerRank` and `<skill>Ranks` (`aimPerRank` 0.04, `aimRanks` 5, ...: the table
above) and `skillTree.mostEventResistance` (0.95, what perks and the resistance skill together never pass); the floors that reload, armor
and aim stop at are the perks' (`perkTuning.min*`, [PERKS.md](PERKS.md#side-numbers-game-settings)). The shape of the tree (the nine
skills, their branches and effects, which needs which) is fixed, and the ceilings above refuse a change past them. The manager (spending
points, the tree shown) and the game servers (what the skills do) both build the tree from the config in force (`SkillTree.Of`), so a
change counts on both from the next call.

### How much skills count in a room

A room has a **skill cap**, from 0 (skills do not count at all) to 1 (in full), in its gameplay choices (`RoomGameplay.Skills`, wire key
`skills`). Everything a skill gives is multiplied by it.

- **Open rooms: 1.** A public room is made with no choices, and a room that says nothing counts skills in full, people and bot snakes
  alike. The bonuses are small on purpose (about half of what the matching perk gives at its cap), so a guest or a new player is behind
  by a little, not out of the fight.
- **Private rooms:** the host picks it in the **Create private room** dialog (**Skills**: count in full, the default, count half, do
  not count; the choices come from `GET /gameplay/toggles`, `skills: { caps: [0, 0.5, 1], defaultCap: 1 }`), and it travels with the
  room as `"skills": "0.5"` or `"skills": "0"`, left out when it is 1. A site that is not offered the choice sends none, which is in full.
- An administrator's **Configure** of a room keeps the cap when it says nothing of it (the admin page does not show it yet).
- Room tiers (round 4) will set it for the harder rooms.

### Bot snakes

A bot plays on an account with a level like a person's ([BOTS.md](BOTS.md)), so it has skills like a person of its level: **it spends
every point its level gives**, one at a time on a skill it can take, leaning to a branch of its own, always the same for the same account
(`SkillTree.AutoSpend`, seeded by the account id). Nothing of it is stored: the manager works it out from the level each time a game
server asks for its bots (`POST accounts/bots` answers `skills` per bot). Skills count for a bot exactly where they count for a person.
The bots a host asks for in a private room (`BOT_` names) have no account and so no skills. No answer a browser can read tells the skills of
any account but the caller's own, so skills tell nothing of who is who.

### Wire and HTTP

| Where | What |
|---|---|
| `GET /skills` (anyone) | `{ pointsPerLevel, skills: [ { id, branch, effect, perRank, maxRanks, requires?, requiresRank? } ] }` |
| `GET /accounts/me/skills` (bearer) | the same, and `level`, `points`, `spent`, `free`, `ranks: { aim: 2 }` |
| `POST /accounts/me/skills/{id}/spend` (bearer) | the same answer after one point more; `404 unknownSkill`, `409 rankOverCap`, `409 notEnoughPoints`, `409 prerequisiteMissing` |
| `POST /accounts/me/skills/reset` (bearer) | the same answer with every point free |
| `PlayerJoinPayload.skills` (manager to game servers) | the ranks of a signed-in player as `aim:2,range:1`; left out for none and for a guest |
| `POST accounts/bots` (api key) | each bot also has `skills`, in the same form |
| `GET /gameplay/toggles` (anyone) | `skills: { caps, defaultCap }` |
| Room gameplay (`POST /rooms`, room created, heartbeat) | `skills`: the cap as text, left out when it is 0 |

`401 invalidToken` for a bearer that is no account, as everywhere. Every addition is a new field: a game server that does not know
`skills` ignores it (and plays without skills), and a site that is not told offers nothing. Skills that cannot be read when a player joins
never keep it out: it plays without them. The ranks are only sent once checked against the level of the account (none at all when they are
more than the level gives, which only a tree changed by hand, or a change of the experience levels take, could leave).

The game server keeps the ranks on the player (`IPlayer.Skills`, never sent to any client) and adds them to the effects of its perks,
scaled by the cap of its room (`GameStateService.WithSkills`).

### Site

`/skills` (`views/skills`, `components/skills/SkillPoints.vue`, `SkillBranch.vue`, `SkillCard.vue`, logic in `game/skills.ts` and
`composables/useSkills.ts`), reached from a **Skills** tile on the home page, from the profile window and from the profile page. It says
the level and the free points, each branch with each skill's rank of its cap, what it gives now and what the next rank gives, what a locked
skill needs, **Spend a point** and **Take all points back**. It says plainly that skills count only in private rooms whose host lets them
(and in the harder rooms to come), and not in open rooms. A guest sees the tree and that it needs an account. The host's choice is in
`components/rooms/RoomActions.vue` (`game/roomSkills.ts`).

### Storage

With a database: `skill_allocations` (`account_id`, `ranks` as `aim:2,range:1`, `version` as a concurrency token), one row per account
that spent a point. Migration `SkillTree`: it only creates that table. **Ready, not applied; apply it before the new manager goes live**
([DATABASE.md](DATABASE.md)). Without the table that manager still lets everyone join and play (a join whose skills cannot be read goes
through without them), but the Skills page answers `500`.

Without a database: memory only, gone at restart.

Code: `Accounts/Skills.cs` (`SkillService`, `ISkillStore`), `Persistence/EfSkills.cs`, `Controllers/SkillsController.cs`.

## Rounds to come

1. **Done:** experience and levels.
2. **Done:** a skill tree, a point per level, spent on small permanent bonuses made of the effects perks already have ([Skill tree](#skill-tree)).
3. **Done:** the game server applies the skills of a snake, capped by the room (in full in open rooms, a host's choice in a private room).
4. Room tiers: a room asks for a level, may cap how much skills count, and gives more experience and coins.
5. What makes a tier harder: sharper bots, wilder events, rewards that are only there.
6. Skills that need new effects (base speed, a head start).
