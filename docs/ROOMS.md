# Private rooms, invites and room administration

## Player flow

1. **Create room** (start page): optional name, optional max players (the capacity of the room, which also sets the size of its map, see
   [The map of a room](#the-map-of-a-room)). The manager picks a 6 character invite code
   (letters and digits without 0, O, 1, I, L) and asks a game server for a *private* room.
2. The host lands in the game with `?room=<id>&code=<code>`. A badge shows the code and copies the invite link
   `https://<site>/join/<code>`.
3. A friend opens the link (or types the code on the start page). The join page shows the room name and player count,
   asks for a nickname and joins through `POST /join/code/{code}`.
4. Private rooms are never picked by **Join random room**. Public rooms behave as before.

## The map of a room

A room is made for a number of people, its **capacity**, and the size of its map follows from it (`RoomSizeRules.For`,
`src/Domain/Domain.Game/Rules/RoomSizeRules.cs`). The size is worked out once, when the room is made (`RoomsService.CreateRoom`), and kept
for the life of the room: it does not grow or shrink as people come and go.

- A **public** room is for `RoomsConfiguration:MaxPlayersPerRoom` (30) and has the full map, `RoomsConfiguration:Width` x `Height`
  (5760 x 3240), as before.
- A **private** room is for the max players its host picked: 2 up to the server's maximum (*Server default*, the default, is the maximum).
  The area of its map is in proportion to its capacity, the shape of the full map (16:9) is kept, and no side is under about 40% of the
  full one (`MinShare`), so a room for two still plays. Each side is a whole number of 120 world units (`Unit`): a multiple of the head
  size (15), so maze blocks and snake steps fit it, and of the floor grid the client draws (120), so the grid is seamless where the world
  wraps. A capacity of the full one or more, or none, is the full map as configured.

| Capacity | Map | Foods | Longest snake | Shot range |
| --- | --- | --- | --- | --- |
| 2 | 2280 x 1320 | 73 | 76 | 528 |
| 4 | 2280 x 1320 | 73 | 76 | 528 |
| 8 | 3000 x 1680 | 122 | 100 | 672 |
| 16 | 4200 x 2400 | 243 | 140 | 900 |
| 30 | 5760 x 3240 | 450 | 192 | 900 |

What follows the map of the room instead of the configured one:

- **Foods** kept on it: `MaxFoods` (450) on the full map, in proportion to the area, at least one (`RoomSizeRules.FoodsFor`); the food
  generator tops each room up to its own number.
- **The longest a snake gets**: half the width of the room, in segments of 15 (`RoomSizeRules.SnakeLengthLimit`), with
  `SnakeRules:MaxLength` (192) as the ceiling ([GAME_DESIGN.md](GAME_DESIGN.md#2a-length-width-and-size)).
- **The range of a shot**: never more than 40% of the smaller side of the room (`RoomSizeRules.ShotRangeLimit`), whatever adds to it
  ([GAME_DESIGN.md](GAME_DESIGN.md#head-hits), Range).
- **The bots** that fill a room by themselves: in proportion to its capacity ([BOTS.md](BOTS.md)).
- **World events**: one whose area does not fit the room is not started there ([WORLD_EVENTS.md](WORLD_EVENTS.md#events-in-a-small-room)).
- Spawning, wrapping, strikes, mines, the zone, the turret, the vault and the maze already took the room's own width and height.

The client reads the size from each snapshot (`room.width`, `room.height`), as it always did: the floor, the wrap, the compass and the
hints follow it, and the camera never shows more than the room (`viewLayout` with `world`). The create dialog says under the max players that
the map is made for that many. The lobby lists each public room with its people and its capacity (`players/maxPlayers`).

## Bots in a private room

A private room has no bots, unless its host switches them on in the **Create private room** dialog and picks how many (1 up to the max
players minus one, 3 to start with) and how good (easy, normal, hard). They play openly as bots, named `BOT_` and a name, in that room only,
with no account and on no score board. They travel with the other choices of the room, in its gameplay: `"bots": "3"` and `"botDifficulty":
"hard"`. The dialog shows the choice only when `GET /gameplay/toggles` says a host may (`bots`). See [BOTS.md](BOTS.md#bots-a-host-asks-for).

## Skills in a private room

The skills players with an account bought with their levels ([PROGRESSION.md](PROGRESSION.md#skill-tree)) count **in full in an open
room**. The host of a private room picks how much they count there, in the **Create private room** dialog (**Skills**): *count in full*
(the default), *count half* or *do not count* (everyone plays as equals). Everything a skill gives is multiplied by that number (1, 0.5
or 0). It travels with the other choices of the room, in its gameplay: `"skills": "0.5"` or `"skills": "0"`, left out when it is 1. The
dialog shows the choice only when `GET /gameplay/toggles` offers it (`skills: { caps: [0, 0.5, 1], defaultCap: 1 }`); a room that says
nothing of it counts them in full. An administrator's **Configure** of the room keeps it when it says nothing of it. Rooms are in memory,
so nothing about it is stored.

## Gameplay of a room

The dialog also has a **Gameplay** panel: the perks, prizes, rewards and world events **the administrator made**, each *Default*, *On* or *Off* for
this room, the storms, the turret boss and the vault with a strength (calm, on, wild), and all perks or all prizes at once. The host only
switches what exists; creating or editing a perk, a prize, a reward or an event is for administrators (the Gameplay tab). It is sent
with the room and kept with it. A host may switch **on** only what `GET /gameplay/toggles` offers: of the events, the built-in ones and the **Live**
custom events, never a Trial or Off one, and no rule mechanic (`rule:<id>`); the manager drops any other `event:<id>` or `rule:<id>` set to on
from `POST /rooms` (`RoomCreationService`). Switching one **off** is always kept. Trial events and rules run only where an administrator switched
them on in **Configure**, which keeps its full power. An administrator can change it later from **Configure** in the rooms list: one dialog for the whole
room, which can also start an event in it. See [WORLD_EVENTS.md](WORLD_EVENTS.md#gameplay-per-room) and
[PERKS.md](PERKS.md#perks-prizes-rewards-and-events-per-room).

## Wire

| Step | Call |
| --- | --- |
| Host asks for a room | `POST /rooms { id: <manager hub connection id>, name?, maxPlayers, gameplay? }` (202, `{ code }`); `gameplay` may hold `bots` and `botDifficulty` ([Bots in a private room](#bots-in-a-private-room)) and `skills` ([Skills in a private room](#skills-in-a-private-room)) |
| Manager to game servers | RabbitMQ `room-create-request` (`RoomCreatePayload`), first server with capacity takes it |
| Game server answers | `POST /rooms/{requesterId}/created` or `/failed` (API key), manager hub event `onRoomCreated` / `onRoomCreateFailed` |
| Invite preview | `GET /rooms/code/{code}` (404 when unknown) |
| Lobby summary | `GET /rooms/summary` (no auth, read only), see [Open rooms on the lobby](#open-rooms-on-the-lobby) |
| Join by code | `POST /join/code/{code} { id, nickname }`, then the usual `onJoinedRoom` |
| Join refused | game server calls `POST /player/{id}/join-failed`, manager hub event `onJoinFailed { reason }` |
| Room registry | game servers send `POST /rooms/heartbeat` (API key) every 5 s with all their rooms; the manager forgets rooms of a server silent for 20 s |
| Admin close | manager calls `DELETE {server}/rooms/{id}` (API key); players get the hub event `RoomClosed` |

Room joins by id (`POST /join/room/{id}`) answer 404 when the registry does not know the room.
Join requests for a room another server owns are requeued until the owner takes them.

## Open rooms on the lobby

The home screen of the Vue app shows how many rooms are open and how many people play in them (`components/lobby/OpenRooms.vue`,
`composables/useRoomsSummary.ts`). It is information only: a row is plain text, and nothing in it can be used to join a room.

`GET /rooms/summary`, no auth:

```json
{ "rooms": 3, "players": 9, "list": [ { "name": "Arena", "players": 7, "maxPlayers": 20 }, { "name": null, "players": 2, "maxPlayers": 20 } ] }
```

- `rooms` and `players` are totals over every room the registry knows, **private rooms included**.
- `list` has the **public** rooms only, fullest first (then oldest), at most 20. A private room is never in it: its name and its invite code
  are not given to anyone who does not have the invite. No room id, code or game server address is in the answer.
- `players` are the snakes a person that joins plays with, people and bot snakes alike ([BOTS.md](BOTS.md)): a game server sends `snakes`
  with each room in its heartbeat, next to `players` (people only, which is what the capacity and the invite page go by). A public room
  nobody is in shows the bots it gets the moment someone joins.
- **Made-up rooms.** With `LobbyConfiguration:SimulatedRooms:Enabled` on in the manager, the totals and the list also hold rooms that do not
  exist, so the game does not read as empty to a visitor: `MinRooms` to `MaxRooms` of them (1 to 3), each showing `MinPlayers` to `MaxPlayers`
  (24 to 30) of `RoomCapacity` (30). They are full or nearly so on purpose: a game fills a room before it opens the next, so a few full
  rooms and one filling up (the real one, where **Play now** takes the visitor, with its bots) is what a busy game looks like. The numbers come from
  the clock alone (`SimulatedRooms`): every visitor sees the same ones, and they drift a player at a time. Nobody can join one: the lobby only
  shows numbers, and **Play now** goes to a real room. Switch it off with `LobbyConfiguration__SimulatedRooms__Enabled=false`.
- It is read from the registry in memory, so it is as fresh as the heartbeats (5 s). The page asks every 10 s, and not at all while its tab is
  hidden; when one ask fails it keeps showing the last answer.

## Administration

- Page: `/admin` in the Vue app. Sign in with an admin key (kept in `sessionStorage`, gone when the tab closes).
  Lists all rooms (name, code, players, age, game server), deletes them and, with **Configure**, sets what each has of the perks, prizes, rewards and world events the administrator made (the **Gameplay** tab holds the defaults and the catalogs those are made in). Refreshes every 5 s.
- API: `GET /admin/rooms`, `DELETE /admin/rooms/{id}`, `PUT /admin/rooms/{id}/gameplay`, header `X-Admin-Key`.
- Keys: `AuthConfiguration:AdminApiKeys` of the manager. **Empty by default, which closes the admin API to everyone.**
  Set it with an environment variable, never commit a real key:

```bash
AuthConfiguration__AdminApiKeys__0=<long random value> dotnet run --no-build --project Application/Application.Manager.Api --no-launch-profile
```

- Deleting a room tells its players, removes them through the room's own queue, and drops the room and its game state.
  If the game server cannot be reached the room stays listed (502) and disappears once its heartbeats stop.

## Cleaning up

A game server closes **private** rooms that stayed empty for 10 minutes (sweep every 30 s, `EmptyRoomReaper`). The admin page (Gameplay, **Private rooms**) changes this while the game runs: minutes empty, and a longest life for any private room (0: no limit); the config key is `rooms` (`emptyPrivateRoomMinutes` 1..10080, `maxPrivateRoomMinutes` 0..10080). A room nobody ever joined counts from its creation; a room that emptied counts from the sweep that noticed it. Public rooms are never closed this way.

## A life in keeping and rooms

A snake that left alive with its life in keeping (a lost link, a restart of the server: [GAME_DESIGN.md](GAME_DESIGN.md#5c-a-life-in-keeping-lost-link-restart))
comes back only where it is fair (`KeptLifeRules.OriginOf`):

- a life of an **open** room comes back into **any open room**: they play by the same rules. The page asks for the room it was in first
  (`join/room/{id}`), and for any open room when that one is gone;
- a life of a **private** room comes back only into **that same private room, while it exists**: its host's rules (skills, bots, toggles,
  the map) are its own. Rooms live in a game server's memory, so after a restart of the server a private room's life cannot come back and
  expires (its stats are still counted, see 5c); a lost link within the room's life can;
- a **survival** run is not kept in this first version: a survival snake whose link dropped still coasts for the grace and can be taken back
  in time, but after it leaves as a snake that left always did.

A coasting snake, or one counting down to step away ([GAME_DESIGN.md](GAME_DESIGN.md#5d-stepping-away-on-purpose-a-pause)), counts as a player of
its room until it leaves (it is in the world). Once it left it is in no count, no snapshot and no minimap. The room it left does not wait for it:
the place is free. A life put away on purpose follows the same room rules when it comes back.

## Limits and known gaps

- The registry is in memory in one manager instance. A restart forgets rooms until the next heartbeat (5 s); private room codes come back with it.
- Game servers accept the manager's call with the same API key they use toward the manager.
- Observed once during a manual run: the first `JoinRoom` into a room whose host had died timed out after 3 s and worked on retry. Not investigated.
