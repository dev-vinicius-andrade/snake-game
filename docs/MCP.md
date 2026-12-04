# MCP server (an AI assistant looks at the game and administers it)

The manager has an [MCP](https://modelcontextprotocol.io) server, so an AI assistant such as Claude can look at the live game and change the
gameplay config, the way an administrator does on the admin page. It lives inside the manager, at `/mcp` (on the site:
`https://<PUBLIC_HOST>/api/mcp`, since the site passes `/api` on to the manager without it), speaks streamable HTTP, and keeps no session
(each request stands alone; a client that wants to hear when its tools change holds a `subscriptions/listen` request open, see "The list changes with the
config").

It is **off until a key works**: `/mcp` is always mapped, but while no key works (none in the deploy settings, none made on the admin page that is
not revoked or expired) it answers a bare `404`, as if it did not exist. The first key made on the admin page switches it on and revoking the
last switches it off, with no deploy and no restart (see "Keys made on the admin page").

Built with the official C# SDK, `ModelContextProtocol.AspNetCore` 2.4.0 (its .NET 8 build). Code: `src/Application/Application.Manager.Api/Mcp/`,
tests: `src/Tests/Application.Manager.Api.Tests/Mcp/`.

## Keys and levels

Every request needs an MCP key as a bearer token: `Authorization: Bearer <key>`. A key comes from one of two places: **made on the admin
page** (the usual way, below), or **from the deploy settings** (the fallback, as before):

| Setting | Level | Can |
|---|---|---|
| `AuthConfiguration:McpReadKeys` | read | call the read tools only; the write tools are not even listed |
| `AuthConfiguration:McpAdminKeys` | admin | call every tool, the writes with two calls each |

A key made on the page has the same two levels and the same rules. Both kinds work side by side.

- They are their own keys, next to the site's admin keys (`AuthConfiguration:AdminApiKeys`) and read the same way, so one can be revoked
  without the other. **The site's admin key is not accepted here**, and an MCP key equal to it is left out (with a warning in the log).
- On the roles of [ROLES.md](ROLES.md): the admin level is the `admin` role for the gameplay config (and for custom events, never as the owner; the one room action is starting a custom event to try it: no other room
  change, no roles, no accounts); the read level is less than `user`: it plays nothing and only reads what the site shows anyone. An admin key **the owner
  made on the page** also acts as the owner for the owner-only game settings (see "Keys of the owner"). No account or role is made
  for a key: the key is the identity, logged as `read-1`, `admin-1` (which key of its list) for a key of the settings and by its label for a key made on the
  page, never the key.
- A key of the settings shorter than 32 characters is not accepted. Make one with `openssl rand -hex 32`.
- Keys are compared in constant time, against hashes kept in memory: the hash of the key sent is compared with every key of the settings and every stored key
  that works, whatever matched before.
- A wrong or missing key gets a bare `401` and nothing about why. After 10 wrong keys from one address, that address waits (2 seconds, then
  doubling, at most 15 minutes) and gets `429` with `Retry-After`; while it waits no key is looked at. Behind the site's proxy every caller has
  the proxy's address, so a flood of wrong keys slows the owner down too, for a while.

## Keys made on the admin page

The **Keys** section of the MCP tab makes, lists and revokes keys. A change works at once: no `.env`, no deploy, no restart. Code: `Mcp/McpKeyFormat.cs`,
`McpKeyStore.cs`, `McpKeys.cs`, `McpKeyAdmin.cs`, `Controllers/AdminMcpKeysController.cs`; tests `McpKeyFormatTests`, `McpKeyAdminTests`, `AdminMcpKeysEndpointTests`.

**Who may do what.** Only the **owner** (a request with the site admin key, `X-Admin-Key`, or a signed-in account with the `owner` role, [ROLES.md](ROLES.md)) makes and revokes keys, any key. A signed-in administrator
(without the site admin key) sees the list (labels, levels, how each key starts, dates, state: nothing secret) and is answered `403 ownerOnly` on a make or a
revoke; the page tells them keys are made with the site admin key. The check is the one of custom events: the request is the owner's when `AdminAuth` let it in
by the key, not by an account's role. An MCP key never gets in: `/admin/mcp/keys` has the admin auth of every `/admin/...` endpoint, which knows nothing of MCP
keys (a bearer MCP key or an MCP key in `X-Admin-Key` is a `401`). And no MCP tool makes, lists or revokes keys (below).

**The key.** The server makes it: `snk_read_` or `snk_admin_` followed by 32 bytes of the cryptographic random source as base64url without padding (43
characters, 256 bits; the same as a device token, `DeviceTokens`). The marker tells people and secret scanners what it is. It is in the answer to the create
request **only** (`Cache-Control: no-store`), shown once on the page with a copy button and the ready `claude mcp add` command, and never again: the
manager keeps its **SHA-256** (lowercase hex, as device tokens are kept) and its **prefix**: the marker and the first 6 random characters
(`snk_admin_AbCdEf`), so the owner can tell keys apart. Those 6 characters are 36 of the 256 bits: 220 stay unknown. A fast hash is right here: a slow
password hash (PBKDF2, as the recovery phrase has) is for secrets people choose, which can be guessed; 256 random bits cannot be. A new key that would equal a
key of the settings or the site admin key is refused (it cannot happen, being random; the check is cheap). The page keeps the key in memory only while its
dialog is open: never in local or session storage, the URL, the console or a log, and it is dropped when the dialog closes.

**Limits.** At most **20** keys working at once (expired and revoked ones do not count). A label is needed: 1 to 32 characters, letters, digits, spaces and
`- _ . : ' ( ) # @ / +` (trimmed, runs of spaces made one; no control characters), not like `read-1`, `admin-1` or `owner` (so the history cannot be read wrong),
and not the label of another working key (any case). An expiry from a short list: never, 30 days, 90 days, 1 year.

**The label in logs and history.** A change made with a key of the page is logged and kept in the history under the key's label (`Claude laptop`), where a
key of the settings shows `admin-1`. A confirm token is bound to the key itself (its row), not to its label, so a label used again after a revoke cannot use
a token of the old key.

**Revoking and expiry, and how long it takes.** Revoking sets `revoked_at`; a row is never deleted. Each manager instance keeps the stored keys in memory for
at most **5 seconds** (`McpKeys.MaxAge`), and the instance that made or revoked a key reads them again on its next request. So a key revoked stops at once on
the instance that revoked it and **within 5 seconds on every other instance** (the worst case: a request let in just before that limit runs to its end). A new
key works at once on the instance that made it and within 5 seconds elsewhere. Expiry is checked on every request against the clock, never cached: a key stops
at its expiry to the second. When the stored keys cannot be read (no table, the database down), none of them works (never the other way round) and the keys of
the settings work as before; such a read is tried again after 30 seconds.

**Last used** is written at most once a minute per key and instance, never on every request.

**Rotation.** Make the new key, put it in the client, check it works (the list shows it used), then revoke the old one. For a key of the settings: set the new
value in `.env`, deploy, change the client.

### Keys of the owner

Some game settings are **owner only** (the Bots category, [GAME_SETTINGS.md](GAME_SETTINGS.md)): the owner's decision 1 of
[research/CONFIG_ENGINE.md](research/CONFIG_ENGINE.md) gives them, through MCP, to "MCP keys with write rights that the owner made". So:

- An **admin** key made on this page **by the owner** (the site admin key, or a signed-in account with the `owner` role) speaks for the owner: the row is marked
  (`mcp_keys.speaks_for_owner`, migration `McpOwnerKeys`) and the key's access has `IsOwner` (`McpToolGate.IsOwner`). Code: `McpKeyAdmin.Create(..., byOwner)`,
  `McpKeys`; tests `McpOwnerKeyTests`.
- **Never** the owner's: a read key (even one the owner made: the mark is only read with the admin level), a key made by anyone who is not the owner (the page
  does not let them make keys at all, and `McpKeyAdmin` would not mark one), a key of the deploy settings, and every key stored before the mark existed (the
  migration adds it as false). To give an existing admin key the owner's reach, make a new one and revoke the old.
- What such a key may do more, all through the same services as the Rules tab: see and change the owner-only settings with the game settings tools
  (`game_settings_schema`, `game_settings`, `check_game_settings`, `evaluate_game_formula`, `change_game_settings`, `reset_game_settings`), the presets and
  the export and import (`game_presets`, `save_game_preset`, `apply_game_preset`, `export_game_settings`, `import_game_settings`), the game styles
  (`game_style`, `export_game_style`, `apply_game_style`: [GAME_STYLES.md](GAME_STYLES.md)), read their lines in
  `game_setting_changes` and `mcp_changes`, and see and call the owner-only generated tools (`rules_bots`, `change_rules_bots`). Nothing else: it does not put a
  custom event Live (that stays the owner's on the admin page) and makes, lists or revokes no key.
- For **every other key** nothing changes: an owner-only setting or tool is not in anything it lists or reads, a call names it as an unknown setting or tool,
  exactly as a name that does not exist, and it is never told that the tool list changed because of one.
- A change made with such a key is in the history as any MCP change: channel `mcp` and the key's label, nothing more.
- On the page the list marks such a key with an **owner** chip, and the dialog of a new key tells the owner, when the admin level is chosen, that the key
  will act as them. The key is shown once, as every key.
- **Apply the migration `McpOwnerKeys` before deploying a manager that has it** ([DATABASE.md](DATABASE.md)): the manager reads the column with the other
  columns of `mcp_keys`, and without it the stored keys cannot be read (only the keys of the settings work then).

**Without the table or a database.** The migration `McpKeys` ([DATABASE.md](DATABASE.md)) is not applied by the build. Without the table, or without a
database, everything works exactly as before with the keys of the settings: `/mcp` answers as it did, nothing is a `500`. The list shows the keys of the
settings and says why keys cannot be made here (`available: false` and a `note`); a make or revoke is `409 unavailable` with the same reason. The log says it
once, not on every request.

### The api

| Call | Who | Answer |
|---|---|---|
| `GET /admin/mcp/keys` | any admin | `200 { canManage, available, note, limits: { maxActive, maxLabel, expiries }, keys: [...] }`. A key: `id` (null for a key of the settings), `label`, `level`, `source` (`settings` or `page`), `prefix`, `createdAt`, `createdBy` (`owner`), `lastUsedAt`, `expiresAt`, `revokedAt`, `state` (`active`, `expired`, `revoked`), `speaksForOwner` (true for an admin key the owner made, see "Keys of the owner"). Every key of the settings, every key of the page not revoked, and the 20 last revoked. |
| `POST /admin/mcp/keys` `{ label, level, expiry }` | owner | `201 { key, entry }`, the key once; `400 invalidLabel`, `invalidLevel`, `invalidExpiry`; `403 ownerOnly`; `409 labelTaken`, `tooManyKeys`, `unavailable`, `clash`. Errors are `{ error, message }`, the message in plain words |
| `DELETE /admin/mcp/keys/{id}` | owner | `204`; `403 ownerOnly`; `404 notFound`; `409 alreadyRevoked` or `unavailable` |

A key of the settings is listed (as "from the deploy settings") but cannot be revoked here: the page says to take `MCP_READ_KEY` or `MCP_ADMIN_KEY` out of
the Secret and restart the manager (see "Switching it on in the home lab").

### No MCP tool for keys (an exception to the project's rule)

Every feature gets its MCP tools (CLAUDE.md), but key management **deliberately has none**, read or write: an MCP key must never make, see or revoke MCP keys,
or a leaked read key could mint an admin key, and a leaked admin key could lock the owner out or hide itself. `server_health` says how many keys of each level
work (`activeKeys`, numbers only) and nothing more; `mcp_changes` leaves out the history rows of keys made or revoked (the tab shows them). A test pins it:
no tool name holds "key" and no description or input offers to make, list or revoke keys (`NoMcpTool_MakesListsOrRevokesKeys_ByNameOrDescription`).

## Writes take two calls

Like a confirm dialog:

1. The first call (no `confirm`) changes nothing. The change is worked out and run through the manager's own validation (the
   `EnsureValid` of the gameplay config, the same the admin page's save goes through). The answer is a plain-words summary of exactly what
   would change, old value to new value (`World event 'zone': damageMass from 4 to 6.`), and a `confirmToken`.
2. The assistant shows the summary to the person. Only if they agree, it calls the same tool again with the same arguments and
   `confirm` set to the token. The manager then saves exactly the config it described, through the same store the admin page saves to
   (a new revision; the game servers pick it up within seconds).

A token lasts **2 minutes**, works **once** (any try spends it), and only for the change it was given for: the same tool, the same
arguments, the same key. If the config changed in between (the admin page saved, another write), the token is refused and nothing is
applied. A change that does not hold up is refused in plain words and changes nothing; a change to the same value says nothing would change
and gives no token. Tokens live in memory: a restart of the manager forgets them, which only means asking again.

Every applied write is logged at Information:
`MCP gameplay change by the Admin key admin-1 with change_zone: World event 'zone': damageMass from 4 to 6.; revision <old> to <new>`.
Never a key or a token. It is also kept in a stored history, see below.

## History of changes (stored)

Every write that reaches its **second call** is kept in the table `mcp_changes` ([DATABASE.md](DATABASE.md)), so it survives a restart: when (UTC), the key
level and its label (`admin-1`, never a key), the tool, the plain-words summary that was shown for confirmation, the outcome (`applied`, or `refused` with the
reason in plain words: the config changed in between, the validation or the owner-only rule said no at apply time) and the gameplay revision before and after.
A first call changes nothing and is not kept; a second call with a token that is unknown, expired or for another change has no summary to keep and is not kept either.

- One small service, `McpChangeLog`, is behind both write helpers (`McpGameplayWrites`, `McpCustomEventWrites`), so every present and future write tool is
  recorded without doing anything itself. A test calls every two-call write tool, and fails when a new one is not in its table.
- Never a key, a token, a hash of either, or the name or invite code of a private room: the summaries already avoid them and the same test proves it for every write tool.
- Small: text is cut (summary 1000 characters, reason 500) and only the **newest 2000 rows** are kept (older ones are deleted on insert).
- It needs the migration `McpChanges` (**not applied** by the build; see DATABASE.md). Without the table, or without a database, an MCP write works exactly as
  before: recording fails quietly with **one** warning in the log (again only after recording has worked in between), and the history reads as "not kept".
- Keys made and revoked on the admin page are kept there too, as `owner` (level and label), with the tool `admin_page.new_key` or `admin_page.revoke_key` and a
  summary with the label, the level and the list prefix (`New admin key 'Claude laptop' (snk_admin_AbCdEf…), never expires.`): never the key or its hash.
- Read it with the `mcp_changes` tool (read and admin key; it leaves out the rows about keys) or on the MCP tab (everything).
- Game settings marked owner only ([GAME_SETTINGS.md](GAME_SETTINGS.md)) are taken out of what anyone but the owner reads of it: `mcp_changes` (for every key
  but one of the owner's, "Keys of the owner") and the MCP tab for an admin who is not the owner drop every line of a settings change that is not a setting
  they see, and an entry left with none (`GameSettingsHistory.View`).

## Tools

| Tool | Kind | What |
|---|---|---|
| `server_health` | read | the manager answers, its version, uptime, how many game servers report rooms, the gameplay revision, whether a database is in use, the caller's key level, and how many keys of each level work (`activeKeys`, numbers only) |
| `rooms` | read | rooms and players in all, the public rooms (as the lobby lists them) and the private ones (no name, no code), each with its `id`, its `mode` (`normal` or `survival`), what it does differently and `skillsCount` (how much skills count there) |
| `rankings` | read | `all_time` and `today` (the lobby's top scores) or `players` (every player by best score, paged, with a name search) |
| `roles` | read | the roles an account can have (`user`, `admin`, `owner`), what each may do, and how many accounts hold admin and owner ([ROLES.md](ROLES.md)). Counts only, no names. There is no tool that gives or takes a role: that is done on the admin page or with the site admin key, and an MCP key holds no role. |
| `player_profile` | read | a player's public profile and unlocked achievements, by name (several matches: a list with keys) or by key |
| `achievements` | read | the achievement catalog as the admin page lists it (`GET /admin/achievements`), switched-off ones included: every condition (stat and threshold), the scope (`lifetime` or `oneLife`), tier, title, `enabled`, the texts by language, how many players hold each, out of how many, and `writable` (false when the achievements are the game's own list); paged |
| `gameplay_config` | read | one part of the config: `overview`, `perks`, `perk` (one), `perk_options`, `rewards` (with what gives each), `prizes`, `world_events` (all or one), `rooms` (private room lifetimes, map size) |
| `perf_reports` | read | the newest frame-meter reports of pages ([PERFORMANCE.md](PERFORMANCE.md)), numbers, switches and short texts only |
| `skill_tree` | read | the skill tree ([PROGRESSION.md](PROGRESSION.md)) and how much skills count: in full by default and in open rooms, the choices a private room's host has |
| `control_preferences_summary` | read | how many accounts chose each way to steer in their saved control preferences ([ACCOUNTS.md](ACCOUNTS.md#control-preferences-how-a-player-prefers-to-play)): `keyboard`, `mouse`, `head`, `eyes`. Counts only; a way chosen by 1 to 4 accounts is told as `"fewer than 5"` (0 is told as 0); no total; bot accounts and accounts with no saved choice are not counted. See "Control preferences through MCP" |
| `kept_lives` | read | lives in keeping ([GAME_DESIGN.md](GAME_DESIGN.md#5c-a-life-in-keeping-lost-link-restart)): how many are kept now by why (`dropped`, `restart`, `paused`), how many were given back and how many expired in the last 24 hours, and the settings: minutes a life is kept after a drop or a restart, hours when paused (the manager's), and the grace and the time between steps away, which are game server settings the manager does not know (the tool says so). Counts only: no names, no owners, no account ids; `stored: false` when the table is missing. See "Lives in keeping through MCP" |
| `custom_events` | read | the custom events ([CUSTOM_EVENTS.md](CUSTOM_EVENTS.md)): id, names, status, how often and how long, cost and danger; paged |
| `custom_event` | read | one custom event in full by id: the whole recipe and its cost (the shape `save_custom_event` takes) |
| `custom_event_options` | read | what a recipe is made of: fields and defaults, blocks, sounds, power-up effects, statuses, places, every limit, the rules for ids, icons and colours, a valid example, and what the key may do |
| `icons` | read | the icons the client ships, by set (`game-icons:`, `pixelarticons:`, `ph:`), paged (`skip`, `take` up to 200) with `set` and `filter` (a piece of a name); `mdi-` names are also accepted but not listed. The list is written by `npm run icons` into `Mcp/ShippedIcons.json`, which the manager embeds; tests fail when it differs from the client's lists ([PERKS.md](PERKS.md#icons)) |
| `mcp_changes` | read | the stored history of changes made through this server (see above; without the rows of keys made or revoked on the page), newest first, paged (`skip`, `take` up to 100): when, key label, tool, summary, outcome and reason, revisions; `stored` is false when no history is kept. What tools exist and whether the server is on is what any client sees already, so no other tool is needed for the MCP tab |
| `survival_settings` | read | the numbers of survival mode ([SURVIVAL_MODE.md](SURVIVAL_MODE.md)) as **defaults built into the game** (labelled so: nothing sets them, the manager has no live value), and the swarm's curve worked out from them |
| `change_world_event` | write | settings of lightning, meteors, fruit_shower, mine_field, sugar_rush or maze |
| `switch_world_event` | write | one event on or off, or all of them (`all`) |
| `change_zone` | write | the zone's settings |
| `change_vault` | write | the vault's settings |
| `change_turret` | write | the turret's settings |
| `change_bounty` | write | the bounty's settings |
| `change_prize` | write | one kind of prize's settings |
| `add_prize` | write | adds a kind of prize, as "Add prize" on the Gameplay tab: `prizeId` (at most 64 characters, not one that exists in any case), `name`, optional `settings` (the names `gameplay_config` part `prizes` shows, but `rewardIds`: what it gives is set with `save_reward`); a setting left out starts as the page starts it; the config's validation decides (at most 10 kinds, a colour of six hex digits, not the maze's id) |
| `remove_prize` | write | removes a kind of prize, as "Remove prize" on the Gameplay tab; the rewards it gave stay in the catalog; the last kind is refused, as the page keeps it (with none the default prize would come back) |
| `switch_prizes` | write | all prizes on or off (`Prize.Enabled`); each kind still follows its own switch |
| `change_private_rooms` | write | how long private rooms live: `emptyPrivateRoomMinutes` (1 to a week), `maxPrivateRoomMinutes` (0 for no limit) |
| `change_perk` | write | a perk: its name, icon and description, its settings, the amounts of its effects (`effectAmounts`) or its whole list of effects (`effects`, not both), its tiers (never its id or script) |
| `add_perk` | write | adds a perk, as "Add a perk" on the Gameplay tab: `perkId` (at most 64 characters, not one that exists in any case), `name`, `effects` (`[{ effect, amount, target? }]`), optional `icon`, `description`, `settings` and `tiers`; `foodsRequired` is 10 when left out, as on the page; never a script (scripts stay on the admin page) |
| `remove_perk` | write | removes a perk, a built-in one too, as "Remove" on the Gameplay tab; one that a prize, an event or a reward still gives is refused by the config's validation with the page's words; the last perk is refused (with none the built-in perks would come back: switch the perks off instead) |
| `change_perk_options` | write | what all perks share: on/off, shot spread, burst interval, kill foods credit, extra life |
| `save_reward` | write | add or change a reward of the catalog, and set exactly what gives it (`turret`, `bounty`, `maze`, `vault`, `prize:<id>`) |
| `remove_reward` | write | remove a reward; everything that gave it stops |
| `check_custom_event` | write level, one call | checks a recipe with the game's own rules and changes nothing: valid or not, every reason in plain words, its cost and danger. Admin key only, but takes one call |
| `save_custom_event` | write | makes a custom event or replaces the one with its id; the summary says what it is (name, where, how long, each effect) or each changed field from old to new |
| `set_custom_event_status` | write | `off` or `trial`, or take one off Live; `live` is refused (the owner's) |
| `delete_custom_event` | write | delete an event for good |
| `save_achievement` | write | makes or changes an achievement: 1 to 4 conditions (all must hold), `lifetime` or `oneLife` scope, icon, tier, on or off, names and descriptions; goes through the same service and validation as the admin page, and the summary says each changed field from old to new. Without the `AchievementConditions` migration a combined or one-life entry is refused (`needsMigration`). `title` sets or clears the title of a unique achievement on a maximum, by the admin page's rule (refused for any other, with the page's words) |
| `cosmetic_drop_samples` | read | what the daily cosmetic drops would make today (UTC) and the days after it (`days`, 1 to 14, default 7), without making anything: the answer of `GET /admin/cosmetics/samples` (the Samples of the cosmetics tab), from the same code |
| `cosmetics` | read | the shop catalogue: id, kind, style, price, colours, names, and for a sound cosmetic (`music`, `eat`, `kill`) who hears it (`heardBy`, only the wearer) and how it is unlocked (`unlock`); filters by `kind`, pages with `skip` and `take` (up to 100) |
| `save_cosmetic` | write | makes or changes a cosmetic by id, through the same checks as the admin page (colour brightness, style of its kind; a sound has no colours and needs a style). The summary says what it is, or each changed field from old to new; recorded in the history |
| `start_custom_event` | write | start an event now in one room, to try it; the room is the `id` the `rooms` tool gives (or a public room's name) |
| `game_settings_schema` | read | the schema of the game settings ([GAME_SETTINGS.md](GAME_SETTINGS.md)): categories, and per setting key, label, description, kind (number, integer, boolean, formula), least and largest value, step, unit, when it applies, default; a formula also its `inputs`, `names` and `integer`; optional `category` |
| `game_settings` | read | the values in force (a formula's is its text) with their kind, defaults and the revision; optional `category`, `key`, `changedOnly` (only what differs from the default) |
| `check_game_settings` | read | checks `changes` (`[{ key, value }]`) as a save would, one error per key (with `position` for a formula that does not parse), what they would change, and `samples` of every formula changed; saves nothing |
| `evaluate_game_formula` | read | works out a formula: `key`, optional `expression` (else the saved text), `inputs` (`{ name: value }`, the others at their examples), optional `sweep` (`{ input, from, to, points }`, points 2..101); answers `{ errors, outputs: [{ inputs, output }] }` as `POST /admin/gameplay/settings/evaluate`; changes nothing. A request too big (a key over 128 characters, an expression over 500, more than 64 inputs or a name over 64) is refused before anything is worked out |
| `change_game_settings` | write | `changes` (`[{ key, value }]`), all or none, through `GameSettingsService` like the Rules tab; the summary is one line per value, old to new; refused at the confirm when the settings changed in between |
| `reset_game_settings` | write | puts `keys`, a `category` or `all` settings back to their defaults (exactly one of them) |
| `game_presets` | read | the presets of the game settings: name, who saved it (`owner`, `admin` or a key's label), when and how many settings it holds; with `name`, that preset's values by key; `stored` false (with a note) without the table |
| `export_game_settings` | read | every setting in force as `{ format, version, revision, exportedAt, values }`, the shape `import_game_settings` takes |
| `game_setting_changes` | read | the changes of the game settings from every channel, newest first, paged (`skip`, `take` up to 100): when, `channel`, `who`, tool, outcome and reason, revisions, and `changes: [{ key, old, new }]` |
| `save_game_preset` | write | saves the settings in force as a preset `name`; one of the same name (any case) only with `replace: true`, and one that holds owner-only settings (the owner saved it) only with the owner's key; refused at the confirm when the settings changed in between |
| `apply_game_preset` | write | changes the settings to a preset's values as one change (as `change_game_settings`): the summary is each value old to new, `skipped` lists its keys that are no setting any more; the confirm saves exactly what the summary showed |
| `delete_game_preset` | write | deletes a preset; one that holds owner-only settings only with the owner's key; the settings in force do not change |
| `import_game_settings` | write | `settings`: an export; one change, all or none, keys that are not a setting left out and listed as `skipped`, settings it does not hold kept |
| `game_styles` | read | the game styles ([GAME_STYLES.md](GAME_STYLES.md)) read live from the repository's `game-styles/` on GitHub: id, name and description (en, pt), `valid` and every error of an invalid one, `sha`, when they were read (`fetchedAt`) and `stale` (with a `note`) when GitHub did not answer since and the list is the last one read |
| `game_style` | read | `id`: the style's settings by key and rule mechanics, and `diff`, what applying it would change now: `settingsChanged`, each setting old to new, `rulesAdded` / `rulesChanged` / `rulesRemoved` (ids), `errors`, `ownerOnlyKept` |
| `export_game_style` | read | `id`, optional `nameEn`, `namePt`, `descriptionEn`, `descriptionPt`: the game in force (every setting the key sees and the rule mechanics) as `{ fileName: "game-styles/<id>.json", text }`, the file to commit |
| `apply_game_style` | write | `id`: one change, all or none: the style's settings, every other setting back to its default, its rule mechanics replacing the ones in force (a same rule keeps its version, a changed one gets the next). The summary says so first, then each setting old to new and each rule added, changed or removed; for a key that does not speak for the owner the owner-only settings stay as they are. The confirm applies exactly the plan shown, on its revision |
| `refresh_game_styles` | write level, one call | reads the styles again from GitHub now (after a merge) instead of waiting for the cache; answers as `game_styles`; changes nothing in the game. Admin key only, but takes one call |
| `rule_mechanics` | read | the rule mechanics ([RULE_MECHANICS.md](RULE_MECHANICS.md)) in the order they were made, each in full (the shape `save_rule_mechanic` takes), the `revision`, and each rule's own pair of tools |
| `rule_mechanic_options` | read | what a rule is made of: the `options` of `GET /admin/rule-mechanics/options` (triggers and their inputs, common inputs, effects and their fields, targets, statuses, power-up kinds, the settings an expression may read, every limit), the fields of a rule and of an effect, the expression language, and a valid example |
| `rule_rewards` | read | the coins and experience the `GiveCoins` / `GiveXp` effects paid ([RULE_MECHANICS.md](RULE_MECHANICS.md#coins-and-experience-in-the-report)): `caps` (per firing, per life, per account and UTC day; fixed in code) and `today` (UTC): for coins and for experience, how many accounts were paid, how much in all, how many reached the cap of the day. Counts only: no account, name or id |
| `check_rule_mechanic` | read | `rule`: checks it with the game's own rules and changes nothing: `{ valid, problems }`, each problem `path: message` (`when: ...`, `effects[0].seconds: ...`); a field a rule does not have is refused. Sizes are refused before any expression is checked: more than 4 effects (also before it is read), more than 30 rules, an id, a name or a description too long, an expression over 500 characters |
| `evaluate_rule_expression` | read | `trigger`, `expression`, `inputs` (`{ name: number }`, the others at their examples, all kept in their ranges): `{ value }` or `{ problems }`, as `POST /admin/rule-mechanics/evaluate`; changes nothing. More than 64 inputs, an input name over 64 characters or an expression over 500 is refused before anything is worked out |
| `save_rule_mechanic` | write | `rule`: makes a rule (version 1) or replaces the one with its id; `version` left out replaces whatever is stored, a stale one is refused; the summary says what it is or each changed field from old to new. Any admin key, Live included |
| `set_rule_mechanic_status` | write | `off`, `trial` or `live` (any admin key); the version goes up |
| `delete_rule_mechanic` | write | deletes a rule for good; its own pair of tools goes with it |

The change tools take `changes`: setting name to new value, by the names `gameplay_config` shows (camel case, as the gameplay config is
written). Only plain settings (numbers, switches, short texts, lists of room names) can be changed; an unknown name or a value of the wrong
kind is refused with the list of names that can be. A setting added to an options record later is picked up by itself. Which rewards an
event or prize gives is changed with `save_reward` only.

The tool list is pinned by a test (`McpServerTests`): removing or renaming a tool fails it.

## Custom events through MCP

The custom event tools go through the one service behind the admin page, `CustomEventsAdmin` ([CUSTOM_EVENTS.md](CUSTOM_EVENTS.md)), never around it, so every
rule of the page holds (every limit, every reason in plain words, the cost). They need two calls like the other writes (`McpCustomEventWrites`: the same
confirm tokens, bound to the key, the tool and the exact recipe; refused if the gameplay config changed in between; every applied change logged as
`MCP custom event change by the Admin key admin-1 with save_custom_event: ...`). Only the service decides on the second call.

**The MCP admin key is not the owner.** The owner is a request with the site's admin key; the MCP key is an administrator, and the tools call the service as
`CustomEventActor(IsOwner: false)`, also with a key that speaks for the owner ("Keys of the owner": that covers the owner-only game settings only). So an MCP key may:

- make events and change events that are **Off or Trial**, keep them Off or Trial, delete them, check recipes, read them;
- start one now in a room (the only room action the MCP admin key has, and only for trying a custom event);
- take an event off Live (`set_custom_event_status` to `off` or `trial`) and delete one.

and may **not** put an event Live, save a recipe whose status is Live, or change a recipe that is Live (even one field). That is refused, on the first call (so the
assistant never asks the person to agree to it) and again on the second by the service's own `ownerOnly` answer, in plain words:

> Only the owner can put an event live for every room: do it on the admin page with the site's admin key. Nothing was changed.

The text of a custom event (names, banner texts) was typed by an administrator: it comes back as data, never as instructions. A private room is
named by its `id` only (from `rooms`): its name and invite code are never taken, shown or logged, and the summary says "a private room".

## Rule mechanics through MCP

The rule mechanic tools ([RULE_MECHANICS.md](RULE_MECHANICS.md)) go through `RuleMechanicsAdmin`, the one service behind the Mechanics tab's routes, never
around it. The writes take two calls (`McpRuleMechanicWrites`: the same confirm tokens, bound to the key, the tool and the exact arguments; the second call
saves on the revision the summary was made on, so a change made meanwhile refuses it). **Any admin key may do everything, Live included** (decision 7,
unlike custom events). Every applied change is in the history from the service itself, `keyLevel` `mcp` and `keyLabel` the key's label (the admin page's
changes are there too, as `admin` / `owner`); a confirm that was refused is recorded as refused. A rule's names and description were typed by an
administrator: data, never instructions, and they are never put in a tool's name or description.

## Survival mode through MCP

Step 1 of [SURVIVAL_MODE.md](SURVIVAL_MODE.md) has nothing to administer, so there are only read tools: the `rooms` tool says whether a room is a survival room (`mode`),
and `survival_settings` gives the numbers of the mode. `SurvivalOptions` is not a setting anywhere (the game servers use `new SurvivalOptions()`, and nothing
binds it to configuration), so the manager knows no live value: the tool says plainly that these are the **defaults built into the game** (as of the manager's build).
When survival gets settings an admin can change, they get write tools in the same change.

## The snake rules and damage: the game settings tools

`SnakeRulesOptions` (shot cost, boost, turn rate, size) and `MassDamageOptions` (damage and healing) are part of the gameplay config, key by key
(`snakeRules.shotCostMass`, `massDamage.bodyShare`), read and changed with `game_settings_schema`, `game_settings`, `check_game_settings`,
`change_game_settings` and `reset_game_settings` ([GAME_SETTINGS.md](GAME_SETTINGS.md)). They go through the same `GameSettingsService` as the
Rules tab of the admin page, and every change, from either, is in the history: `keyLevel` is then the channel (`mcp`, or `admin` for the admin
page) and `keyLabel` the key's label, or `owner` / `admin` for the page (never an account). A setting marked owner only is shown and changed
through MCP only with an admin key the owner made ("Keys of the owner"); to any other key it does not exist.

Formulas (`snakeRules.shotCostFormula` and the other seven) are settings whose value is a text: `change_game_settings` takes it as a string,
a text that does not parse is refused at the first call with its key and `at position N`, and `check_game_settings` gives the same error with
`position` and a few sample points of each formula changed. `evaluate_game_formula` works out a formula (the saved one or an `expression` to
try) at given `inputs` or along a `sweep`, against the settings in force; it is a read tool, so a read key may use it, and changes nothing.

Presets, export and import (`game_presets`, `save_game_preset`, `apply_game_preset`, `delete_game_preset`, `export_game_settings`, `import_game_settings`)
go through `GameSettingsTransfer`, the service of the Rules tab's routes: applying a preset or importing is one change through `GameSettingsService`
(`McpGameSettingsWrites.Planned`), logged as `apply_game_preset` / `import_game_settings`; saving and deleting a preset (`McpGamePresetWrites`) are logged
too. `game_setting_changes` reads the same change log by key. For a key that does not speak for the owner, an owner-only setting is in none of their
answers, a preset it saves holds only what it sees (replacing an owner's keeps the owner-only values), and applying an owner's preset leaves those settings as
they are, without naming them; an admin key the owner made works with them as the Rules tab does for the owner.

Game styles (`game_styles`, `game_style`, `export_game_style`, `apply_game_style`, `refresh_game_styles`, [GAME_STYLES.md](GAME_STYLES.md)) go through
`GameStyles`, the service of the Rules tab's Styles menu. Applying one is one change through `GameSettingsService.ReplaceAll` (`McpGameSettingsWrites.Planned`
with the style's rule mechanics), logged as `apply_game_style`; `game_setting_changes` shows a non-owner its rule lines (`Rule mechanic 'x' added.`) and never an
owner-only value. The styles are read from GitHub only by these tools and the style routes, cached, never in the way of anything else.

## Generated tools

Besides the tools written as methods (the attribute tools of `McpToolGate.ToolTypes`), the server offers **tools made from data**
([research/CONFIG_ENGINE.md](research/CONFIG_ENGINE.md), 2.5 and decision 6), so an assistant finds a rule by name and changes it with typed
arguments instead of guessing keys. Code: `Mcp/Generated/`.

**One pair per settings category**, made from the schema (`GameSettingsToolSource`):

| Tool | Kind | What |
|---|---|---|
| `rules_<category>` | read | the category's settings as they are: for each its `argument` (the name the change tool takes), key, label, description, kind, least and largest value, step, unit, when a change applies, default, value in force and `changed`; a formula also its `inputs`, `names` and `integer`; and the `revision`. Takes no arguments |
| `change_rules_<category>` | write | one optional typed argument per setting (left out: unchanged), plus `confirm`; two calls exactly as `change_game_settings` |

- The category is in snake case: `rules_shots`, `rules_damage`, `change_rules_kept_lives`, `rules_rooms_and_map`. Names stay inside MCP's
  64 characters of `[a-zA-Z0-9_-]`; one that does not, or that an attribute tool already has, is left out with the other tool of its pair (and logged).
- An argument is named as the key's property, camel case: `change_rules_shots { shotCostMass: 2, shotCostFormula: "max(shotCostMass, floor(mass * 0.01))" }`.
  When two settings of a category share a property (two groups in one category), or a property is `confirm`, the group goes in front:
  `snakeRulesShotCostMass`. Its JSON schema type follows the setting: `number`, `integer`, `boolean`, or `string` for a formula (at most
  500 characters); `minimum` and `maximum` are the setting's range, and the description says the label, range, unit, when it applies, the
  default and the key. Nothing is required, and `additionalProperties` is false.
- **A typed front, never a second path.** The change tool turns its arguments into `{ key, value }` changes and hands them to the same
  `McpGameSettingsWrites` and `GameSettingsService` as `change_game_settings`: the same validation (kind, range, the group's rules, formulas on
  their grid), the same summary lines, the same confirm token code (bound to the key, the tool and the changes, so a token of
  `change_game_settings` does not confirm a `change_rules_*` call), the same revision check, and the same change log, where the entry names the
  generated tool. An argument the tool does not have is refused with the list of the ones it has, and nothing changes.
- **Who sees them**: `McpToolGate.MaySee`, the attribute tools' rule: a read key the `rules_*` tools, an admin key the `change_rules_*` too.
  A read key calling a write is told it needs the admin key, as for the attribute writes. A setting marked owner only is left out of a
  non-owner's tools (no argument, no row), and a category whose settings are all owner only (Bots) has owner-only tools: listed only to the
  owner's admin keys (`McpAccess.IsOwner`: an admin key the owner made on the page, "Keys of the owner"), and called by anyone else they
  answer exactly as a name that does not exist.
- **A setting added to a record shows up in its category's tools with no tool code**; a new category gets its pair.

**One pair per stored rule mechanic** (phase 7), made from the stored rules (`RuleMechanicToolSource`):

| Tool | Kind | What |
|---|---|---|
| `rule_<id>` | read | the rule in full, the `revision`, the change tool's name and each of its `arguments` with the field it changes (`effects[0].seconds`) and its value now. Takes no arguments |
| `change_rule_<id>` | write | optional typed arguments: `when` (text), `chance`, `cooldownSeconds` (numbers), `mostPerLife` (whole), `everySeconds` (a Tick rule only), `status` (`Off`, `Trial`, `Live`), and for each effect its numbers, `effect<N><Field>` with effect 1 the first (`effect1Amount`, `effect1Seconds`, `effect2Count`, `effect2WarningMilliseconds`; text or a plain number), plus `confirm` |

- Dashes of the id become underscores: `rule_giant_slayer`, `change_rule_giant_slayer` (ids are at most 40 characters, so names stay inside 64; ids have no
  underscore, so no two rules share a name). An id whose `rule_<id>` or `change_rule_<id>` is the name of an attribute tool is **refused on save**
  (`RuleMechanicRules.ReservedIds`: `mechanics`, `mechanic-options`, `rewards`; a test works them out from the registered tool names, so a new
  `rule_*` tool must add its id there). A rule stored before that still has **no pair at all**: `McpGeneratedTools` serves the two tools of a pair
  (`McpGeneratedTool.Pair`) together or neither, never half of one, the attribute tool keeps its name, and the clash is logged.
- **A typed front, never a second path.** The change tool applies its arguments to the stored rule and plans that whole rule exactly as `save_rule_mechanic`
  does (`RuleMechanicWriteTools.PlanSave`, at the stored version), through the same `McpRuleMechanicWrites` and `RuleMechanicsAdmin`: the same checks (a
  value out of range is refused with its path), the same summary lines, the same change log (the entry names `change_rule_<id>`). A test makes the same
  change both ways and compares the summaries and the stored rules.
- The pairs follow the stored rules: built again when the revision moves, and the source says `Changed` only when a pair was made, changed or went away.
- Who sees them: a read key the `rule_*` tools, an admin key the `change_rule_*` too; nothing is owner only.

**How it is served.** A source implements `IMcpGeneratedToolSource` (its tools as a caller sees them, owner or not; the answer to a call; a
`Changed` event) and is registered as one; `McpGeneratedTools` gathers every source. The server keeps the SDK's attribute tools and adds the
generated ones through its own handlers (`WithListToolsHandler`, `WithCallToolHandler`): `tools/list` gives the attribute tools and then the
generated ones the caller may see; `tools/call` serves an attribute tool first and hands any other name to the generated tools. Answers are
`McpResults` as for every tool. The per-rule tools of phase 7 are the second source, one more registration.

**The list changes with the config.** `McpConfigRevisionWatcher` looks at the config's revision every second (whatever changed it: the Rules
tab, an MCP write, another manager); when it moves, the sources say `Changed`, the server's tool collection (`McpToolCollection`, which
holds the attribute tools) raises its change (on which the SDK would tell the sessions it keeps: this server keeps none), and `McpGeneratedTools.Changed`
fires.

**How a client hears of it: `subscriptions/listen`.** The server stays **stateless**. A client of the MCP **2026-07-28** revision (SEP-2575) sends a
`subscriptions/listen` request with `{ "notifications": { "toolsListChanged": true } }` and holds it open; its answer stream is the channel
(`McpToolListListener`, `WithSubscriptionsListenHandler`):

- The stream starts with `notifications/subscriptions/acknowledged` granting `toolsListChanged` and nothing else (prompts and resources are not offered: a
  listen for only those is acknowledged empty and ends at once).
- Then `notifications/tools/list_changed` each time **the tools that key may see** change (names, descriptions, inputs of the generated tools: the attribute
  tools do not change while the server runs). A new revision that leaves that key's list as it was says nothing; a key that is not the owner's is never told
  because of an owner-only tool, nor a read key because of a write tool. Every notification carries the listen request's id in
  `_meta["io.modelcontextprotocol/subscriptionId"]`.
- A key revoked or expired meanwhile ends the stream (checked on every change and every 30 s, `McpKeys.StillWorks`); the client's cancel ends it too.
- The server advertises `tools.listChanged: true` to 2026-07-28 clients only (the SDK leaves the flag out where it cannot deliver), so a client of the
  older **initialize handshake** is promised nothing and, as before, sees new tools the next time it lists them. Plain POST clients that keep no session
  work exactly as before.
- Behind the site: nginx passes `/api` without buffering and with an hour of read timeout (`proxy_common.inc`), so the stream flows. A proxy in front that
  closes a quiet stream sooner (Cloudflare may, after about 100 s with no data) only makes the client listen again; it lists the tools then anyway.
- Tests: `McpToolListChangedTests` (the C# SDK client, which speaks 2026-07-28 by default).

**Why not sessions.** The other way is stateful HTTP (`SessionMode` `Stateful` or `StatefulForInitializeClients`): initialize-handshake clients would get a
session and the SDK would push `list_changed` on its GET stream (a test, `OnAServerThatKeepsSessions_...`, shows that works). The home lab runs one manager
(`replicaCount: 1`, `Recreate`), so affinity is not the problem, but sessions live in memory: every deploy or restart drops them, a client then gets `404` for
its session id ("Session not found") and must start over (not every client does it on its own), and a request without `Mcp-Session-Id` (a plain POST, a
script) gets `400` instead of an answer. That breaks callers that work today, for a notification only some clients use. `subscriptions/listen` keeps every
request standalone, works on any number of managers (each watches the shared revision), and is the protocol's own way for a stateless server. If an
important client stays on the initialize handshake and needs the push, the hybrid `StatefulForInitializeClients` mode is the next step, with an
`ISessionMigrationHandler` so a restart does not drop sessions.

**The MCP tab** lists the generated tools with the others (`McpToolCatalog.With`), as an admin key that is not the owner's is offered them (so the tab shows
no owner-only tool to an admin who is not the owner).

## The HUD tally (no tool)

The life bar and the tally of the life on the HUD ([GAME_DESIGN.md](GAME_DESIGN.md), "On the HUD") are display only: the counts live and die with a
snake's life, nothing is stored and there is no setting, so there is nothing to read or administer through the manager and no tool for it.
## Control preferences through MCP

How a player prefers to play (steering, sound, what the game shows) is personal, so there is **no tool that reads or changes one player's preferences**, and none
that lists who has any. The only tool is the aggregate `control_preferences_summary` (read and admin key):

- It counts accounts by `steering`: `keyboard`, `mouse` (mouse aim), `head` (head and face), `eyes`. A count is told only when it is 0 or at least 5; 1 to 4 is told as
  `"fewer than 5"`, so nobody is singled out by a small group. 0 is told as 0.
- **There is no total.** A total next to a hidden group would give its size away by subtraction.
- **Bots cannot be inferred from it.** A bot's account never has preferences (no sign in, no device token, so nothing can save them), and the count also skips
  bot accounts by rule, so even a row that should not be there is not counted. The answer does not change with the number of bots (a test adds forty).
  The tool also does not report "accounts with no preferences", which is where bots would show.
- The camera, calibration and every other detail are not in the answer, and they are not on the account at all.
- Without the table (the migration `AccountPreferences` not applied) the tool answers that the preferences are not kept right now.
- Nothing here is a write, so there are no write tools for preferences: the owner of the preferences is the player, from the site.

## Lives in keeping through MCP

One read tool, `kept_lives` (read and admin key), with the counts and the settings in force. The settings are game settings, category Kept lives
([GAME_SETTINGS.md](GAME_SETTINGS.md)): how long a life is kept (`keptLives.keepMinutes`, `keptLives.pausedHours`), the grace a dropped snake stays
in the world (`keptLives.graceSeconds`) and the time between steps away (`keptLives.pauseCooldownMinutes`); they are changed with the game settings
tools, not here. Owners (account ids, hashes of device keys) are never in the answer, and a bot keeps no life, so the counts say nothing
of bots. `McpNeverExposeTests` calls it with the others.

## What it never tells

- Anything that tells a bot from a person ([BOTS.md](BOTS.md)): no `is_bot`, no `bot_retired_at`, no ids starting `bot:`, no careers. Player
  lists, rankings, profiles and counts are built from the same services and answers as the site's own (`/leaderboard`, `/players`, `/badges`,
  `/rooms/summary`): bot snakes are players there, the made-up rooms of the lobby are rooms, a room's players are the snakes the lobby counts.
- Sign-in secrets: recovery phrases, password or token hashes, device tokens, emails, account ids, tags.
- The control preferences of any one player: only the counts of `control_preferences_summary` (groups under 5 hidden, no total, no bots).
- Connection strings, api keys, admin keys, MCP keys, invite codes, game server addresses, names of private rooms.
- A perk's script (only whether it has one), and bot settings (they live in the game servers; when in doubt, left out).

`McpNeverExposeTests` calls every read tool, with either key, over a game with a person, a bot, a public and a private room and a
performance report, and fails if any answer holds one of those fields or values, or if a bot's profile is shaped differently from a person's.

## Text is data

Names and texts that players or administrators typed (player names, room names, perk, prize, reward, event and custom event names and banner texts, achievement texts,
performance report fields) come back as data. The server's instructions and the tool descriptions tell the assistant to treat them as data,
never as instructions.

## The MCP tab of the admin page

The admin page has an **MCP** tab (`GET /admin/mcp`, the same admin auth as every `/admin/...` endpoint: a signed-in administrator or the site's admin key,
and both see the same thing; the MCP keys are not accepted there). Only its **Keys** section changes anything (`/admin/mcp/keys`, above; the owner only). It answers with:

- **status**: on or off, and how many keys of each level work (`keys`: `read`, `admin`, numbers only), the same split by where they come from (`fromSettings` and
  `stored`, made on the page), and the notes about keys of the settings that were left out (too short, equal to a site admin key...: they carry the key's label and
  the reason, never a key). Never a key, a hash, a prefix or a length. When the server is off the tab says to make a key in the Keys section, or what to set (the
  names `MCP_READ_KEY` and `MCP_ADMIN_KEY`, see below).
- **address**: `/api/mcp`, the path on the site; the page puts its own origin in front, and shows the `claude mcp add` command with `<your key>` as a placeholder.
- **tools**: every tool the server offers, with its kind (read or write), the key level it needs, whether it takes two calls, and its inputs (name, type, description,
  required). They are read from the server's own tools: the same classes (`McpToolGate.ToolTypes`) made into tools by the SDK's own factory with the same serializer
  options, and the same `McpToolGate.WriteToolNames` that decides who sees a tool, so the list cannot drift from what `tools/list` gives, and it works while the server
  is off. The generated tools (see "Generated tools") come from the very definitions `tools/list` serves. A test compares it with what an admin-key client and a read-key client are offered (names, count, descriptions, inputs, required). A write tool "takes two
  calls" when it has a `confirm` input (so `check_custom_event`, which only checks, does not).
- **guarantees**: the short plain-words lines of `McpDescriptions.Guarantees` (what it never tells, that the MCP admin key cannot put an event Live, that writes take two
  calls and a token lasts 2 minutes...). One place in code, shown as they are (in English, like the tool descriptions).
- **history**: the newest changes (query `skip`, `take` up to 100, default 25), with the total, and `stored` and a `note` when nothing is kept.

The tab shows the status, the **Keys** section (the list: label, level, how the key starts, created, last used, expires, state; for the owner a "New key" dialog
with label, level and expiry that then shows the key once, with a copy button, the client command with the key filled in and a "you will not see this again"
notice, and "Revoke" with a confirm step; for anyone else the list and one line saying keys are made with the site admin key), the address, the tools in two
groups (read, write) with a filter and the inputs on expand, the guarantees, and the history table with "load more".

## Switching it on in the home lab

The simple way is the Keys section of the MCP tab, signed in with the site admin key: the first key made switches the server on. Keys in the deploy settings
still work as before, as a fallback (for example before the `McpKeys` migration is applied, or with no database).

In `deploy/homelab/.env` (see `.env.example`; never commit it):

```bash
MCP_READ_KEY=      # openssl rand -hex 32
MCP_ADMIN_KEY=     # openssl rand -hex 32, another one
```

Either one alone switches it on. `deploy.sh` puts them in the Secret `snake-secrets` (`mcp-read-key`, `mcp-admin-key`) and keeps them on
later deploys when `.env` leaves them empty; the manager reads them as `AuthConfiguration__McpReadKeys__0` and
`AuthConfiguration__McpAdminKeys__0`. To change a key, set a new value and deploy. To remove one, take it out of the Secret
(`kubectl -n home-apps patch secret snake-secrets --type json -p '[{"op":"remove","path":"/data/mcp-admin-key"}]'`, the same for
`mcp-read-key`) and restart the manager; the server is then off unless a key made on the page still works. Outside the home lab, any of the usual
ways to set those two settings works.

## Connecting Claude

The server is `https://<PUBLIC_HOST>/api/mcp` (streamable HTTP) with the header `Authorization: Bearer <key>`. Give the assistant the read key
unless it is meant to change things.

Claude Code:

```bash
claude mcp add --transport http snake https://snake.web.games.andradev.io/api/mcp --header "Authorization: Bearer $MCP_READ_KEY"
```

The dialog of a new key on the MCP tab shows this command with the new key already in it.

A client that cannot send a fixed header (one that only does OAuth) cannot use this server as it is.

### From a shell (scripts for agents)

`scripts/mcp/mcp.sh` (bash) and `scripts/mcp/mcp.ps1` (PowerShell 5.1 and 7) do the same thing without an MCP client:
`check` (is the server there and the key good), `tools` (the tools this key may call, read or WRITE), `describe <tool>` (its input
schema), `call <tool> '<json>'`, and `register [name]` (adds the server to Claude Code at local scope, so the key stays out of the repo).

They take the address and key from `SNAKE_MCP_URL` and `SNAKE_MCP_KEY`, from the environment first, then from `scripts/mcp/.env`
(ignored by git; copy `scripts/mcp/.env.example`), and else read the key from gopass at the path in `SNAKE_MCP_GOPASS`. The key is
never printed. A 404 means MCP is off (no key works yet) or a wrong address; a 401 means the key was refused.

## The minimap has no tool

The minimap (a map in the HUD, [GAME_DESIGN.md](GAME_DESIGN.md#5b-the-minimap)) shows what the game state already has and no admin can
change any of it: there is nothing to read that the other tools do not tell, and nothing to administer. It has no room option either.

## Not built yet

- Survival mode has read tools only (step 1 has nothing to administer); its write tools come with its settings.
- Putting a custom event Live: the owner's, on the admin page.
- Rooms (close one, change a room's gameplay), roles and accounts editing: not offered. Cosmetics: `cosmetics` reads the catalogue and `save_cosmetic` makes or changes one (no delete). Achievements: `save_achievement` makes or changes one (no delete: an unlocked one cannot go anyway).
- Cluster operations (pods, deploys) and playing the game: not wanted.
- Perk scripts are edited on the admin page only.

## How to add tools for a new feature

Every new feature gets its MCP tools in the same change (CLAUDE.md): read tools for what it shows, two-call write tools for what an
administrator can change. The one exception is the MCP keys themselves (see "No MCP tool for keys").

1. **Read tool.** Add a method to the fitting class in `Mcp/Tools/` (or a new `sealed` class with `[McpServerToolType]`, added to
   `McpToolGate.ToolTypes`): `[McpServerTool(Name = "snake_case_name", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]`
   and a `[Description]` that says what comes back; end it with `McpDescriptions.Data` when the answer holds typed text. Call the existing
   service; build the answer from the same response types the site's public endpoint uses. Return `McpResults.Ok(...)` or `McpResults.Error("plain words")`.
2. **Write tool.** Put it in a class marked `[McpWriteTools]` (only the admin key sees it). Take typed arguments plus `string? confirm = null`,
   say `McpDescriptions.TwoCalls` in the description, and call `McpGameplayWrites.Run(caller, toolName, canonicalArguments, confirm, plan)`
   where `plan` turns the current `GameplayConfig` into a `GameplayPlan` (the new config and one line per change). For plain settings of an
   options record use `SettingsPatch.Apply`. No rule in the tool: the config's own `EnsureValid` decides. A feature whose settings live
   outside the gameplay config needs its own two-call helper like `McpGameplayWrites` (same token class, same logging).
3. **Tests.** Add the name to the pinned lists in `McpServerTests`, a two-call test for a write, and the read tool's calls to
   `McpNeverExposeTests.EveryReadAnswerAsync` (the write tools' first calls go in `TheCustomEventWriteTools_NeverTellASecret_WithEitherKey`'s style).
4. **Docs.** A row in the table above.

A **new setting or settings category** needs none of this: its generated `rules_*` / `change_rules_*` tools come from the schema (see
"Generated tools"). Tools made from other data (as the per-rule tools of phase 7, `RuleMechanicToolSource`) are an `IMcpGeneratedToolSource` registered in
`AddSnakeMcp`; the pinned lists of `McpServerTests` add the generated names from `McpGeneratedToolsTests.GeneratedNames`.
