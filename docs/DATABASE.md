# Database (Postgres, Entity Framework Core)

The manager keeps **accounts** and their **stats and achievements** in Postgres when it is given a connection string. Without one it works
as before: JSON files (or memory only), see `docs/ACCOUNTS.md`. Nothing else is in the database yet (gameplay config, rooms, perks stay as they are).

## Turning it on

| Setting | Meaning |
|---|---|
| `ConnectionStrings__Database` | The Npgsql connection string (`Host=...;Port=5432;Database=snake;Username=snake;Password=...`). Empty: no database. |
| `Database__MigrateOnStart` | `true` (default): the manager applies the pending migrations when it starts, before it serves anything. `false`: run them by hand or from a pipeline. |

On the home cluster: put `DATABASE_CONNECTION=...` in `deploy/homelab/.env`; `deploy.sh` keeps it in the Secret `snake-secrets` (key
`database-connection`) and the manager reads it from there. The Secret checksum restarts the manager when it changes.

**Which database user.** The manager should run as a user that can read and write rows but not change tables (a "write" user), and the
migrations should be applied by a user that owns them (an "admin" user). So on the home cluster `Database__MigrateOnStart` is `false` in
`deploy/homelab/values/manager.yaml`: apply the migrations with `dotnet ef database update` (below) before deploying a build that has a new one.
A manager that starts on an older schema fails on its first query, not at start.

If the migration fails, or the database cannot be reached, the manager does not start: running on a database of another shape is worse than
not running. A store never answers "no such account" for a database it could not reach: it throws.

## The model (`Persistence/`)

| Table | What | Unique |
|---|---|---|
| `accounts` | id, username (as typed), `username_key` (lower case), tag, `phrase_hash`, display name, created at | `username_key` + `tag` |
| `devices` | one signed in browser: the hash of its token, label, created at | the token hash, over all accounts |
| `external_logins` | a linked social account: provider, keyed hash of its id, linked at | provider + hash; one per provider and account |
| `stats_heads` | one row per account with stats; `version` is a concurrency token | account |
| `stat_values` | a counter total or a highest maximum, by key (`kind` 0 / 1) | account + kind + key |
| `applied_reports` | the report ids already applied, with a sequence; only the newest 200 per account | account + report |
| `roles` | the roles there are: `user` and `admin` (docs/ROLES.md) | name |
| `account_roles` | which role an account has; only grants are stored, `user` is implied | account + role |
| `achievements` | the catalog: id, icon, stat, threshold, sort order, `enabled`. Filled from the code when the manager starts (only the ones that are not there yet), then **changed from the admin page** (docs/ACHIEVEMENTS.md) | id |
| `achievement_texts` | the name and description an administrator wrote, by language. A built-in achievement has none: the site has its words | achievement + language |
| `achievement_conditions` | the extra conditions of an achievement that asks for more than one stat, or for all of them in one life: `scope` (`lifetime` or `oneLife`) and `also` (JSON text of the conditions after the first; the first stays in `achievements.stat` and `threshold`). One row per such achievement, removed with it. Made by the migration `AchievementConditions` | achievement |
| `unlocked_achievements` | which achievement, and when; points at `achievements` | account + achievement |
| `scores` | the score boards of the lobby (docs/ACHIEVEMENTS.md): the best score under one key in one period. `period` is `all` or a UTC day (`2026-11-29`); `key` is `a:` and an account id, or `n:` and the lowered name of a snake without an account | period + key |

| `wallets` | the coins of an account, the UTC day it last got the daily coins, `rule_coins_on` (a UTC day as `2026-12-03`, up to 10, null) and `rule_coins_today` (bigint, default 0): the coins rule mechanics paid it that day ([RULE_MECHANICS.md](RULE_MECHANICS.md#coins-and-experience-in-the-report); migration `RuleRewardsPerDay`), and `version`, a concurrency token (docs/COSMETICS.md) | account |
| `account_preferences` | how an account prefers to play, one small JSON document ([ACCOUNTS.md](ACCOUNTS.md#control-preferences-how-a-player-prefers-to-play)): `account_id` (primary key), `document` (the checked JSON, up to 1024), `steering` and `updated_at` (copies of two of its fields, so the MCP summary counts without reading every document; `updated_at` is the device's clock in ms), `version` (a concurrency token). Never the camera or the calibration. Made by the migration `AccountPreferences`. No foreign key | account |
| `cosmetics` | the catalogue of the shop: id, kind, price, colours (`#rrggbb` separated by commas), step, `enabled`, sort order, `style` (how it is drawn, empty for the plain way), `unlocked_by` (the achievement that gives it, empty for one that is sold), `available_until` (when it leaves the shop, empty for one that stays) and `is_unique` (only one account can own it). Filled from the code when the manager starts (only the ones not there yet), then **changed from the admin page** | id |
| `cosmetic_texts` | the name of a cosmetic an administrator wrote, by language | cosmetic + language |
| `owned_cosmetics` | which cosmetic an account bought, and when; points at `cosmetics` | account + cosmetic |
| `cosmetic_claims` | which account has the only copy of a cosmetic with `is_unique`; the key is what lets the database give it to one account | cosmetic |
| `equipped_cosmetics` | the cosmetic an account wears of one kind; points at `cosmetics` | account + kind |
| `kept_lives` | lives in keeping ([GAME_DESIGN.md](GAME_DESIGN.md#5c-a-life-in-keeping-lost-link-restart)): `id` (uuid), `owner_key` (`a:` and an account id, or `d:` and the SHA-256 of a device key: **never the key**, up to 80), `origin` (`open` or `private:` and a room id), `kind` (`dropped`, `restart`, `paused`), `document` (the kept life as the game server wrote it, versioned JSON, up to 8192), `account_id` (null for a guest), `abandon_report` (the stats report to apply if it never comes back, up to 8192), `kept_at`, `expires_at`, `ended_at`, `outcome` (0 kept, 1 taken, 2 expired, 3 replaced, 4 discarded), `version` (a concurrency token: a life is taken, expired or replaced once). Ended rows are kept two days for the counts of the MCP tool, then deleted. Made by the migration `KeptLives`. No foreign key | id; indexes on owner + outcome and outcome + expires at |
| `skill_allocations` | the skills an account put its points in, as `aim:2,range:1`, and `version`, a concurrency token (docs/PROGRESSION.md); one row per account that spent a point | account |

The migration `SkillTree` creates `skill_allocations` and changes nothing else: an older manager keeps working on the new schema. A manager
with skills on a database without the table still lets everyone join and play (a join whose skills cannot be read goes through without
them, and the skills of bot snakes are worked out from their levels, not read), but the Skills page answers `500`. Ready, **not
applied**: apply it before a manager that has this change goes live, and let the user the manager runs as read and write the new table.

The migration `Progression` creates `progress` (the experience of an account, [PROGRESSION.md](PROGRESSION.md)) and fills it for every
account from the stats it already has (hand-written SQL in the migration, after the table is created; it reads `stat_values` and
`unlocked_achievements` and writes nothing else). It only adds, so an older manager keeps working on the new schema. **Apply it before a manager that has
experience starts**: without the table that manager still counts stats (it gives no experience and logs it), but the profile, the
players pages and the rankings read the levels from it and fail. Ready, **not applied**.

The migration `CoinsAndCosmetics` creates those five tables and changes nothing else: an older manager keeps working on the new schema, and
a manager with coins on a database without them still counts stats (it logs that it could not give coins, and the shop answers `500`).
Ready, **not applied**: run `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api` as the user that owns
the tables before a manager that has this change goes live (or give the manager's user rights on the new tables, see below).

The migration `CosmeticStylesAndUnlocks` adds `style` and `unlocked_by` to `cosmetics`, both may be empty, and changes nothing else: an
older manager keeps working on the new schema. A manager that has them in its code cannot read the catalogue without them, so this one
goes **before** that manager goes live. Ready, **not applied**: the same command.

The migration `CosmeticDropsAndUniques` adds `available_until` and `is_unique` to `cosmetics` and creates `cosmetic_claims`, and changes
nothing else. Like the one before it: an older manager keeps working on the new schema, and it goes **before** a manager that has it in
its code. Ready, **not applied**: the same command.

`accounts.is_bot` marks the account of a bot snake (docs/BOTS.md). It is for the servers only: no api tells it to a browser.
`accounts.bot_retired_at` is when the career of a bot ended (null for a person and for a bot still playing); migration `BotCareers`, which
only adds the column. Ready, **not applied**: apply it before a manager that has this change goes live.

The migration `ScoreBoardsAndBotAccounts` adds `accounts.is_bot` (false for every account there is) and creates `scores`. It only adds: an
older manager keeps working on the new schema. Ready, **not applied**: run `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api`
as the admin user before a manager that has this change goes live, and let the user the manager runs as read and write the new table
(`GRANT SELECT, INSERT, UPDATE, DELETE ON scores TO <write user>;` unless default privileges already do).

Tables and columns are snake_case. Times are stored as UTC (`timestamptz` refuses any other offset). The model uses plain types only (no
`jsonb`, no arrays), so the same model also runs on SQLite, which is what the store tests use.

### Gameplay config (what the admin page edits)

With a database, the config the game servers run on (perks, prizes, world events, the boss, room lifetimes) is kept in tables instead of
`gameplay.json`. The admin page and the game servers did not change: the api and the JSON they see are the same.

| Table | What |
|---|---|
| `gameplay_settings` | one row: the revision, the switches (perks, prizes, world events), the shot spread, burst interval, kill credit, the extra life settings (mass kept, seconds protected) and the room lifetimes |
| `perks` | id, name, foods required, enabled, icon, description, **script**, sort order, **cooldown and duration in seconds** (cooldown abilities) |
| `perk_effects` | what a perk does, in order: effect name, amount and, for event resistance, the **target** event (null: all) |
| `perk_tiers` | the steps up of a perk: foods required and multiplier |
| `perk_rooms` | the **old room list** of a perk: rooms it is for, or (`is_excluded`) not for. Still read, no longer edited: a room is configured on the Rooms page, in the room itself |
| `rewards` | the reward catalog: id, name, and what it gives (`grants_random_perk`, `extra_lives`, `tier_surge_min`, `tier_surge_max`, `tier_surge_perk`, `bonus_mass`, `mend`, and the power-up: `power_up_effect`, `power_up_amount`, `power_up_seconds`), sort order |
| `prizes` | the kinds of prize: timing, value, foods credit, colour, **the perk it gives** (a link to `perks`) |
| `prize_rooms` | the same old room list for prizes |
| `prize_rewards` | the rewards a prize gives, in order (`prize_id`, `position`, `reward_id`, a link to `rewards`) |
| `world_event_rewards` | the rewards the boss (`event = turret`), the `bounty`, the `maze` prize and the `vault` give, in order (a link to `rewards`) |
| `world_event_lightning` | the lightning storms (one row) |
| `world_event_meteors` | the meteor rain (one row) |
| `world_event_zone` | the shrinking zone (one row) |
| `world_event_fruit_shower` | the fruit shower (one row) |
| `world_event_bounty` | the bounty on a random snake: duration, reward mass, foods credit (one row) |
| `world_event_mine_field` | the mine field: mine count, blast and trigger radius, arming time (one row) |
| `world_event_sugar_rush` | the sugar rush, free boost for a while (one row) |
| `world_event_maze` | the maze: size in cells, corridor width, twistiness, wall mass loss, fruit share and the prize (mass, foods credit, colour, **the perk it gives**, a link to `perks`) (one row) |
| `world_event_vault` | the vault: timing, lifetime, hit points, size, players needed, the pot of mass, foods credit and **the perk it gives** (checked when the config is saved, **no foreign key**, see the migration `Vault`) (one row) |
| `bosses` | the boss: today the turret (`id = turret`), with its hit points, volleys, reward and **the perk it gives** (a link to `perks`). A new kind of boss is a new row |
| `world_event_rooms` | the **old room list** of an event or the boss: rooms it is for, or not for (`event` is `lightning`, `meteors`, `zone`, `fruit_shower`, `bounty`, `mine_field`, `sugar_rush`, `maze`, `vault` or `turret`; no foreign key, so a new event needs no schema change) |
| `custom_events` | the world events an admin made from building blocks ([CUSTOM_EVENTS.md](CUSTOM_EVENTS.md)): one row each, the look in columns (`name_en`, `name_pt`, `status` 0 off / 1 trial / 2 live, `icon`, `colour`, `sound`, `tint_colour`, `tint_alpha`, `text_en`, `text_pt`), the rest (timing, area, effects) in **`definition` jsonb** with `definition_version`, and `danger` and `cost_bytes` worked out on save. The columns of later steps (`banner_en`, `banner_pt`, `script`, `stat_key_wins`, `stat_key_plays`, `starts_at`, `ends_at`, `days_of_week`, `time_from`, `time_to`, `time_zone`, `stop_at_end`, `interval_scale`, `copied_from`) are there and stay empty. `sort_order`, `created_at` (kept across saves), `updated_at` |
| `gameplay_sections` | the settings groups of the gameplay config ([GAME_SETTINGS.md](GAME_SETTINGS.md)): one row per group (`name`, varchar 64, the key: `snakeRules`, `massDamage`), the group as **`json` jsonb**, `updated_at`. Saved with the rest of the config, under its revision; a group with no row reads as its defaults, so a new setting or group needs no migration. The rule mechanics ([RULE_MECHANICS.md](RULE_MECHANICS.md)) are one more row, `ruleMechanics`, the list as JSON (no row: none) |
| `gameplay_presets` | the presets of the game settings ([GAME_SETTINGS.md](GAME_SETTINGS.md#presets-export-import-change-log)): `name` (varchar 64, the key; unique in any case, compared by the manager), the values by key as **`json` jsonb**, `created_by` (varchar 32: `owner`, `admin` or an MCP key's label, never an account), `created_at`. At most 100. Not part of the config and its revision |
| `mcp_changes` | the history of the changes made through the MCP server ([MCP.md](MCP.md)): one row for each change that reached its second call, applied or refused. `at` (UTC), `key_level` (`read` / `admin`), `key_label` (`admin-1`: which key of its list, **never a key**, a token or a hash of either), `tool`, `summary` (the plain-words summary that was shown for confirmation, one line per change, cut at 1000 characters), `outcome` (`applied` / `refused`), `reason` (why it was refused, cut at 500), `revision_before`, `revision_after` (the gameplay revision, null when none). Key `id` (identity). Only the newest 2000 rows are kept: every insert deletes the older ones. Keys made or revoked on the admin page are kept here too, with `key_level` and `key_label` `owner` |
| `mcp_keys` | the MCP keys made on the admin page ([MCP.md](MCP.md#keys-made-on-the-admin-page)): `id` (uuid, made by the manager), `label` (up to 32), `level` (`read` / `admin`), `hash` (SHA-256 of the key, lowercase hex, 64; **never the key**; unique), `prefix` (the marker and 6 random characters, `snk_admin_AbCdEf`, up to 24; not secret), `created_at`, `created_by` (`owner`), `last_used_at` (written at most once a minute), `expires_at` (null: never), `revoked_at` (null while it works), `speaks_for_owner` (bool, false by default: true for an admin key the owner made, which acts as the owner, [MCP.md](MCP.md#keys-of-the-owner); migration `McpOwnerKeys`). A row is never deleted: revoking sets `revoked_at` |

- A save replaces every row in **one transaction**, so the tables always hold one whole config. `gameplay_settings.revision` changes with each
  save: game servers apply a revision they have not seen. The manager looks at the revision again every 5 seconds, so a change made on
  another manager, or by hand in the tables with a new revision, reaches it soon.
- A prize, the boss or the maze prize can only give a perk that is in `perks` (the database refuses anything else). The vault's perk is checked
  only when a config is saved (below).
- The first time the manager runs on an **empty** database it fills the tables from the old `gameplay.json` when that file is there, else from the defaults.
- The built-in perks, which an empty list stands for, are written out as rows, so they can be edited like any other.
- The migration `Vault` creates `world_event_vault` (`id`, `enabled`, `min_interval_seconds`, `max_interval_seconds`, `lifetime_seconds`,
  `hit_points`, `size`, `min_players`, `pot_mass` bigint, `foods_credit`, `grants_perk` text up to 64 and null) and writes its default row
  (on, 180 to 420 s, 90 s, 40 hit points, size 60, 2 players, a pot of 160, 15 foods, no perk), so a database with a saved config has the
  vault until an admin saves; its rooms and rewards are rows of `world_event_rooms` and `world_event_rewards` under `vault` (none by default).
  In the same migration it **switches the maze off** in the stored config, in one statement that is a no-op on a database without the maze
  row or with the maze already off, and that gives the config a new revision when it did switch it off, so the managers and game servers
  that run take it within seconds:
  `WITH maze AS (UPDATE world_event_maze SET enabled = false WHERE id = 1 AND enabled RETURNING id) UPDATE gameplay_settings SET revision = md5(random()::text || clock_timestamp()::text) WHERE id = 1 AND EXISTS (SELECT 1 FROM maze);`.
  `Down` deletes the vault's rows of `world_event_rooms` and `world_event_rewards` and drops the table; it does **not** switch the maze
  back on (nothing says it was on before, and an administrator may have chosen since).
  **Safe for the manager that is live now**: it does not know the table and leaves it be, and it reads the maze and the settings as it always
  did. On purpose `grants_perk` has **no foreign key** to `perks`: that manager empties `perks` whenever it saves, and a key would make its
  saves fail once the vault names a perk. One thing it does not keep: a save by it empties `world_event_rewards` and writes back only the
  rewards it knows of, so the vault's picks are lost if it saves after a new manager set them (the vault then gives no catalog reward until it is set again).
  A manager that has the vault in its code reads `world_event_vault`, so this migration goes **before** that manager goes live. Ready,
  **not applied**: run `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api` as the user that owns the tables,
  and let the user the manager runs as read and write the new table (`GRANT SELECT, INSERT, UPDATE, DELETE ON world_event_vault TO <write user>;`
  unless default privileges already do, see below).
- The migration `CustomEvents` creates `custom_events` (the columns above; key `id`, text up to 40) and changes nothing else. **Safe without
  it**: a manager that has custom events in its code, on a database without the table, reads the config with no custom events, saves the rest
  as before and lets everyone join; only a save that carries custom events is refused, with "the database needs the migration CustomEvents
  first". The manager that is live now does not know the table and leaves it be (its saves do not touch it). Ready, **not applied**: run
  `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api` as the user that owns the tables (or let
  `Database:MigrateOnStart` do it), and let the user the manager runs as read and write it
  (`GRANT SELECT, INSERT, UPDATE, DELETE ON custom_events TO <write user>;` unless default privileges already do).
- The migration `GameplaySections` creates `gameplay_sections` (the columns above, primary key `pk_gameplay_sections` on `name`) and changes nothing else.
  **Safe without it**: on a database without the table the settings read as their defaults and the rest of the config saves as before; only a save whose
  game settings are not the defaults is refused, saying the migration is needed. Ready, **not applied**: run `dotnet dotnet-ef database update --project
  src/Application/Application.Manager.Api` as the user that owns the tables (or let `Database:MigrateOnStart` do it), and let the user the manager runs as
  read and write it (`GRANT SELECT, INSERT, UPDATE, DELETE ON gameplay_sections TO <write user>;` unless default privileges already do).
- The migration `GameplayPresets` creates `gameplay_presets` (the columns above, primary key `pk_gameplay_presets` on `name`) and changes nothing else.
  **Safe without it**: the presets list as none (`stored: false` with the reason), saving one is refused saying the migration is needed, and everything
  else (the config, export, import, the change log) works as before. Ready, **not applied**: run `dotnet dotnet-ef database update --project
  src/Application/Application.Manager.Api` as the user that owns the tables (or let `Database:MigrateOnStart` do it), and let the user the manager runs as
  read and write it (`GRANT SELECT, INSERT, UPDATE, DELETE ON gameplay_presets TO <write user>;` unless default privileges already do).
- The migration `McpChanges` creates `mcp_changes` (the columns above) and changes nothing else. **Safe without it**: a manager that has the MCP history in its code, on a database without the table (or with no database at all), still serves everything and every MCP change still works; recording the change fails quietly, with **one** warning in the log until recording works again, and the MCP tab of the admin page says the history is not kept. Ready, **not applied**: run `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api` as the user that owns the tables (or let `Database:MigrateOnStart` do it), and let the user the manager runs as read and write it (`GRANT SELECT, INSERT, UPDATE, DELETE ON mcp_changes TO <write user>;` unless default privileges already do, and `GRANT USAGE ON SEQUENCE mcp_changes_id_seq TO <write user>;` for the identity column).
- The migration `McpKeys` creates `mcp_keys` (the columns above, primary key `pk_mcp_keys` on `id`, unique index `ux_mcp_keys_hash` on `hash`) and changes nothing else. **Safe without it**: a manager that has the keys of the page in its code, on a database without the table (or with no database at all), works exactly as before with the keys of the deploy settings; `/mcp` answers as it did, the MCP tab lists the keys of the settings and says keys cannot be made there yet and why, and the log says it once. The manager that is live now does not know the table and leaves it be. Ready, **not applied**: run `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api` as the user that owns the tables (or let `Database:MigrateOnStart` do it), and let the user the manager runs as read and write it: `GRANT SELECT, INSERT, UPDATE ON mcp_keys TO <write user>;` unless default privileges already do. No sequence (the id is a uuid the manager makes) and no `DELETE` (a row is never deleted).

- The migration `McpOwnerKeys` adds `mcp_keys.speaks_for_owner` (bool, not null, **false** for every row already there, so no key made before it acts as the
  owner) and changes nothing else. An older manager keeps working on the new schema (it never reads the column, and the default fills it on insert).
  **Order: apply it, then deploy** the manager that has it: that manager reads the column with the rest of the row, so on a database without it the keys made
  on the page cannot be read and stop working (the keys of the deploy settings still do) until the migration is applied. Ready, **not applied**: run
  `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api` as the user that owns the tables (or let `Database:MigrateOnStart`
  do it); no new grant is needed.
- The migration `RuleRewardsPerDay` adds `wallets.rule_coins_on` / `rule_coins_today` and `progress.rule_xp_on` / `rule_xp_today` (a UTC day as text up to 10,
  null; a bigint, not null, **0** for every row already there): what rule mechanics paid an account on that day, so the manager holds the caps per account
  and UTC day ([RULE_MECHANICS.md](RULE_MECHANICS.md#coins-and-experience-in-the-report)). It changes nothing else. An older manager keeps working on the new
  schema (it never reads the columns, and the defaults fill them on insert). **Order: apply it, then deploy** the manager that has it: that manager reads
  the columns with the rest of the row, so on a database without them the wallets and the progress cannot be read (coins and experience of a life are
  not given and are logged, the shop, the profile and the levels fail) until the migration is applied. Ready, **not applied**: run
  `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api` as the user that owns the tables (or let `Database:MigrateOnStart`
  do it); no new grant is needed.
- The migration `RewardPowerUps` adds the power-up of a reward to `rewards`: `power_up_effect` (text up to 32, null), `power_up_amount` (double, default 0) and `power_up_seconds` (integer, default 0). It only adds columns with defaults: every reward already saved gives no power-up and behaves as before, and the manager that is live now keeps working on the new schema (its saves leave the three at their defaults). A manager that has power-ups in its code reads the columns, so this one goes **before** that manager goes live. Ready, **not applied**: run `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api` as the user that owns the tables; new columns need no new grants.
- The migration `RewardsCatalog` makes rewards a catalog: it creates `rewards`, `prize_rewards` and `world_event_rewards`, **copies every reward that was embedded** in a prize, the boss, the bounty or the maze into the catalog (only those that give something; ids `prize-<id>-reward`, `turret-reward`, `bounty-reward`, `maze-reward`, names like `Gold reward`) and links the owner to it, and then drops the `reward_*` columns the migration below added. Nothing is lost and no default changes: the copy runs before the drop, in the same migration. `Down` adds the columns back and copies the first reward of each owner into them. It is a hand-edited migration (the generated one only created tables and dropped columns): the SQL between is the data copy. Ready, **not applied**: run `dotnet dotnet-ef database update --project src/Application/Application.Manager.Api` before a manager that has this change goes live (an old manager reads the dropped columns). The room lists stay in their tables: rooms are runtime objects, so the lists keep working as they did and are only forgotten on request (the admin page has a button). The only `AddColumn<bool>` calls are in `Down` and carry `defaultValue: false`; in `Up`, `rewards.mend` and `rewards.grants_random_perk` are plain `boolean` columns of a new table, filled by the copy.
- The migration `PerkRewards` added the **reward columns** to `prizes`, `bosses`, `world_event_bounty` and `world_event_maze` (the migration above moved them to `rewards`)
  (`reward_random_perk`, `reward_extra_lives`, `reward_tier_surge_min`, `reward_tier_surge_max`, `reward_tier_surge_perk`, `reward_bonus_mass`,
  `reward_mend`), `cooldown_seconds` and `duration_seconds` to `perks`, `target` to `perk_effects`, and `extra_life_keep_share` and
  `extra_life_protect_seconds` to `gameplay_settings`. Every new column has a default that keeps the config as it was: rewards off, no
  cooldown, no target; the two extra life settings default to **0.5 and 3** (the game's own defaults; the generated defaults of 0 would have
  made a saved config's extra lives keep no mass and protect nobody, so the migration sets them by hand). `reward_tier_surge_perk` has no
  foreign key to `perks` (the config check refuses a perk that does not exist when it is saved). Like the others, it is **ready but not applied**
  until you run it; new columns need no new grants, they are on tables the manager already uses.
- The migration `RewardOnlyTiers` added `perk_tiers.reward_only` (bool). The generated default of **false** is the right one: every tier already saved stays eatable, so a saved config behaves exactly as before. Ready, **not applied**.
- The migration `WorldEventMaze` added `world_event_maze` and wrote its default row the same way. Like the others, it is **ready but not
  applied** until you run it. Tables created by the admin database user must be usable by the manager's database user (see below).
- The migration that added the fruit shower, bounty, mine field and sugar rush tables also wrote their default row, so a config saved before
  them keeps working. If one of those rows is missing anyway, the manager reads that event at its defaults and the next save writes the row.

What is **not** in it, as everywhere else: the recovery phrase, a device token, a social account's id, an MCP key. Only their hashes.

## What goes in at start (the seed)

When the manager starts with a connection string, after the migrations (if switched on), it puts in the database what the game starts from. Every
step is safe to run again, and a failed step is logged and does not stop the manager.

| Step | What | When |
|---|---|---|
| Achievements | the achievements of the game, from the code | always, but only the ones not in the table yet: what is there is never overwritten, an administrator may have changed it |
| Cosmetics | the cosmetics of the shop, from the code (docs/COSMETICS.md) | always, the same way: only the ones not in the table yet |
| Gameplay config | the perks, prizes, events, boss and room lifetimes: the old `gameplay.json` if the file is there (`GameplayConfiguration__StorePath`), else the defaults (the built-in perks written out) | only when the gameplay tables are empty |
| Files | the accounts (`AccountsConfiguration__StorePath`) and their stats and unlocks (`AccountsConfiguration__StatsPath`) | only when `accounts` is **empty**, in one transaction: all of it or none |

So the data the game already has in its files is what the database starts with. The files are only read: they are not changed or deleted, and
they stay as the way back (remove the connection string and the manager uses them again). Once the database has accounts the files are ignored,
so anything players did after that is only in the database.

An unlock of an achievement that is no longer in the game is left out of the import (the catalog could not point to it); the log says how many.

On the home cluster the manager keeps the two paths set (`deploy/homelab/values/manager.yaml`), so the first start with a connection string imports
what is on the pod's volume.

## The stores

`EfAccountStore` and `EfStatsStore` implement `IAccountStore` and `IStatsStore`, the same interfaces the file stores do, so `AccountService`
and `AchievementService` did not change. They open a pooled `DbContext` per call.

- A username (any case) and tag, a device token hash and a social account each belong to one account. The **database** enforces it with unique
  indexes, so it holds with several manager instances too. A refused add or update changes nothing.
- A report is applied in **one transaction**: the report id, the counters and maxima and the unlocks together, or none. `stats_heads.version`
  is a concurrency token: if two reports for one account run at once, the one that loses starts again from what the winner saved, so the
  numbers add up exactly and an achievement unlocks once.

## Migrations

Migrations are in `src/Application/Application.Manager.Api/Persistence/Migrations`. The tool is a local tool (`dotnet-tools.json`):

```bash
dotnet tool restore
# add one, after changing the model (it never connects)
dotnet dotnet-ef migrations add WhatChanged --project src/Application/Application.Manager.Api --output-dir Persistence/Migrations
# apply them by hand (the connection string comes from SNAKE_DB)
SNAKE_DB="Host=localhost;Database=snake;Username=snake;Password=..." dotnet dotnet-ef database update --project src/Application/Application.Manager.Api
# the SQL instead of running it
dotnet dotnet-ef migrations script --idempotent --project src/Application/Application.Manager.Api
```

**The tables must be usable by the user the manager connects as.** The manager connects as the database owner, which can only use tables it has
rights on. A table made by another user (say an admin user that applies the migrations) is refused to the manager with `permission denied for
table ...`, and the page that reads it answers `500`. Two ways to avoid it:

1. **Apply migrations as the owner** (the user the manager uses). Everything is then owned by it. This is the simple one when you have its password.
2. **Apply them as another user, and give the owner access once**, with default privileges for what that user creates (run by that user or a superuser):

   ```sql
   ALTER DEFAULT PRIVILEGES FOR ROLE <admin user> IN SCHEMA public GRANT ALL ON TABLES TO <owner>;
   ALTER DEFAULT PRIVILEGES FOR ROLE <admin user> IN SCHEMA public GRANT ALL ON SEQUENCES TO <owner>;
   ```

   Tables that already exist need a `GRANT ALL ON <table> TO <owner>;` (or `ALTER TABLE <table> OWNER TO <owner>;`) once.

Do **not** count on `Options=-c role=<owner>` in the connection string to make the owner own what a migration creates: it applies to the first
statements of a session only, because Npgsql resets the role whenever the migration gives its connection back to the pool.

A test (`DatabaseWiringTests`) fails when the model has changes no migration covers, so a forgotten migration does not get through.
The history table is `migrations_history`.

### `AchievementConditions` (made, **not applied**)

Creates only the table `achievement_conditions` (`achievement_id` primary key and foreign key to `achievements` with cascade, `scope` varchar(16), `also`
varchar(1024)). It touches no existing table or column. A separate table, not a column, so a database without it still reads every achievement.

**The manager works without it.** It checks once whether the table exists (and again every minute while it does not): without it every achievement is read
and unlocked as before, and the combined defaults are left out of the sync until the table is there (they are put in at the start after it). Saving a
combined or one-life achievement is refused with `409 needsMigration`; saving a one-stat one works. Apply it by hand like the others (above), and give the
owner rights on the new table if another user applies it. **Order:** apply the migration, then deploy the new manager: an older manager still running after it
would read a combined achievement as its first condition only.

### `AccountPreferences` (made, **not applied**)

Creates only the table `account_preferences` (`account_id` uuid primary key, `document` varchar(1024), `steering` varchar(16), `updated_at` bigint, `version`
integer). It touches no existing table or column and has no foreign key. Apply it by hand like the others (above), and give the owner rights on the new table
if another user applies it.

**The manager works without it.** The store throws without the table and the service turns that into "nothing": reading answers `204` (no preferences), saving
answers `503 preferencesUnavailable`, the MCP summary says the preferences are not kept right now, and the site keeps the player's preferences on the device,
with no message to the player (a test drops the table and calls the endpoints). A page asks for the account's preferences once and stops asking after the first `503`. Apply the migration,
then the preferences start to follow accounts with no deploy.

### `KeptLives` (made, **not applied**)

Creates only the table `kept_lives` (the columns above; primary key `pk_kept_lives` on `id`, indexes `ix_kept_lives_owner_key_outcome` and
`ix_kept_lives_outcome_expires_at`). It touches no existing table or column and has no foreign key. Apply it by hand like the others (above), and
give the owner rights on the new table if another user applies it (`GRANT SELECT, INSERT, UPDATE, DELETE ON kept_lives TO <write user>;`).

**The game works without it, as before.** The store throws without the table and `KeptLifeService` turns that into "nothing kept": a game server
that hands in a life is answered `503 keptLivesUnavailable`, and the life then ends as a snake that left always did (its stats are reported then);
a join finds nothing to take and the player starts fresh, with no error; the cleanup does nothing; the MCP tool says lives are not kept right now
(a test drops the table and calls every path). Without any database the manager keeps lives in memory (gone when it restarts).

The endpoints are for game servers only (`[ApiKeyAuth]`, the key they already use): `POST /kept-lives` (`owner`, `origin`, `kind`, `document`,
`accountId`, `abandonReport`; `204`, `400 invalidKeptLife`, `413 keptLifeTooLarge` past 8 KiB, `503`) and `POST /kept-lives/take` (`owner`,
`origin`; `200 { document }` once, then `204`). A life is checked on the way in with the game's own reader (`KeptLifeCodec`: version, every
number), the owner and origin by their shape, and an account's report only with the account that owns the life. Expired lives are ended once a
minute (`KeptLifeCleanupService`), which applies their reports. Settings: the game settings `keptLives.keepMinutes` (10) and `keptLives.pausedHours` (24,
a life put away on purpose, [GAME_DESIGN.md](GAME_DESIGN.md#5d-stepping-away-on-purpose-a-pause)), [GAME_SETTINGS.md](GAME_SETTINGS.md).

For the step away: `POST /kept-lives/peek` (`owner`; game servers only) says whether a life is waiting; `GET /kept-lives/mine` tells the player asking
(the bearer device token's account, else the device of `X-Keep-Key`) the score, perks, kind, until when and, for a private room's life, its room;
`DELETE /kept-lives/mine` ends it for good ("Start fresh", outcome 4) and applies its report.

## Tests

The store tests run against SQLite in memory, created from the model, with a connection per context like Postgres. They need nothing installed.
The migrations are checked against the model by the test above, but only a real Postgres runs them: do that once after a new migration
(`database update` above, on an empty database).

## Not done yet

- Rooms (the live registry) are still memory. Roles are in `docs/ROLES.md`.
