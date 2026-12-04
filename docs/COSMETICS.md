# Coins and cosmetics

A player with an account earns **coins** by playing and spends them on **cosmetics**: a skin for its snake, a glow around it, eyes, a
trail, a burst for when it dies, and a background for the play field. A cosmetic changes how something looks and nothing else: no rule of
the game reads it.

## Coins

Coins are given by the manager when a game server reports a life (`POST /accounts/{id}/stats`, [ACHIEVEMENTS.md](ACHIEVEMENTS.md)). The game
server counts nothing new and a client never says what it earned.

| For | Coins (`CoinRules`, settings `coins.*`) |
|---|---|
| A life | a mix of what it did: its best score / 10, plus 2 per kill, plus 5 per feat of an event (a bounty claimed, a vault opened or a maze prize taken, a zone survived, a turret brought down), plus 1 per 20 foods eaten, plus 1 per 30 seconds alive; at most 60 for one life. A life that dies at once with nothing done gives 0 |
| An achievement the life unlocked | 25 each |
| The first life of a UTC day that gave coins by what it did | 20 (a life that gave 0 does not use the day up) |
| Rule mechanics (`GiveCoins`, [RULE_MECHANICS.md](RULE_MECHANICS.md#coins-and-experience-in-the-report)) | what the rules gave in the life, at most 200 a life and 1000 an account a UTC day; it does not use the daily coins up |

- A report that was already applied gives nothing: coins are given once per report, like the stats.
- The answer says what the coins are for (`coins: { earned, balance, life, achievements, daily, rules }`), the game server passes it on
  (`CoinsEarned`), and the death screen lists the parts that gave something, so coins after a life that did nothing (an achievement
  unlocked by dying, for example) are explained.
- The coins are added right after the stats of the report are saved, not in the same transaction. A manager that stops between the two
  loses the coins of that one life; nothing is ever given twice. A failure to give coins is logged and never fails the report, so a manager on a
  database that does not have the tables yet (the migration below) still counts stats.
- **Guests earn nothing**: nothing is kept for a snake without an account.
- Achievements unlocked before coins existed gave none.
- The balance is private: only `GET /accounts/me/wallet` tells it. What a player wears is seen by everyone in its room.
- There is no way to buy coins.
- The numbers are **game settings**, category Coins ([GAME_SETTINGS.md](GAME_SETTINGS.md)): `coins.maxPerLife` (60), `scorePerCoin` (10),
  `perKill` (2), `perFeat` (5), `foodsPerCoin` (20), `secondsPerCoin` (30), `perAchievement` (25), `daily` (20) and `offerPercent` (30). The
  manager reads them from the gameplay config at each report and each look at the shop, so a change counts from the next one.

## Cosmetics

A cosmetic is `{ id, kind, price, colors, step, enabled, style, unlockedBy }` and its names by language. The kinds:

| Kind | What it changes | `colors` | `style` besides the plain one | Who sees it |
|---|---|---|---|---|
| `skin` | the colour of the body: the colours repeat along it, `step` segments each | 1 to 8 | `flow` (the colours slide along the body), `gradient` (fades from the first colour at the head to the last at the tail) | everyone |
| `glow` | pixels of light around the snake, under everything else on the floor; with more than one colour it flickers | 1 to 8 | | everyone |
| `background` | the floor and the marks of its grid | floor, marks | `lines`, `cross`, `none` (a bare floor) in place of dots | the player alone |
| `eyes` | the eyes on the head: their colour (more than one: they change in time) and shape | 1 to 8 | `cyclops` (one in the middle), `visor` (a bar across) in place of two | everyone |
| `trail` | blocks that go dark behind the tail, 3 of them, 6 while the snake boosts | 1 to 8 | | everyone |
| `burst` | 12 sparks that fly from where the snake died, for half a second | 1 to 8 | | everyone |
| `music` | the track played while the player is in a life (`calm`, `playful`, `drive`, `tense`, `dark`) | none | required | the player alone |
| `eat` | the sound of eating (`crunch`, `bubble`, `coin`, `chirp`, `gulp`, `bell`) | none | required | the player alone |
| `kill` | the sound of a kill (`fanfare`, `zap`, `chord`, `drums`, `rise`, `boom`) | none | required | the player alone |

The three sound kinds are made of notes by the browser ([SOUND.md](SOUND.md)): no colours (the list must be empty), a style that names the recipe, and no schema
change (`kind` and `style` are text, `colors` may be empty). Like the background they are `OwnerOnly`: never in `CosmeticKinds.Worn`, so they never reach a game server,
the join payload or a snapshot. A bot never buys one, and no public profile or player page shows what anyone wears, so a bot and a person look the same. Drops and
uniques never make a sound. The shop has a play button on each, for a guest too. The admin form hides the colours for a sound and offers only its recipes. The built-ins
are added to an existing database by the seed at manager start (`CosmeticCatalogSeed.Sync`):

| Id | Kind | Style | Price |
|---|---|---|---|
| `eat-bubble` | eat | bubble | 50 |
| `eat-crunch` | eat | crunch | 120 |
| `eat-coin` | eat | coin | 150 |
| `eat-chirp` | eat | chirp | 150 |
| `eat-gulp` | eat | gulp | 200 |
| `eat-bell` | eat | bell | 250 |
| `kill-zap` | kill | zap | 80 |
| `kill-rise` | kill | rise | 200 |
| `kill-drums` | kill | drums | 250 |
| `kill-fanfare` | kill | fanfare | 300 |
| `kill-chord` | kill | chord | 350 |
| `kill-boom` | kill | boom | 400 |
| `music-calm` | music | calm | 500 |
| `music-playful` | music | playful | 600 |
| `music-drive` | music | drive | 700 |
| `music-tense` | music | tense | 700 |
| `music-dark` | music | dark | 800 |

An administrator can change a price, or make one an achievement's reward, with the usual `unlockedBy`. The MCP tools `cosmetics` and `save_cosmetic` ([MCP.md](MCP.md))
read and change the catalogue.

Nothing gives an advantage, and nothing costs the game anything:

- A skin only replaces the colour the server picked. Every other segment is still a little darker, the head is still told from the body.
- A glow is drawn first, under foods, shots, mines and snakes, one pixel out from the body. It hides nothing.
- A trail and a burst are drawn with the glow, under everything. A trail is on the line the tail just left, where nothing can be hit. A
  burst is single pixels, under the food the snake drops.
- Eyes are always inside the head block, so no eyes make a head look larger or elsewhere than it is. Eyes too close in lightness to the head they are on are drawn in the colour the game would use: the eyes say which way a
  snake goes.
- Nothing has a hat or anything else over the head: that place is the crown of the snake with a price on it.
- The server does no work for any of it: it carries ids, told once per snake like its name. The client draws at most 6 blocks of trail per
  snake and 12 pixels per burst, and works out few colours (a gradient has 8 shades between two colours).
- A skin or glow colour must be bright enough to be seen on any floor, and a background colour dark enough for any snake to be seen on
  it (`CosmeticRules`: luminance at least / at most 0.25). The admin api refuses anything else.
- A background is drawn by the browser of the player who wears it and is never sent to a game server.

The built-in catalogue (`Cosmetics.Defaults`):

| Id | Kind | Price |
|---|---|---|
| `skin-crimson`, `skin-ocean`, `skin-lime` | skin, one colour | 100 |
| `skin-stripes` | skin, two colours | 300 |
| `skin-rainbow` | skin | 600 |
| `skin-gold` | skin | 1000 |
| `bg-midnight`, `bg-forest` | background | 200 |
| `bg-synthwave` | background | 500 |
| `glow-soft` | glow | 300 |
| `glow-fire` | glow | 600 |
| `glow-super` | glow, flickers gold | 1200 |
| `skin-aurora` (flow), `skin-sunset` (gradient) | skin | 800 |
| `bg-crosses`, `bg-void` (bare) | background | 300 |
| `bg-blueprint` (lines) | background | 400 |
| `eyes-cyclops` | eyes | 250 |
| `eyes-ember`, `eyes-visor` | eyes | 300, 400 |
| `trail-comet`, `trail-fire` | trail | 400, 700 |
| `burst-sparks`, `burst-confetti` | burst | 400, 500 |
| `skin-slayer`, `glow-champion`, `trail-afterburner`, `eyes-dead-eye` | given by the achievements `slayer`, `champion`, `speed-demon`, `sharpshooter` | not sold |

### Cosmetics an achievement gives

A cosmetic with `unlockedBy` (the id of an achievement) is never sold: buying it answers `409 locked`. An account that unlocked the
achievement owns it. It is put in the wallet the first time the wallet is looked at after that (`GET /accounts/me/wallet`, or the next
life counted), so an achievement unlocked before the cosmetic existed counts too. One that is switched off is not given.

### The offer of the day

One cosmetic that is sold for a price is 30% cheaper each UTC day (setting `coins.offerPercent`, 0 for no offer; rounded down): the next one of the shop
every day, worked out from the date, so nothing is stored and every manager agrees. `GET /cosmetics` says it with the cheaper `price` and
the usual one in `was`; buying takes the cheaper price.

### Drops and uniques

The manager makes cosmetics by itself (`CosmeticGenerator`, `CosmeticDrops`), every UTC day:

- **Drops**: 3 a day (setting `cosmeticDrops.perDay`, at most 12), id `drop-20261201-1`. Anyone buys them while they are in the shop.
- **The unique one**: one a day (setting `cosmeticDrops.unique`), id `unique-20261201`. It has **one copy in the whole game**: the first account
  that buys it is the only one that ever has it, and for everyone else it is sold out (`409 soldOut`). It is always a skin, a glow or a
  trail, shows three colours of its theme at least, and costs four times what the same drop would.
- Both leave the shop 48 hours after their day began (setting `cosmeticDrops.hours`). Who owns one keeps it and can wear it. A unique one
  nobody bought is gone for good.
- Off by default (setting `cosmeticDrops.enabled`). Nothing is made without a database: the catalogue is then the code's.
- These are **game settings** in the category Coins ([GAME_SETTINGS.md](GAME_SETTINGS.md)), changed on the Rules tab or by MCP and read at each
  look: the manager looks every 5 minutes, also while making is off, so switching it on makes the cosmetics of the day within 5 minutes. Raising
  `perDay` in the middle of a day adds the drops that were missing (the ids follow from the day); lowering it takes nothing away. The samples on
  the admin page follow the settings in force. (They were the `CosmeticDrops` section of the manager's appsettings before; that section is gone.)

What is made looks like it belongs to the game, because chance does not make colours. It only **picks**:

- a **theme** (`CosmeticGenerator.Themes`): a few colours chosen by hand to go together, with the dark floor of the game and with its
  signals, the floor and marks that go with them, and the word of the theme in English and Portuguese (Ember, Frost, Forest, Synthwave,
  Toxic, Candy, Royal, Ocean, Sunset, Bone, Gold, Neon). Nothing is ever made of a colour that is not in a theme;
- the kind, which colours of the theme and from which one on, the style, and for a skin how many segments each colour covers;
- the name: the word of the theme and one of the kind ("Frost Aura", "Aura de Gelo").

A new look for made cosmetics is a new theme in that list. Everything made passes `CosmeticRules` like anything an administrator adds
(a test makes a whole year and checks every one), so nothing made is harder to see than the game allows.

The same day gives the same cosmetics on every manager and every machine (the numbers come from the day, by a generator written out in
the code), and one is only added when its id is not in the table yet. So two managers never make two different ones, and making runs
when the manager starts and every five minutes with nothing to coordinate.

The only copy is kept in `cosmetic_claims`, whose key is the cosmetic: of two accounts that buy at once the database lets one in. A
purchase looks first (owned already? coins enough?), then takes the claim, then pays, and gives the claim back if the payment did not go
through. A manager that stops between the claim and the payment leaves that one cosmetic claimed and owned by nobody.

A bot buys drops like anyone and never the unique one. The offer of the day is never something made.

**The shop lists what is on sale, not everything there ever was**, or it would grow by more than a thousand cosmetics a year. A client
that needs one that left the shop (a snake wears it, or the player owns it) asks for it by id: `GET /cosmetics?ids=a,b` (50 at most),
which answers those whether they are on sale or not. The site does that by itself, once per id (`useCosmetics`: `ensure`, and `lookup`
for what the renderer does not find).

The admin page shows what would be made in the days to come (**Samples**, `GET /admin/cosmetics/samples?days=7`, 14 at most) without
making it, also while making is off: the way to judge how made cosmetics look before switching them on (the MCP tool `cosmetic_drop_samples` answers the same,
[MCP.md](MCP.md)). A made cosmetic can be changed
or switched off there like any other; when it leaves the shop and that it has one copy stay as made.

## HTTP (manager)

| Call | Auth | Answer |
|---|---|---|
| `GET /cosmetics` | none | `[ { id, kind, price, colors, step, names: { en, pt }, style?, unlockedBy?, was?, until?, unique?, soldOut? } ]`: what is on sale, in the order of the shop, at the price of today. `until`: when it leaves the shop; `unique`: one copy; `soldOut`: that copy is somebody's |
| `GET /cosmetics?ids=a,b` | none | the same shape for those ids, on sale or not; an id nobody knows is left out |
| `GET /accounts/me/wallet` | bearer | `{ coins, owned: [ id ], equipped: { skin?, glow?, background? } }` |
| `POST /accounts/me/cosmetics/{id}/buy` | bearer | the wallet; `404 notFound` (also for one whose time is over), `409 alreadyOwned`, `409 notEnoughCoins`, `409 locked`, `409 soldOut` |
| `PUT /accounts/me/equipped/{kind}` | bearer | body `{ id }` (null takes it off); the wallet; `400 invalidKind`, `409 notOwned` |
| `POST /accounts/{id}/stats` | api key | as before, and `coins: { earned, balance }` when the report gave coins |

`401 invalidToken` for a bearer that is no account, as everywhere.

## How a skin and a glow reach the other players

1. `POST /join` of a signed-in player: the manager puts the ids it wears in the `PlayerJoinPayload`: `skin`, `glow`, and `wears`, the
   ids of its eyes, trail and burst as one text separated by commas. One list for every kind that is not the skin or the glow, so a new
   kind needs nothing new between the manager and the room.
2. The game server keeps them with the join ticket and puts them on the player when it joins the room.
3. A snapshot says them of a snake as `skin`, `glow` and `wears`. They are among what seldom changes of a snake, so a client that asked
   for it is told them when the snake comes into its view and not again (`SnakesTold`).
4. The client looks the ids up in `GET /cosmetics` and draws. An id it does not know, or a browser that still runs an older client, draws
   the snake in its plain colour. An older client does not read `wears` and drops the kinds it does not know from the shop.
5. A burst needs no message: a client sees a snake alive in one snapshot and dead in the next, and draws the burst the snake wears there
   (`BurstTracker`). A snake that only left the view is not in the next snapshot at all and leaves nothing.

What a player equips is worn from its next join. The game server never asks for a wallet.

When a life gave coins, the game server tells the player (`CoinsEarned { earned, balance }`, next to `AchievementsUnlocked`).

## Bot snakes

A bot is a disguise of a player ([BOTS.md](BOTS.md)), so it earns coins on its account by the same rules and spends them: after a life
that gave coins, about half the time, it buys one thing it can afford and does not have (anything others see, never a background), and
wears it. A new bot is plain; one that played a while is not. The game server learns what its bots wear with their accounts
(`POST accounts/bots` answers `skin`, `glow` and `wears` per bot). Nothing in any of it says which accounts are bots.

## Storage

With a database: `wallets` (coins, the day of the last daily coins, the coins rule mechanics paid on a UTC day and that day (`rule_coins_today`,
`rule_coins_on`, migration `RuleRewardsPerDay`), `version` as a concurrency token), `owned_cosmetics`,
`equipped_cosmetics` (one per account and kind), and the catalogue in `cosmetics` and `cosmetic_texts`. The built-in cosmetics are put in
the table when the manager starts, only the ones not there yet, like the achievements. Migration `CoinsAndCosmetics`: it only adds tables.
**Ready, not applied** ([DATABASE.md](DATABASE.md)).

Migration `CosmeticStylesAndUnlocks` adds two columns that may be empty to `cosmetics`: `style` and `unlocked_by`. **Ready, not applied.**
Apply it before a manager with styles goes live: without the columns that manager cannot read the catalogue (the shop answers `500`,
everybody plays plain, coins are still given but the game server is not told how many). An older manager keeps working with them.

Migration `CosmeticDropsAndUniques` adds `available_until` (may be empty) and `is_unique` (false for every row there is) to `cosmetics`,
and the table `cosmetic_claims` (which account has the only copy of a cosmetic). **Ready, not applied.** The same holds: apply it before a
manager that has it in its code goes live, and an older manager keeps working with it.

Without a database: memory only, gone at restart, and the catalogue is the code's.

## The shop (site)

`/shop`, linked from the lobby next to the balance: a shelf per kind (skins, glows, backgrounds, eyes, trails, bursts), each item with a
preview drawn by the renderer of the game, its price, and Buy, Wear or Take off. The offer of the day shows its usual price struck
through; one an achievement gives shows the name of the achievement in place of a price and has no Buy. Before the shelves of the kinds
comes the one of what is in the shop for a while only, each with the hours it has left; the unique one says so, and that somebody has it
once it is sold. What the player owns that left the shop is shown with the others of its kind. Anyone may look; without an account nothing can be bought. The death screen
says the coins the life gave, and tells a guest that an account earns them. Code: `views/shop`, `components/shop`, `game/shop.ts`,
`composables/useWallet.ts`, `composables/useCosmetics.ts` (the list, asked once for the whole page), `render/cosmetics.ts` (what the
renderer draws), `game/cosmeticTexts.ts` (the names of the built-in ones, en and pt).

In a room the client looks up `skin` and `glow` of each snake in that list (`GameStage`, prop `cosmetics`) and draws its own background
(prop `floor`), which it reads from its own wallet.

## Managing the catalogue (admin page)

The **Cosmetics** tab of the admin page, for administrators (`/admin/cosmetics`, like `/admin/achievements`):

| | |
|---|---|
| `GET` | every cosmetic (the off ones too, and the made ones whose time is over) at its usual price, the kinds, the `styles` of each kind, `drops` (`{ enabled, perDay, hours, unique }`), and `writable` |
| `GET /samples?days=7` | `{ days: [ { day, cosmetics } ] }`: what would be made today and after, without making it |
| `PUT /{id}` | `{ kind, price, colors, step, enabled, names: { en, pt }, style, unlockedBy }` adds or changes. `400 invalidId`, `invalidKind`, `invalidPrice`, `invalidColors`, `invalidStep`, `invalidStyle`, `invalidUnlock`, `invalidText`; `409 readOnly` |
| `DELETE /{id}` | `204`; `404 notFound`; `409 inUse` (somebody owns it: switch it off instead) or `readOnly` |

Switching a cosmetic off takes it out of the shop; who owns it keeps it and can still wear it. The kind of a cosmetic that exists cannot change.
