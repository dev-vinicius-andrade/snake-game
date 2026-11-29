# Private rooms, invites and room administration

## Player flow

1. **Create room** (start page): optional name, optional max players. The manager picks a 6 character invite code
   (letters and digits without 0, O, 1, I, L) and asks a game server for a *private* room.
2. The host lands in the game with `?room=<id>&code=<code>`. A badge shows the code and copies the invite link
   `https://<site>/join/<code>`.
3. A friend opens the link (or types the code on the start page). The join page shows the room name and player count,
   asks for a nickname and joins through `POST /join/code/{code}`.
4. Private rooms are never picked by **Join random room**. Public rooms behave as before.

## Gameplay of a room

The dialog also has a **Gameplay** panel: the perks, prizes, rewards and world events **the administrator made**, each *Default*, *On* or *Off* for
this room, the storms and the turret boss with a strength (calm, on, wild), and all perks or all prizes at once. The host only
switches what exists; creating or editing a perk, a prize, a reward or an event is for administrators (the Gameplay tab). It is sent
with the room and kept with it. An administrator can change it later from **Configure** in the rooms list: one dialog for the whole
room, which can also start an event in it. See [WORLD_EVENTS.md](WORLD_EVENTS.md#gameplay-per-room) and
[PERKS.md](PERKS.md#perks-prizes-rewards-and-events-per-room).

## Wire

| Step | Call |
| --- | --- |
| Host asks for a room | `POST /rooms { id: <manager hub connection id>, name?, maxPlayers }` (202, `{ code }`) |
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

## Limits and known gaps

- The registry is in memory in one manager instance. A restart forgets rooms until the next heartbeat (5 s); private room codes come back with it.
- Game servers accept the manager's call with the same API key they use toward the manager.
- Observed once during a manual run: the first `JoinRoom` into a room whose host had died timed out after 3 s and worked on retry. Not investigated.
