# Stats and achievements (contract)

Signed-in players (see [ACCOUNTS.md](ACCOUNTS.md)) have stats kept over all their lives. Guests have none. Achievements are unlocked **only by the
game server and the manager**, from what the server saw: a client never says it earned something.

## Flow

1. The client joins with `Authorization: Bearer <device token>` on `POST /join` (optional). The manager checks it (`AccountService.Authenticate`):
   a token that is present but not valid is `401 { "error": "invalidToken" }`; a valid one puts `AccountId` and the display name (`Name#09291`, which
   replaces the nickname) in the `PlayerJoinPayload` sent through RabbitMQ. No token: a guest, as today.
2. The game server tags the player with the account id and counts what happens in each life (`LifeStats`).
3. When a life ends (death, leaving, disconnect) the game server sends the numbers to the manager, once, and the manager answers with the
   achievements that this unlocked. The game server then tells the player's connection (`AchievementsUnlocked`).
4. The client shows a toast, and the profile page shows all stats and achievements.

## Stats (`StatKeys`)

Counters (the manager adds): `games` (1 per life that began), `deaths`, `kills`, `foods` (foods actually eaten, not the credit), `prizes`, `bossKills`
(turret brought down by the last shot), `lightningHits` and `meteorHits` (times the snake lost mass to a strike), `playSeconds`,
`shotsFired` (every shot of a volley), `shotsHit` (shots that hit another snake, head or body), `damageDealt` (the mass its shots took off other
snakes, head or body, all a snake had for a shot that killed it: a snake's mass is its life, [GAME_DESIGN.md](GAME_DESIGN.md) section 3),
`segmentsBroken` (the segments that mass was worth: how much shorter its shots made the other snakes, counted by the mass a segment of each
holds, `SnakeSizeRules.SegmentMass`, so a hit on a fat snake at full length, which loses width before length, still counts; the parts add up
over the life) and `boostSeconds` (time spent boosting).
Maxima (the manager keeps the highest): `bestScore` (peak mass of one life), `longestSnake` (peak number of segments), `bestKillsInLife`,
`longestLife` (seconds of the longest life), `bestFoodsInLife` (foods eaten in one life), and the best of one life for the hard
achievements: `bestKillsIn30s` (the most kills that fell within 30 seconds from the first to the last, a window that slides:
`LifeStats.KillRun`), `bestBossKillsInLife` (turrets brought down), `bestPrizesInLife`, `bestBountiesInLife`, `bestSnakesEatenInLife`,
`bestSegmentsBrokenInLife` and `bestShotsHitInLife`.

**Since a snake's mass is its life** (2026-12-01) `damageDealt` is mass, not the hit points of segments: a hit between two snakes of 20
takes 3, between two of 200 takes 16, where a body hit used to do 40 points. `segmentsBroken` counts every shot by the mass it took, where it
used to count a segment only when a run of hits broke it: a hit between snakes of 20 is worth 3. So the achievements on damage
(`wrecking-ball` 500, `demolition` 5000, `annihilator` 50000) take longer than they did, and the ones on segments (`chop-chop` 10,
`butcher` 100, `shredder` 1000, `meat-grinder` 50 in one life) come sooner. Their thresholds are rows an administrator can change on the
admin page; the keys did not change, so nothing stored had to.

Reports from a game server that does not know a newer stat just leave it out, and a manager ignores a stat it does not know, so the two can be
deployed in any order.

## Achievements (`Achievements.Defaults`)

An achievement is `{ id, icon, stat, threshold }`: unlocked when the stat is at least the threshold. Names and descriptions are in the client by id
(en and pt). The list is in `Library.Commons.Game.Domain/Entities/Achievements.cs`. The last ones of the list are the hard ones, about what one
life did and how fast: for example `one-snake-army` (10 kills within 30 seconds) and `turret-crusher` (10 turrets in one life). A new
default needs its id in `src/game/achievementIds.json`, its texts in `src/game/achievementTexts.ts` (en and pt), and its icon in
`src/game/gameIconNames.json` (or `src/game/extraIconNames.json` for a Pixelarticons or Phosphor icon) followed by `npm run icons` ([PERKS.md](PERKS.md#icons)); a new stat also needs its key in `STAT_KEYS` (`src/game/achievements.ts`) and
its label in both languages (`profile.stats`).

### Combined achievements

An achievement may ask for **1 to 4 conditions** (`{ stat, threshold }`), **all** of which must hold. The first is also the `stat` and `threshold` every
client already reads. Two scopes (`AchievementScopes`):

- `lifetime` (the default): each condition is checked against the account's totals, as for a single stat. The conditions need not be met by the same life.
- `oneLife`: every condition must hold in the **same life**, checked when that life's report arrives (`AccountStats.With`, on the report's own
  counters and maxima, not on the totals). Two lives that each did half never unlock it. A one-life achievement is checked from the next report on:
  nothing is looked up in the past, so adding one unlocks nothing retroactively.

Every stat has a value per life (a report holds what the life added and the best of that one life), except `games` (always 1) and `deaths` (0 or 1):
those two are refused in a one-life achievement (`notPerLife`). No per-life counter was added. Only "at least" conditions exist: "no boost" cannot be said.
A unique (title) achievement stays a single condition over all lives (`combinedUnique`). Bots: a combined achievement counts all conditions against the
bot limits (nothing for time played in any condition, tier cap rare); the new ones are epic or legendary, so bots never unlock them.

Validation errors (all `400` with `{ error, message }`, the message in plain words): `invalidScope`, `tooManyConditions`, `duplicateStat`, `notPerLife`,
`combinedUnique`, plus the old ones; `409 needsMigration` without the table ([DATABASE.md](DATABASE.md)).

Wire: `GET /achievements` and `GET /badges` add `scope` and `conditions` **only** for a combined or one-life achievement (single ones keep their shape).
`GET /admin/achievements` always has them, plus `perLifeStats`, `scopes` and `maxConditions`; `PUT /admin/achievements/{id}` takes `scope` and `conditions`
(when given they replace `stat` and `threshold`). The UI never shows a stat key: conditions read as words ("Kills 5 or more"). Progress is shown per
condition over all lives; for one life it only says all must be met in one life, since the best single life is not kept.

New defaults, all `oneLife`:

| Id | Conditions | Tier | Why |
|---|---|---|---|
| `storm-warrior` | 5 kills, 600 s life, 3 lightning hits | epic | the owner's example; 5 kills in one life is rare, 10 minutes sits between survivor (5) and ghost-snake (15), three strikes need luck |
| `alpha-wolf` | 6 kills, 200 foods, 2 snakes eaten | epic | a hunter that also feeds |
| `triple-threat` | 1 turret, 1 bounty, 1 vault in one life | legendary | three different feats in one life |
| `reign-of-terror` | 10 kills, 1200 s life, score 2500 | legendary | dominance sustained for 20 minutes |

## HTTP

| Call | Auth | Body | Answer |
| --- | --- | --- | --- |
| `POST /accounts/{id}/stats` | api key (like the other game server calls) | `{ "counters": { "kills": 3 }, "maxima": { "bestScore": 120 } }` | `200 { "unlocked": ["first-blood"], "coins": { "earned": 32, "balance": 480 } }` (`coins` is null when the report gave none, [COSMETICS.md](COSMETICS.md); the answer also has `xp`, the experience the report gave, [PROGRESSION.md](PROGRESSION.md)), `404` unknown account |
| `GET /accounts/me/profile` | bearer | | `200 { account: { id, username, tag, display, createdAt }, stats: { kills: 3, ... all keys, 0 when none }, achievements: [ { id, unlockedAt } ] }`, `401 invalidToken` |
| `GET /achievements` | none | | `200 [ { id, icon, stat, threshold } ]` |
| `GET /leaderboard` | none | | `200 { entries: [ { rank, name, score } ], today: [ ... ] }`, see [Leaderboard](#leaderboard) |
| `POST /accounts/badges` | API key | `{ accountIds: [ ... ] }` | `200 { badges: [ { accountId, id, icon } ] }`, see [Badges](#badges) |
| `GET /badges` | none, or bearer | | `200 { players, signedIn, worn?, badges: [ { id, icon, stat, threshold, texts, holders, unlockedAt? } ] }`: every achievement that is on, with how many players hold it; with a bearer token also when the caller unlocked each (`unlockedAt`) and which one it wears (`worn`). A token that is not one answers as for a guest. See [Badges](#badges) |
| `POST /scores` | API key | `{ scores: [ { name, accountId?, score } ] }` | `200 { taken }`: a game server tells the best score of the lives that ended |

The stats call ignores keys it does not know (so a newer game server never breaks an older manager), refuses negative or absurd values (a counter of one
report is at most 1 000 000), and is **idempotent per report**: the body also carries `"reportId": "<guid>"` and a report already applied is acknowledged without
being applied again (`unlocked` empty).

## Players

Anyone can look at the players of the game and at what each did (`/players` and `/players/{key}` on the site, linked from the rankings of
the lobby; `views/players`, `composables/usePlayers.ts`, `components/players/PlayerRecord.vue`, which the own profile uses too).

| | |
|---|---|
| `GET /players?page=1&pageSize=25&q=ana` | no auth. `{ total, page, pageSize, players: [ { key, rank, name, score, achievements, badge?, badgeId? } ] }`: every account that ever scored, best score first; `q` keeps the ones with it in their name (their rank stays the one of the whole list). At most 100 a page |
| `GET /players/{key}` | no auth. The same of one player with `since`, `stats` (every stat) and `unlocked` (`[ { id, unlockedAt } ]`); `404` for a key of nobody |

- People and bot snakes are on it alike, the bots that stopped playing too, and nothing tells them apart ([BOTS.md](BOTS.md)).
- A guest is not on it: without an account there is nothing kept but a best score by name.
- `key` is made from the account id and cannot be turned back into it (`PlayerDirectory.KeyOf`). The account id, the tag and anything to
  sign in with are never in an answer. **The stats and achievements of an account are public**: the privacy page of the site should say so.
- The list is the 5000 best scores, kept for 30 s (`PlayerDirectory`), read from what is already stored: no table, no migration.
- `GET /leaderboard` has `player` (the key) on the entries of accounts, so a name on a ranking opens its player.

## Feats of events

Some achievements cannot be reached by playing long enough: they take doing something in the events of a room. A life counts them like any
other stat (`LifeStats`), so an administrator can make more achievements on them:

| Stat | Counted when |
|---|---|
| `bounties` | the snake kills the wanted snake while the bounty is on it |
| `mazePrizes` | the snake **opens a vault** with the last shot (`LifeStats.OpenedVault`), or takes the prize of the maze when an administrator switched the maze on. The key kept its name when the vault took the maze's place, so the achievements, the experience and the coins that read it did not change |
| `zonesSurvived` | a shrinking zone runs its course and the snake is alive (`ZoneRunner`) |
| `snakesEaten` | the snake eats **every** pellet a dead snake left, alone; a snake that left fewer than 3 pellets does not count |

Built in: `bounty-hunter` / `headhunter` (1 / 25 bounties), `maze-runner` / `labyrinth-lord` (1 / 20 vaults opened: players see them as
*Safecracker* and *Vault Lord*, the ids are from the maze), `eye-of-the-storm` /
`last-one-standing` (1 / 25 zones), `cannibal` / `devourer` (1 / 25 snakes eaten whole). With the turret (`bossKills`), lightning and
meteors, every world event but the mine field, the fruit shower and the sugar rush has its own.

## Badges

A badge is the icon shown next to the name of a player: on both rankings of the lobby and on the ranking of the room.

- It is the icon of **the hardest achievement the account unlocked** (`BadgeService`): the one of the highest tier ([Tiers](#tiers)).
  Among those of that tier, the one the fewest accounts have, bot snakes counted (they are players), then the one later in the list of
  the game. Who has what is counted at most once a minute (`IStatsStore.UnlockCounts`, one grouped query over `unlocked_achievements`). An account that unlocked nothing has no badge; a snake without an account (a guest) never has one.
- Bot snakes play on accounts ([BOTS.md](BOTS.md)), so they unlock achievements and wear badges like anyone.
- Lobby: `GET /leaderboard` has `badge` (an icon name such as `game-icons:crown`) and `badgeId` (the id of the achievement) on the entries that have one.
- Pointing at a badge says the name of the achievement and what it is for (`components/game/PlayerBadge.vue`, by `badgeId`, in the language of the site). A row without a badge keeps the place of one, so names stay in line.
- Room: a game server asks `POST /accounts/badges` (API key, `{ accountIds }`, answers `{ badges: [ { accountId, id, icon } ] }`) every 20 s
  for the accounts playing on it (`BadgeSyncWorkerService`) and sends the icon with the ranking of the room (`ScoreUpdated`, fields `badge` and `badgeId`).
  A badge earned while playing shows up within that time. A snake that just came does not wait for the round: the worker looks every 2 s for snakes it has
  not asked for yet and asks at once, so the ranking shows badges right after a join.
- The ranking of the room is sent to each player on its own (`RoomRanking`): the 10 biggest snakes, each row with its place (`rank`), the
  player's own row marked (`me`) and added after them with its real place when it is not among them. The HUD shows the place, the own
  row in its own colour, and a dashed line above it when it stands apart (`game/ranking.ts`, `GameHud.vue`).
- The badges page (`/badges`, `views/badges/index.vue`, `composables/useBadges.ts`) lists every badge with how to earn it and how rare it is
  (the share of players that hold it: `holders` of `players` from `GET /badges`, `BadgeCatalog`). Signed in, the ones held look held and the
  one worn is marked; a guest sees them all locked with a hint to sign in. The counts are of all accounts together, bot snakes included,
  and say nothing of any one account.
- **Colour by tier.** A badge is shown in the colour of the tier of its achievement, wherever it shows (next to a name and on the
  badges page): common grey, uncommon green, rare blue, epic purple, legendary gold, unique red (`BADGE_RARITY_COLORS`, `rarityOf` in
  `game/badges.ts`). The tier comes with `GET /badges`, read once for every badge on a page (`composables/useBadgeRarities.ts`); until
  that answers, or if it fails, a badge keeps its plain colour. From a manager that says no tier (an older one) the colour is worked
  out from the share of players that hold the badge, as it was before (`badgeRarity`), and is never unique.
- Not yet: the badge over the snake itself (names in the arena are drawn on the canvas), and letting a player choose which achievement to wear.

## Tiers

Every achievement has a tier that says **how hard it is, by design**: `common`, `uncommon`, `rare`, `epic`, `legendary`, and above them
`unique` (`AchievementTiers`, `AchievementDefinition.Tier`). It does not follow how many players hold the achievement: with few accounts,
most of them bot snakes that each stop after a dozen achievements, "few hold it" said nothing about difficulty, and most bots wore a
badge that read as epic.

- The game gives each of its achievements a tier in `Achievements.Defaults`. In the database the column `achievements.tier` is empty for
  them, which means "the tier the game has for this id" (`AchievementEntry.EffectiveTier`), so a tier changed in the code is seen without
  touching the table. An administrator can give any achievement a tier in the admin page; that one is stored and wins. An achievement
  made in the admin page with no tier is common.
- `GET /achievements`, `GET /badges` and `GET /admin/achievements` say `tier` (and `title`) for each achievement. `PUT
  /admin/achievements/{id}` takes `tier` and `title`; `invalidTier` when the tier is not one, or a title is asked for something that is
  not unique or not on a maximum.
- **Bot snakes unlock nothing above rare** (`AchievementService.HighestTierOfBots`), next to the rule that they unlock nothing for time
  played. A bot plays far more lives than a person, so the hard tiers would end up mostly on bots. With the easier ones a bot still
  reads as a player; nothing a browser can read says why an account lacks a hard one. Bots that unlocked an epic or legendary one
  before this rule keep it.

### How a tier is chosen (rubric)

The tier is about the work of a typical person, not about who holds it today. The yardstick: a life lasts about 3 minutes for a new player,
a good one 10 minutes or more; a room has an event every few minutes ([WORLD_EVENTS.md](WORLD_EVENTS.md)), and the one who lands the last
shot of a turret or a vault shares it with the rest of the room. A snake never has more than 192 segments (`SnakeRulesOptions.MaxLength`), and
its mass is about its length until then.

| Tier | Meaning | Typical |
|---|---|---|
| common | most players get it in their first hour | 1 to 25 lives, a first kill, a first prize, a score of 60 segments, 5 minutes alive |
| uncommon | a few hours of play, or one event that needs a bit of luck | 1 hour played, 25 kills, a first turret or vault, 150 segments, 100 foods... 400 foods |
| rare | many hours, or one good life | 10 hours played, 100 kills, 5 kills in a life, 15 minutes alive, a score of 1000 |
| epic | an exceptional life, or dozens of hours | 10 kills in a life, 30 minutes alive, 500 lives, 3 turrets in one life, 25000 foods |
| legendary | something almost nobody does | 1 hour alive, 10 kills in 30 seconds, 3 bounties in one life, 100 hours played, a score of 10000 |
| unique | a record: one holder at a time | the six titles |

How the numbers were weighed:

- **One life weighs far more than a total.** The same number in one life is a different thing from the same number over all lives:
  `unstoppable` (20 kills in one life) is legendary where `slayer` (100 kills over all) is rare. A feat that needs several rare events in
  *one* life is the hardest: a bounty is on one snake of the room, once every 4 to 10 minutes, and lasts 90 seconds, so `manhunt` (3
  bounties in one life) needs a life of a quarter of an hour at least and luck three times: legendary.
- **Events count by how often they come.** A turret every 2 to 5 minutes, a vault every 7 to 15, a bounty every 4 to 10, a zone every 5 to
  10 (per room), and only one player lands the last shot: the first one is a few hours (uncommon), ten turrets are many hours, fifty or
  twenty vaults dozens (epic), two hundred turrets are beyond that (legendary).
- **Damage and segments are almost the same number.** Since mass is life, `segmentsBroken` is about `damageDealt`, so equal numbers weigh
  alike; a total of 50 segments in one life is therefore a few good hits (`meat-grinder`: rare).
- **Length and score are about the same until 192 segments.** `giant` (150 segments) and `high-score` (200) are both uncommon. Nothing
  asks for a length above 192: `world-eater` and `titan` used to (300 and 500 segments, which no snake has) and now ask for a score of
  7500 (epic) and 15000 (legendary), the rungs above `legend` (5000, epic) and `myth` (10000, legendary).
- Lives needed: `hooked` (100 lives) is rare, `centurion` (500 lives) and `die-hard` (500 deaths) are epic.

The tier of every achievement of the game (pinned by `AchievementDifficultyTests`):

| Id | Stat | At least | Tier | Why |
|---|---|---|---|---|
| first-steps | games | 1 | common | the first life |
| regular | games | 25 | common | lives are short for a new player: within the first hour |
| marathon | playSeconds | 3600 | uncommon | an hour played in all |
| first-blood | kills | 1 | common | |
| hunter | kills | 25 | uncommon | a few hours |
| slayer | kills | 100 | rare | many hours |
| rampage | bestKillsInLife | 5 | rare | a good life; was uncommon |
| glutton | foods | 500 | common | |
| big-snake | longestSnake | 60 | common | |
| giant | longestSnake | 150 | uncommon | most of the full length |
| high-score | bestScore | 200 | uncommon | as much as `giant`; was common |
| champion | bestScore | 1000 | rare | |
| treasure-hunter | prizes | 10 | common | |
| boss-slayer | bossKills | 1 | uncommon | needs the last shot of a turret; was common |
| boss-hunter | bossKills | 10 | rare | about 10 hours of hunting; was uncommon |
| lightning-rod | lightningHits | 10 | uncommon | |
| meteor-magnet | meteorHits | 10 | uncommon | |
| veteran | playSeconds | 36000 | rare | 10 hours |
| hooked | games | 100 | rare | many hours of lives; was uncommon |
| apex | kills | 500 | epic | |
| fruit-fanatic | foods | 5000 | uncommon | |
| never-give-up | deaths | 50 | uncommon | |
| legend | bestScore | 5000 | epic | |
| world-eater | bestScore | 7500 | epic | was 300 segments, out of reach |
| prize-hoarder | prizes | 50 | uncommon | |
| turret-terror | bossKills | 50 | epic | about 15 hours of every turret, many more in practice; was rare |
| trigger-happy | shotsFired | 100 | common | |
| bullet-storm | shotsFired | 2000 | uncommon | |
| sharpshooter | shotsHit | 25 | common | |
| dead-eye | shotsHit | 300 | uncommon | |
| wrecking-ball | damageDealt | 500 | uncommon | about 100 hits, since damage is mass; was common |
| demolition | damageDealt | 5000 | rare | about a thousand hits; was uncommon |
| chop-chop | segmentsBroken | 10 | common | |
| butcher | segmentsBroken | 100 | common | about 30 hits; was uncommon |
| speed-demon | boostSeconds | 300 | common | |
| afterburner | boostSeconds | 3600 | rare | an hour of boosting is many hours of play; was uncommon |
| survivor | longestLife | 300 | common | 5 minutes alive |
| ghost-snake | longestLife | 900 | rare | 15 minutes alive; was uncommon |
| all-you-can-eat | bestFoodsInLife | 100 | common | |
| bottomless | bestFoodsInLife | 400 | rare | a very big life; was uncommon |
| first-prize | prizes | 1 | common | |
| centurion | games | 500 | epic | dozens of hours; was rare |
| die-hard | deaths | 500 | epic | dozens of hours; was rare |
| high-roller | bestScore | 2500 | epic | |
| massacre | bestKillsInLife | 10 | epic | an exceptional life; was rare |
| harvest | foods | 25000 | epic | |
| jackpot | prizes | 200 | rare | |
| storm-chaser | lightningHits | 100 | rare | |
| crater | meteorHits | 100 | rare | |
| arsenal | shotsFired | 20000 | epic | |
| sniper | shotsHit | 2000 | rare | |
| shredder | segmentsBroken | 1000 | uncommon | about 200 hits; was rare |
| annihilator | damageDealt | 50000 | epic | |
| lightspeed | boostSeconds | 36000 | epic | |
| turret-nemesis | bossKills | 200 | legendary | 60 hours of every turret at least; was epic |
| black-hole | bestFoodsInLife | 1000 | epic | a huge life; was rare |
| immortal | longestLife | 1800 | epic | 30 minutes alive; was rare |
| warlord | kills | 2000 | legendary | |
| no-lifer | playSeconds | 360000 | legendary | 100 hours |
| unstoppable | bestKillsInLife | 20 | legendary | |
| titan | bestScore | 15000 | legendary | was 500 segments, out of reach |
| myth | bestScore | 10000 | legendary | |
| bounty-hunter | bounties | 1 | uncommon | a bounty is one snake of the room, a few an hour; was common |
| maze-runner | mazePrizes | 1 | uncommon | the last shot on a vault; was common |
| eye-of-the-storm | zonesSurvived | 1 | common | |
| cannibal | snakesEaten | 1 | uncommon | every pellet of a dead snake, alone; was common |
| headhunter | bounties | 25 | epic | well over 50 hours of events; was rare |
| labyrinth-lord | mazePrizes | 20 | epic | dozens of hours of vaults; was rare |
| last-one-standing | zonesSurvived | 25 | rare | |
| devourer | snakesEaten | 25 | epic | was rare |
| blitz | bestKillsIn30s | 3 | rare | was uncommon |
| killing-spree | bestKillsIn30s | 5 | epic | was rare |
| one-snake-army | bestKillsIn30s | 10 | legendary | |
| exterminator | bestKillsInLife | 50 | legendary | |
| siege-breaker | bestBossKillsInLife | 3 | epic | a life of 10 minutes and the last shot three times; was rare |
| turret-crusher | bestBossKillsInLife | 10 | legendary | about 35 minutes alive and every turret; was epic |
| lucky-streak | bestPrizesInLife | 5 | uncommon | |
| manhunt | bestBountiesInLife | 3 | legendary | three rare events in one life; was rare |
| feast | bestSnakesEatenInLife | 5 | epic | was rare |
| meat-grinder | bestSegmentsBrokenInLife | 50 | rare | a few good hits in one life; was epic |
| gunslinger | bestShotsHitInLife | 200 | epic | |
| deathless | longestLife | 3600 | legendary | an hour alive |
| pioneer, first-reaper, first-siege, score-king, apex-killer, eternal | | | unique | the titles |

A tier changed in the code reaches the database with no migration and no `Sync`: the rows of the game's own achievements hold no tier
(`achievements.tier` is empty, so `EffectiveTier` is the code's). Only a row an administrator saved with a tier on the admin page keeps it
(the page sends the tier it shows, so saving an achievement there pins its tier at that moment: clear it in the database to follow the code again). A row
whose stat or threshold the game changed (`world-eater`, `titan`) is brought to the new one by `Achievements.Reworks` while it is still as the
game made it.

### Unique

A unique achievement has **one holder at a time, always a person** (`AchievementService.ClaimUniques`, after each report of a life):

- **First ever** (`Title` false): the first account whose stat reaches the threshold gets it and keeps it for good. The game has none
  of its own any more: one that is kept for good is out of everybody else's reach. An administrator can still make one.
- The three the game had (`pioneer`, `first-reaper`, `first-siege`) are **titles** now, under the same ids: the most fruits eaten in one
  life (300 or more), the most kills within 30 seconds (4 or more), the most turrets brought down in one life (3 or more). When a
  manager starts, a row of the catalog that is still as the game first made it is brought to this, and whoever held it for what it used
  to be loses it (`Achievements.Reworks`, `AchievementCatalog.Sync`); a row an administrator changed is left alone.
- **Title** (`Title` true, only on a maximum): it belongs to the account with the highest value of the stat, once that is at least the
  threshold. When another person reports a higher value it is taken from the holder and given to them, with the time it changed hands;
  a tie keeps it where it is. In the game: `score-king` (best score, 2000 or more), `apex-killer` (most kills in one life, 10 or more),
  `eternal` (longest life, 15 minutes or more). A title nobody holds yet is not given to an account while another person has a higher
  value: that person takes it with their next life.
- A bot snake never holds one, and its records keep no person from a title.
- The holder is the one row of `unlocked_achievements` for that achievement (`IStatsStore.HoldersOf`, `Grant`, `Revoke`). Giving one is
  done one at a time on a manager; two managers giving the same one in the same instant is not guarded against.
- On the badges page a unique one says which kind it is, and "one player holds it" instead of a share of the players.

**Migration that waits:** `AchievementTiers` adds `achievements.tier` (text, empty allowed) and `achievements.title` (boolean, false).
Until it is applied the manager cannot read the achievements from the database.

## Leaderboard

The home screen of the Vue app shows two cards, ten places each at most (`components/lobby/TopScores.vue`, `composables/useLeaderboard.ts`):
the highest scores **of all time** and the highest scores **of today**.

`GET /leaderboard`, no auth, read only:

```json
{
  "entries": [ { "rank": 1, "name": "Bia", "score": 900 }, { "rank": 2, "name": "Ana", "score": 120 } ],
  "today":   [ { "rank": 1, "name": "zeca", "score": 80 } ]
}
```

- **Everyone is on it**: people with an account, guests, and bot snakes. Nothing in the answer tells a bot from a person.
- `entries` (all time) is the `bestScore` maximum of each account (`IStatsStore.Top`; bots play on accounts of their own, [BOTS.md](BOTS.md))
  together with the best score of each snake that played without an account, by its name (case does not matter).
- `today` is the best score of the day of every snake, with or without an account. The day is the UTC day: the card starts empty at 00:00 UTC.
- A game server tells the best mass of every life that ends (`IScoreReporter`, sent in batches every 15 s by `ScoreReportWorkerService`
  to `POST /scores`; lives under 10 are not sent). The manager keeps them as score boards (`ScoreBoard`, `ScoreIntake`): one board of all
  time for the snakes without an account, and one per day for everyone. A board keeps its best 100; the board of a day is dropped two
  days later. With Postgres they are the table `scores`; without, memory only (gone at restart).
- A snake without an account is not listed under a name an account has (nobody gets on the ranking as someone else by typing their name),
  nor under a name longer than 32 characters or one the word filter blocks.
- `name` is the name other players see (the display name, else the username). The tag and the account id are never in the answer.
- One entry per account or name, with its best life. The same score shares a rank (1, 1, 3). A best of 0 is not listed.
- The manager keeps the answer for 30 s (`LeaderboardService.KeptFor`), so the store is read at most that often however many lobbies are open; a new
  record or a changed display name shows up within that time. The page asks every 60 s, and not at all while its tab is hidden.
- With Postgres it is one query over `stat_values` (kind maximum, key `bestScore`, ordered by value). There is no index on the value: fine for the
  few thousand accounts this is meant for, and an index would be a migration ([DATABASE.md](DATABASE.md)).

## Game hub event

`AchievementsUnlocked` to the player's connection: `{ "ids": ["first-blood", "hunter"] }`.

## Game server (as built)

- **Join.** `POST /join` (also `/join/room/{id}` and `/join/code/{code}`): a guest nickname that ends in `#` and digits is `400 { "error": "invalidNickname" }`
  (as the client's `isGuestNicknameAllowed`). The game server that accepts a signed-in player makes a one-time **join ticket** (random, for that room,
  2 minutes; `JoinTickets`) and puts it in the hub address it hands back: `gameServerUrl` is `https://…/game?joinTicket=<ticket>`. A client that connects
  to the address it was given sends it without knowing; `GameHub.JoinRoom` redeems it and the player plays as its account under its display name,
  whatever `nickname` it sends. No ticket, or one used, expired or for another room: a guest with its nickname.
- **Counting** (`Domain.Game/Stats/LifeStats`, only for players with an account). `foods`: one per item eaten, whatever it credits (a prize counts as a
  food and as a prize). `kills`: a snake that dies on your shot or runs into you. `bossKills`: the snake whose shot brings the turret down. `lightningHits`
  and `meteorHits`: a strike that cost mass, a head hit included; the zone counts for neither. Peaks of mass and segments are taken every move and at
  the end. `playSeconds`: whole seconds from the join to the end. Every value of a report is capped at 1 000 000.
- **Once per life.** The numbers are sent when the player is removed (`GameStateService.DisconnectPlayer`): after a death that is once `PlayerDied` was
  sent (`GameWorkerService`); for a leave, a disconnect or a closed room it is right then. A player is removed once, so its life is reported once.
- **Sending** (`HttpStatsReporter`, `StatsReportWorkerService`). Reporting only queues (1 000 at most; one more is dropped and logged), so the game loop
  never waits. `POST /accounts/{id}/stats` with the api key the game server already uses toward the manager. No answer, `5xx`, `408` or `429`: tried
  again after 1 s, 2 s, 4 s, 8 s with the same `reportId`, then dropped and logged. Another `4xx` (`404` unknown account): dropped at once.
- **Unlocks.** The answer's `unlocked` goes as `AchievementsUnlocked` to every hub connection of the account on that server: the one still open on the
  death screen, or the new one after playing again. None: dropped.

## Storage

Stats and unlocks live in the manager next to the accounts, in a JSON file for now (`AccountsConfiguration:StatsPath`, memory only when empty), behind an
interface so Postgres can replace it.

## Managing the achievements (admin page)

With a database (docs/DATABASE.md) the achievements are **rows**, not only code, and an administrator changes them on the admin page, in the
**Achievements** tab. Without a database they are the code's list and the tab is read-only.

| What | Meaning |
|---|---|
| id | lower case letters, digits and dashes, 2 to 40 (`big-eater`). Fixed once made |
| icon | an icon of one of the three sets the client ships (`game-icons:trophy`, `pixelarticons:trophy`, `ph:trophy-fill`) or a Material Design icon (`mdi-trophy`); the admin picks it with the icon picker, and an assistant reads the names with the `icons` MCP tool. The server accepts the shape of the name (`IconNames`), not only the ones that ship; one that does not ship is drawn as a star ([PERKS.md](PERKS.md#icons)) |
| conditions + scope | 1 to 4 of stat + threshold, all must hold, over all lives or all in one life (above). Unlocked when the stat is at least the number. The stats are the ones the game keeps (`games`, `kills`, `foods`, `bestScore`...), 1 to 1,000,000,000 |
| on | off: nobody can unlock it and it is not listed. What was unlocked stays |
| name, description | by language (`en`, `pt`). Left empty, the site's own words are shown, if it has any |

- The built-in achievements are put in the table the first time (and any **new** one added to the code later is added too). After that the
  table is the source: a change in the code to an existing one does **not** overwrite what is in the table, since an administrator may have changed it.
- A change is seen at once on the manager that saved it, and within 5 seconds on another.
- An achievement somebody has **unlocked** cannot be removed (the unlock points at it): switch it off instead. Switching it off keeps what players have.
- Changing a threshold does not unlock or lock anything by itself: a player gets an achievement at the next report that finds the stat at or over it.

The admin api (`/admin/achievements`, for admins, see docs/ROLES.md):

| | |
|---|---|
| `GET` | every achievement (the off ones too), the stats that can unlock one, and `writable` |
| `PUT /{id}` | `{ icon, stat, threshold, enabled, texts: { en: { name, description }, pt: {...} } }` adds or changes. `400 invalidId`, `invalidIcon`, `invalidStat`, `invalidThreshold`, `invalidText`; `409 readOnly` |
| `DELETE /{id}` | `204`; `404 notFound`; `409 inUse` (unlocked by someone) or `readOnly` |

The public `GET /achievements` lists what is on, each with `texts` (the words an administrator wrote; empty for a built-in one that has none).
Tables: `achievements` (with `enabled`) and `achievement_texts`.
