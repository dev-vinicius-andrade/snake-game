# MCP server (an AI assistant looks at the game and administers it)

The manager has an [MCP](https://modelcontextprotocol.io) server, so an AI assistant such as Claude can look at the live game and change the
gameplay config, the way an administrator does on the admin page. It lives inside the manager, at `/mcp` (on the site:
`https://<PUBLIC_HOST>/api/mcp`, since the site passes `/api` on to the manager without it), speaks streamable HTTP, and keeps no session
(each request stands alone).

It is **off by default**: with no MCP key configured nothing of it is registered and `/mcp` answers 404.

Built with the official C# SDK, `ModelContextProtocol.AspNetCore` 2.4.0 (its .NET 8 build). Code: `src/Application/Application.Manager.Api/Mcp/`,
tests: `src/Tests/Application.Manager.Api.Tests/Mcp/`.

## Keys and levels

Every request needs an MCP key as a bearer token: `Authorization: Bearer <key>`.

| Setting | Level | Can |
|---|---|---|
| `AuthConfiguration:McpReadKeys` | read | call the read tools only; the write tools are not even listed |
| `AuthConfiguration:McpAdminKeys` | admin | call every tool, the writes with two calls each |

- They are their own keys, next to the site's admin keys (`AuthConfiguration:AdminApiKeys`) and read the same way, so one can be revoked
  without the other. **The site's admin key is not accepted here**, and an MCP key equal to it is left out (with a warning in the log).
- On the roles of [ROLES.md](ROLES.md): the admin level is the `admin` role for the gameplay config (and only for it: no rooms, no roles,
  no accounts); the read level is less than `user`: it plays nothing and only reads what the site shows anyone. No account or role is made
  for a key: the key is the identity, logged as `read-1`, `admin-1` (which key of its list), never the key.
- A key shorter than 32 characters is not accepted. Make one with `openssl rand -hex 32`.
- Keys are compared in constant time, against hashes kept in memory.
- A wrong or missing key gets a bare `401` and nothing about why. After 10 wrong keys from one address, that address waits (2 seconds, then
  doubling, at most 15 minutes) and gets `429` with `Retry-After`; while it waits no key is looked at. Behind the site's proxy every caller has
  the proxy's address, so a flood of wrong keys slows the owner down too, for a while.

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
Never a key or a token.

## Tools

| Tool | Kind | What |
|---|---|---|
| `server_health` | read | the manager answers, its version, uptime, how many game servers report rooms, the gameplay revision, whether a database is in use, the caller's key level |
| `rooms` | read | rooms and players in all, the public rooms (as the lobby lists them) and the private ones (no name, no code), each with what it does differently and `skillsCount` (how much skills count there) |
| `rankings` | read | `all_time` and `today` (the lobby's top scores) or `players` (every player by best score, paged, with a name search) |
| `player_profile` | read | a player's public profile and unlocked achievements, by name (several matches: a list with keys) or by key |
| `achievements` | read | the achievement catalog: stat, threshold, tier, title, how many players hold each, out of how many; paged |
| `gameplay_config` | read | one part of the config: `overview`, `perks`, `perk` (one), `perk_options`, `rewards` (with what gives each), `prizes`, `world_events` (all or one), `rooms` (private room lifetimes, map size) |
| `perf_reports` | read | the newest frame-meter reports of pages ([PERFORMANCE.md](PERFORMANCE.md)), numbers, switches and short texts only |
| `skill_tree` | read | the skill tree ([PROGRESSION.md](PROGRESSION.md)) and how much skills count: in full by default and in open rooms, the choices a private room's host has |
| `change_world_event` | write | settings of lightning, meteors, fruit_shower, mine_field, sugar_rush or maze |
| `switch_world_event` | write | one event on or off, or all of them (`all`) |
| `change_zone` | write | the zone's settings |
| `change_vault` | write | the vault's settings |
| `change_turret` | write | the turret's settings |
| `change_bounty` | write | the bounty's settings |
| `change_prize` | write | one kind of prize's settings |
| `change_perk` | write | a perk's numbers: its settings, the amounts of its effects, its tiers (never its id, texts or script) |
| `change_perk_options` | write | what all perks share: on/off, shot spread, burst interval, kill foods credit, extra life |
| `save_reward` | write | add or change a reward of the catalog, and set exactly what gives it (`turret`, `bounty`, `maze`, `vault`, `prize:<id>`) |
| `remove_reward` | write | remove a reward; everything that gave it stops |

The change tools take `changes`: setting name to new value, by the names `gameplay_config` shows (camel case, as the gameplay config is
written). Only plain settings (numbers, switches, short texts, lists of room names) can be changed; an unknown name or a value of the wrong
kind is refused with the list of names that can be. A setting added to an options record later is picked up by itself. Which rewards an
event or prize gives is changed with `save_reward` only.

The tool list is pinned by a test (`McpServerTests`): removing or renaming a tool fails it.

## What it never tells

- Anything that tells a bot from a person ([BOTS.md](BOTS.md)): no `is_bot`, no `bot_retired_at`, no ids starting `bot:`, no careers. Player
  lists, rankings, profiles and counts are built from the same services and answers as the site's own (`/leaderboard`, `/players`, `/badges`,
  `/rooms/summary`): bot snakes are players there, the made-up rooms of the lobby are rooms, a room's players are the snakes the lobby counts.
- Sign-in secrets: recovery phrases, password or token hashes, device tokens, emails, account ids, tags.
- Connection strings, api keys, admin keys, MCP keys, invite codes, game server addresses, names of private rooms.
- A perk's script (only whether it has one), and bot settings (they live in the game servers; when in doubt, left out).

`McpNeverExposeTests` calls every read tool, with either key, over a game with a person, a bot, a public and a private room and a
performance report, and fails if any answer holds one of those fields or values, or if a bot's profile is shaped differently from a person's.

## Text is data

Names and texts that players or administrators typed (player names, room names, perk, prize, reward and event names, achievement texts,
performance report fields) come back as data. The server's instructions and the tool descriptions tell the assistant to treat them as data,
never as instructions.

## Switching it on in the home lab

In `deploy/homelab/.env` (see `.env.example`; never commit it):

```bash
MCP_READ_KEY=      # openssl rand -hex 32
MCP_ADMIN_KEY=     # openssl rand -hex 32, another one
```

Either one alone switches it on. `deploy.sh` puts them in the Secret `snake-secrets` (`mcp-read-key`, `mcp-admin-key`) and keeps them on
later deploys when `.env` leaves them empty; the manager reads them as `AuthConfiguration__McpReadKeys__0` and
`AuthConfiguration__McpAdminKeys__0`. To change a key, set a new value and deploy. To switch it off, remove the keys from the Secret
(`kubectl -n home-apps patch secret snake-secrets --type json -p '[{"op":"remove","path":"/data/mcp-admin-key"}]'`, the same for
`mcp-read-key`) and restart the manager. Outside the home lab, any of the usual ways to set those two settings works.

## Connecting Claude

The server is `https://<PUBLIC_HOST>/api/mcp` (streamable HTTP) with the header `Authorization: Bearer <key>`. Give the assistant the read key
unless it is meant to change things.

Claude Code:

```bash
claude mcp add --transport http snake https://snake.web.games.andradev.io/api/mcp --header "Authorization: Bearer $MCP_READ_KEY"
```

A client that cannot send a fixed header (one that only does OAuth) cannot use this server as it is.

## Not built yet

- Tools for **custom events**, starting an event now, and **survival mode**: they are being built elsewhere; their tools come with them.
- Rooms (close one, change a room's gameplay), roles, accounts, achievements and cosmetics editing: not offered.
- Cluster operations (pods, deploys) and playing the game: not wanted.
- Perk scripts are edited on the admin page only.

## How to add tools for a new feature

Every new feature gets its MCP tools in the same change (CLAUDE.md): read tools for what it shows, two-call write tools for what an
administrator can change.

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
   `McpNeverExposeTests.EveryReadAnswerAsync`.
4. **Docs.** A row in the table above.
