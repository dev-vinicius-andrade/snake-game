# Game settings (the numbers of the rules, tunable live)

The numbers that decide how the game plays are **game settings**: described by themselves, stored with the gameplay config, read and
changed by key from the admin page (the Rules tab), the HTTP API and the MCP server, through one service. Design and later phases:
[research/CONFIG_ENGINE.md](research/CONFIG_ENGINE.md).

## What is tunable

Two groups of `GameplayConfig` today, each a record in `Domain.Game` whose properties carry `[Setting]`:

| Group (key prefix) | Record | Categories | Examples |
|---|---|---|---|
| `snakeRules` | `SnakeRulesOptions` | Movement, Size, Boost, Shots, Food, Spawn | `snakeRules.shotCostMass`, `snakeRules.shotCooldownMilliseconds`, `snakeRules.boostSpeedMultiplier`, `snakeRules.turnRateDegreesPerSecond`, `snakeRules.maxLength`, `snakeRules.spawnProtectionSeconds` |
| `massDamage` | `MassDamageOptions` | Damage, Healing | `massDamage.bodyShare`, `massDamage.headMinimum`, `massDamage.sizeRatioExponent`, `massDamage.healMost` |

A key is the group name, a dot and the property in camel case. Values are numbers, whole numbers or true/false; each has a range, a unit
and when it applies (`live`: next tick of every room; `nextLife`; `newRooms`; `restart`). The full list, with labels and ranges, is the
schema: `GET /admin/gameplay/schema` or the MCP tool `game_settings_schema`. The game servers pick a change up with the config
(`GET /gameplay`, every few seconds) and reconfigure the rules live.

## Rules of a change

- **All or nothing.** A change of several keys is saved whole or not at all; each refused key gets its own message (unknown key, wrong
  kind, a fraction for a whole number, out of range, or the group's own rule, such as a least above a most).
- **On a revision.** A change says the revision it was made on (`expectedRevision`); when the config moved on meanwhile it is refused
  (`409 revisionChanged`) and nothing is saved. The revision is compared where the save happens, so two admins cannot both win.
- **Logged.** Every saved change, from any channel, is written to the change log the MCP tool `mcp_changes` reads: the channel
  (`admin` for the admin page, `mcp`), who (the MCP key's label, or `owner` / `admin` on the page; never an account), each key with its
  old and new value, and the revisions. A change to the values in force saves nothing and logs nothing.
- **Owner only.** A setting marked `OwnerOnly` is left out of the schema and the values for anyone but the owner (the site admin key, or
  an account with the owner role: [ROLES.md](ROLES.md)) and refused to them as an unknown key. An MCP key is never the owner. None is
  marked yet; the bot groups will be (CONFIG_ENGINE.md, section 4).

## HTTP (admin auth, as `/admin/gameplay`)

| Route | Body | Answer |
|---|---|---|
| `GET /admin/gameplay/schema` | | `{ categories, settings: [{ key, category, label, description, type, min?, max?, step?, unit, applies, default, advanced }] }` |
| `GET /admin/gameplay/settings` | | `{ revision, values: { key: value }, defaults: { key: value } }` |
| `PATCH /admin/gameplay/settings` | `{ expectedRevision, changes: [{ key, value }] }` | 200 as GET; 400 `{ errors: [{ key, message }] }`; 409 `{ error: "revisionChanged", revision }` |
| `POST /admin/gameplay/settings/check` | `{ changes: [{ key, value }] }` | 200 `{ errors: [{ key, message }] }`, empty when fine; saves nothing |
| `POST /admin/gameplay/settings/reset` | `{ expectedRevision, keys? \| category? \| all? }` (exactly one) | as PATCH |

The old whole-config save, `PUT /admin/gameplay`, keeps the stored groups it does not carry (`snakeRules`, `massDamage`), as it keeps the
custom events.

## MCP

`game_settings_schema` (read, optional `category`), `game_settings` (read, optional `category`, `key`, `changedOnly`),
`check_game_settings` (read, `changes`), `change_game_settings` and `reset_game_settings` (write, two calls: a summary of each value old to
new and a confirm token, then the save on the revision the summary was made on). See [MCP.md](MCP.md).

## Storage

With a database, one row per group in `gameplay_sections` (name, json, updated_at), saved with the rest of the config in one transaction;
a group with no row reads as its defaults ([DATABASE.md](DATABASE.md)). Without one, the gameplay file holds them with the rest. A new
setting, or a new group, needs no migration.

## Adding a setting

1. Add a property with `[Setting("Label", Category = ..., Description = ..., Min = ..., Max = ..., Step = ..., Unit = ...)]` to a
   registered group (`SnakeRulesOptions`, `MassDamageOptions`), with its default as the initializer; keep `EnsureValid` checking it.
2. Make the rule that uses it read it from the group's live settings, as the others do.

That is all: the schema, the Rules tab, the HTTP routes, the MCP tools, the storage and the change log pick it up by themselves.

A **new group** is a record implementing `ISettingsGroup`, a property of `GameplayConfig` (default `new()`, checked in `EnsureValid`) and a
line in `GameSettings`' registered groups; the manager stores and keeps it with no code of its own.
