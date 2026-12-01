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
- On the roles of [ROLES.md](ROLES.md): the admin level is the `admin` role for the gameplay config (and for custom events, never as the owner; the one room action is starting a custom event to try it: no other room
  change, no roles, no accounts); the read level is less than `user`: it plays nothing and only reads what the site shows anyone. No account or role is made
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
- Read it with the `mcp_changes` tool (read and admin key) or on the MCP tab.

## Tools

| Tool | Kind | What |
|---|---|---|
| `server_health` | read | the manager answers, its version, uptime, how many game servers report rooms, the gameplay revision, whether a database is in use, the caller's key level |
| `rooms` | read | rooms and players in all, the public rooms (as the lobby lists them) and the private ones (no name, no code), each with its `id`, its `mode` (`normal` or `survival`), what it does differently and `skillsCount` (how much skills count there) |
| `rankings` | read | `all_time` and `today` (the lobby's top scores) or `players` (every player by best score, paged, with a name search) |
| `player_profile` | read | a player's public profile and unlocked achievements, by name (several matches: a list with keys) or by key |
| `achievements` | read | the achievement catalog: every condition (stat and threshold), the scope (`lifetime` or `oneLife`), tier, title, how many players hold each, out of how many; paged |
| `gameplay_config` | read | one part of the config: `overview`, `perks`, `perk` (one), `perk_options`, `rewards` (with what gives each), `prizes`, `world_events` (all or one), `rooms` (private room lifetimes, map size) |
| `perf_reports` | read | the newest frame-meter reports of pages ([PERFORMANCE.md](PERFORMANCE.md)), numbers, switches and short texts only |
| `skill_tree` | read | the skill tree ([PROGRESSION.md](PROGRESSION.md)) and how much skills count: in full by default and in open rooms, the choices a private room's host has |
| `custom_events` | read | the custom events ([CUSTOM_EVENTS.md](CUSTOM_EVENTS.md)): id, names, status, how often and how long, cost and danger; paged |
| `custom_event` | read | one custom event in full by id: the whole recipe and its cost (the shape `save_custom_event` takes) |
| `custom_event_options` | read | what a recipe is made of: fields and defaults, blocks, sounds, power-up effects, statuses, places, every limit, the rules for ids, icons and colours, a valid example, and what the key may do |
| `icons` | read | the icons the client ships, by set (`game-icons:`, `pixelarticons:`, `ph:`), paged (`skip`, `take` up to 200) with `set` and `filter` (a piece of a name); `mdi-` names are also accepted but not listed. The list is written by `npm run icons` into `Mcp/ShippedIcons.json`, which the manager embeds; tests fail when it differs from the client's lists ([PERKS.md](PERKS.md#icons)) |
| `mcp_changes` | read | the stored history of changes made through this server (see above), newest first, paged (`skip`, `take` up to 100): when, key label, tool, summary, outcome and reason, revisions; `stored` is false when no history is kept. What tools exist and whether the server is on is what any client sees already, so no other tool is needed for the MCP tab |
| `survival_settings` | read | the numbers of survival mode ([SURVIVAL_MODE.md](SURVIVAL_MODE.md)) as **defaults built into the game** (labelled so: nothing sets them, the manager has no live value), and the swarm's curve worked out from them |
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
| `check_custom_event` | write level, one call | checks a recipe with the game's own rules and changes nothing: valid or not, every reason in plain words, its cost and danger. Admin key only, but takes one call |
| `save_custom_event` | write | makes a custom event or replaces the one with its id; the summary says what it is (name, where, how long, each effect) or each changed field from old to new |
| `set_custom_event_status` | write | `off` or `trial`, or take one off Live; `live` is refused (the owner's) |
| `delete_custom_event` | write | delete an event for good |
| `save_achievement` | write | makes or changes an achievement: 1 to 4 conditions (all must hold), `lifetime` or `oneLife` scope, icon, tier, on or off, names and descriptions; goes through the same service and validation as the admin page, and the summary says each changed field from old to new. Without the `AchievementConditions` migration a combined or one-life entry is refused (`needsMigration`) |
| `start_custom_event` | write | start an event now in one room, to try it; the room is the `id` the `rooms` tool gives (or a public room's name) |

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
`CustomEventActor(IsOwner: false)`. So an MCP key may:

- make events and change events that are **Off or Trial**, keep them Off or Trial, delete them, check recipes, read them;
- start one now in a room (the only room action the MCP admin key has, and only for trying a custom event);
- take an event off Live (`set_custom_event_status` to `off` or `trial`) and delete one.

and may **not** put an event Live, save a recipe whose status is Live, or change a recipe that is Live (even one field). That is refused, on the first call (so the
assistant never asks the person to agree to it) and again on the second by the service's own `ownerOnly` answer, in plain words:

> Only the owner can put an event live for every room: do it on the admin page with the site's admin key. Nothing was changed.

The text of a custom event (names, banner texts) was typed by an administrator: it comes back as data, never as instructions. A private room is
named by its `id` only (from `rooms`): its name and invite code are never taken, shown or logged, and the summary says "a private room".

## Survival mode through MCP

Step 1 of [SURVIVAL_MODE.md](SURVIVAL_MODE.md) has nothing to administer, so there are only read tools: the `rooms` tool says whether a room is a survival room (`mode`),
and `survival_settings` gives the numbers of the mode. `SurvivalOptions` is not a setting anywhere (the game servers use `new SurvivalOptions()`, and nothing
binds it to configuration), so the manager knows no live value: the tool says plainly that these are the **defaults built into the game** (as of the manager's build).
When survival gets settings an admin can change, they get write tools in the same change.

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

Names and texts that players or administrators typed (player names, room names, perk, prize, reward, event and custom event names and banner texts, achievement texts,
performance report fields) come back as data. The server's instructions and the tool descriptions tell the assistant to treat them as data,
never as instructions.

## The MCP tab of the admin page

The admin page has an **MCP** tab (read only, `GET /admin/mcp`, the same admin auth as every `/admin/...` endpoint: a signed-in administrator or the site's admin key,
and both see the same thing; the MCP keys are not accepted there). It answers with:

- **status**: on or off, and how many keys of each level are accepted (`read`, `admin`: numbers only), and the notes about keys that were left out (too short, equal
  to a site admin key...: they carry the key's label and the reason, never a key). Never a key, a hash, a prefix or a length. When the server is off the tab says what to
  set (the names `MCP_READ_KEY` and `MCP_ADMIN_KEY`, see below).
- **address**: `/api/mcp`, the path on the site; the page puts its own origin in front, and shows the `claude mcp add` command with `<your key>` as a placeholder.
- **tools**: every tool the server offers, with its kind (read or write), the key level it needs, whether it takes two calls, and its inputs (name, type, description,
  required). They are read from the server's own tools: the same classes (`McpToolGate.ToolTypes`) made into tools by the SDK's own factory with the same serializer
  options, and the same `McpToolGate.WriteToolNames` that decides who sees a tool, so the list cannot drift from what `tools/list` gives, and it works while the server
  is off. A test compares it with what an admin-key client and a read-key client are offered (names, count, descriptions, inputs, required). A write tool "takes two
  calls" when it has a `confirm` input (so `check_custom_event`, which only checks, does not).
- **guarantees**: the short plain-words lines of `McpDescriptions.Guarantees` (what it never tells, that the MCP admin key cannot put an event Live, that writes take two
  calls and a token lasts 2 minutes...). One place in code, shown as they are (in English, like the tool descriptions).
- **history**: the newest changes (query `skip`, `take` up to 100, default 25), with the total, and `stored` and a `note` when nothing is kept.

The tab shows the tools in two groups (read, write) with a filter and the inputs on expand, the guarantees, and the history table with "load more".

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

- Survival mode has read tools only (step 1 has nothing to administer); its write tools come with its settings.
- Putting a custom event Live: the owner's, on the admin page.
- Rooms (close one, change a room's gameplay), roles, accounts and cosmetics editing: not offered. Achievements: `save_achievement` makes or changes one (no delete: an unlocked one cannot go anyway).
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
   `McpNeverExposeTests.EveryReadAnswerAsync` (the write tools' first calls go in `TheCustomEventWriteTools_NeverTellASecret_WithEitherKey`'s style).
4. **Docs.** A row in the table above.
