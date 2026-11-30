# Coins and cosmetics

A player with an account earns **coins** by playing and spends them on **cosmetics**: a skin for its snake, a glow around it, eyes, a
trail, a burst for when it dies, and a background for the play field. A cosmetic changes how something looks and nothing else: no rule of
the game reads it.

## Coins

Coins are given by the manager when a game server reports a life (`POST /accounts/{id}/stats`, [ACHIEVEMENTS.md](ACHIEVEMENTS.md)). The game
server counts nothing new and a client never says what it earned.

| For | Coins (`CoinRules`) |
|---|---|
| A life | its best score / 10, plus 2 per kill, plus 5 per feat of an event (a bounty claimed, a maze prize taken, a zone survived, a turret brought down); at most 60 for one life |
| An achievement the life unlocked | 25 each |
| The first life reported in a UTC day | 20 |

- A report that was already applied gives nothing: coins are given once per report, like the stats.
- The coins are added right after the stats of the report are saved, not in the same transaction. A manager that stops between the two
  loses the coins of that one life; nothing is ever given twice. A failure to give coins is logged and never fails the report, so a manager on a
  database that does not have the tables yet (the migration below) still counts stats.
- **Guests earn nothing**: nothing is kept for a snake without an account.
- Achievements unlocked before coins existed gave none.
- The balance is private: only `GET /accounts/me/wallet` tells it. What a player wears is seen by everyone in its room.
- There is no way to buy coins.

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

Nothing gives an advantage, and nothing costs the game anything:

- A skin only replaces the colour the server picked. A damaged segment still fades to red, the head is still told from the body.
- A glow is drawn first, under foods, shots, mines and snakes, one pixel out from the body. It hides nothing.
- A trail and a burst are drawn with the glow, under everything. A trail is on the line the tail just left, where nothing can be hit. A
  burst is single pixels, under the food the snake drops.
- Eyes are always inside the head block, so no eyes make a head look larger or elsewhere than it is, and the crack of a hurt head is
  still there. Eyes too close in lightness to the head they are on are drawn in the colour the game would use: the eyes say which way a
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

One cosmetic that is sold for a price is 30% cheaper each UTC day (`CoinRules.OfferPercent`, rounded down): the next one of the shop
every day, worked out from the date, so nothing is stored and every manager agrees. `GET /cosmetics` says it with the cheaper `price` and
the usual one in `was`; buying takes the cheaper price.

## HTTP (manager)

| Call | Auth | Answer |
|---|---|---|
| `GET /cosmetics` | none | `[ { id, kind, price, colors, step, names: { en, pt }, style?, unlockedBy?, was? } ]`: what is on, in the order of the shop, at the price of today |
| `GET /accounts/me/wallet` | bearer | `{ coins, owned: [ id ], equipped: { skin?, glow?, background? } }` |
| `POST /accounts/me/cosmetics/{id}/buy` | bearer | the wallet; `404 notFound`, `409 alreadyOwned`, `409 notEnoughCoins`, `409 locked` |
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

With a database: `wallets` (coins, the day of the last daily coins, `version` as a concurrency token), `owned_cosmetics`,
`equipped_cosmetics` (one per account and kind), and the catalogue in `cosmetics` and `cosmetic_texts`. The built-in cosmetics are put in
the table when the manager starts, only the ones not there yet, like the achievements. Migration `CoinsAndCosmetics`: it only adds tables.
**Ready, not applied** ([DATABASE.md](DATABASE.md)).

Migration `CosmeticStylesAndUnlocks` adds two columns that may be empty to `cosmetics`: `style` and `unlocked_by`. **Ready, not applied.**
Apply it before a manager with styles goes live: without the columns that manager cannot read the catalogue (the shop answers `500`,
everybody plays plain, coins are still given but the game server is not told how many). An older manager keeps working with them.

Without a database: memory only, gone at restart, and the catalogue is the code's.

## The shop (site)

`/shop`, linked from the lobby next to the balance: a shelf per kind (skins, glows, backgrounds, eyes, trails, bursts), each item with a
preview drawn by the renderer of the game, its price, and Buy, Wear or Take off. The offer of the day shows its usual price struck
through; one an achievement gives shows the name of the achievement in place of a price and has no Buy. Anyone may look; without an account nothing can be bought. The death screen
says the coins the life gave, and tells a guest that an account earns them. Code: `views/shop`, `components/shop`, `game/shop.ts`,
`composables/useWallet.ts`, `composables/useCosmetics.ts` (the list, asked once for the whole page), `render/cosmetics.ts` (what the
renderer draws), `game/cosmeticTexts.ts` (the names of the built-in ones, en and pt).

In a room the client looks up `skin` and `glow` of each snake in that list (`GameStage`, prop `cosmetics`) and draws its own background
(prop `floor`), which it reads from its own wallet.

## Managing the catalogue (admin page)

The **Cosmetics** tab of the admin page, for administrators (`/admin/cosmetics`, like `/admin/achievements`):

| | |
|---|---|
| `GET` | every cosmetic (the off ones too) at its usual price, the kinds, the `styles` of each kind, and `writable` |
| `PUT /{id}` | `{ kind, price, colors, step, enabled, names: { en, pt }, style, unlockedBy }` adds or changes. `400 invalidId`, `invalidKind`, `invalidPrice`, `invalidColors`, `invalidStep`, `invalidStyle`, `invalidUnlock`, `invalidText`; `409 readOnly` |
| `DELETE /{id}` | `204`; `404 notFound`; `409 inUse` (somebody owns it: switch it off instead) or `readOnly` |

Switching a cosmetic off takes it out of the shop; who owns it keeps it and can still wear it. The kind of a cosmetic that exists cannot change.
