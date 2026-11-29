# Coins and cosmetics

A player with an account earns **coins** by playing and spends them on **cosmetics**: a skin for its snake, a glow around it, and a
background for the play field. A cosmetic changes how something looks and nothing else: no rule of the game reads it.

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

A cosmetic is `{ id, kind, price, colors, step, enabled }` and its names by language. The kinds:

| Kind | What it changes | `colors` | Who sees it |
|---|---|---|---|
| `skin` | the colour of the body: the colours repeat along it, `step` segments each | 1 to 8 | everyone |
| `glow` | pixels of light around the snake, under everything else on the floor; with more than one colour it flickers | 1 to 8 | everyone |
| `background` | the floor and its grid dots | floor, dots | the player alone |

Nothing gives an advantage:

- A skin only replaces the colour the server picked. A damaged segment still fades to red, the head is still told from the body.
- A glow is drawn first, under foods, shots, mines and snakes, one pixel out from the body. It hides nothing.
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

## HTTP (manager)

| Call | Auth | Answer |
|---|---|---|
| `GET /cosmetics` | none | `[ { id, kind, price, colors, step, names: { en, pt } } ]`: what is on, in the order of the shop |
| `GET /accounts/me/wallet` | bearer | `{ coins, owned: [ id ], equipped: { skin?, glow?, background? } }` |
| `POST /accounts/me/cosmetics/{id}/buy` | bearer | the wallet; `404 notFound`, `409 alreadyOwned`, `409 notEnoughCoins` |
| `PUT /accounts/me/equipped/{kind}` | bearer | body `{ id }` (null takes it off); the wallet; `400 invalidKind`, `409 notOwned` |
| `POST /accounts/{id}/stats` | api key | as before, and `coins: { earned, balance }` when the report gave coins |

`401 invalidToken` for a bearer that is no account, as everywhere.

## How a skin and a glow reach the other players

1. `POST /join` of a signed-in player: the manager puts the ids it wears in the `PlayerJoinPayload` (`skin`, `glow`).
2. The game server keeps them with the join ticket and puts them on the player when it joins the room.
3. A snapshot says them of a snake as `skin` and `glow`. They are among what seldom changes of a snake, so a client that asked for it is
   told them when the snake comes into its view and not again (`SnakesTold`).
4. The client looks the ids up in `GET /cosmetics` and draws. An id it does not know, or a browser that still runs an older client, draws
   the snake in its plain colour.

What a player equips is worn from its next join. The game server never asks for a wallet.

When a life gave coins, the game server tells the player (`CoinsEarned { earned, balance }`, next to `AchievementsUnlocked`).

## Bot snakes

A bot is a disguise of a player ([BOTS.md](BOTS.md)), so it earns coins on its account by the same rules and spends them: after a life
that gave coins, about half the time, it buys one thing it can afford and does not have, and wears it. A new bot is plain; one that
played a while is not. The game server learns what its bots wear with their accounts (`POST accounts/bots` answers `skin` and `glow` per
bot). Nothing in any of it says which accounts are bots.

## Storage

With a database: `wallets` (coins, the day of the last daily coins, `version` as a concurrency token), `owned_cosmetics`,
`equipped_cosmetics` (one per account and kind), and the catalogue in `cosmetics` and `cosmetic_texts`. The built-in cosmetics are put in
the table when the manager starts, only the ones not there yet, like the achievements. Migration `CoinsAndCosmetics`: it only adds tables.
**Ready, not applied** ([DATABASE.md](DATABASE.md)).

Without a database: memory only, gone at restart, and the catalogue is the code's.

## The shop (site)

`/shop`, linked from the lobby next to the balance: a shelf per kind (skins, glows, backgrounds), each item with a preview drawn by the
renderer of the game, its price, and Buy, Wear or Take off. Anyone may look; without an account nothing can be bought. The death screen
says the coins the life gave, and tells a guest that an account earns them. Code: `views/shop`, `components/shop`, `game/shop.ts`,
`composables/useWallet.ts`, `composables/useCosmetics.ts` (the list, asked once for the whole page), `render/cosmetics.ts` (what the
renderer draws), `game/cosmeticTexts.ts` (the names of the built-in ones, en and pt).

In a room the client looks up `skin` and `glow` of each snake in that list (`GameStage`, prop `cosmetics`) and draws its own background
(prop `floor`), which it reads from its own wallet.

## Managing the catalogue (admin page)

The **Cosmetics** tab of the admin page, for administrators (`/admin/cosmetics`, like `/admin/achievements`):

| | |
|---|---|
| `GET` | every cosmetic (the off ones too), the kinds, and `writable` |
| `PUT /{id}` | `{ kind, price, colors, step, enabled, names: { en, pt } }` adds or changes. `400 invalidId`, `invalidKind`, `invalidPrice`, `invalidColors`, `invalidStep`, `invalidText`; `409 readOnly` |
| `DELETE /{id}` | `204`; `404 notFound`; `409 inUse` (somebody owns it: switch it off instead) or `readOnly` |

Switching a cosmetic off takes it out of the shop; who owns it keeps it and can still wear it. The kind of a cosmetic that exists cannot change.
