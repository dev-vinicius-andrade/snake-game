# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Overview

Multiplayer snake game. .NET 8 backend (SignalR + RabbitMQ + Redis) with an Angular 17 UI. Solution: `src/SnakeGame.sln`. All code lives under `src/`. No tests exist yet (`src/Tests` empty; roadmap item).

## Product goal and game rules

Goal: multiplayer snake game, pixel-art clone of slither.io. Unique feature: control snake with eyes (eye tracking) for accessibility.

Rules:
- Head hits another snake's body = dies. Dead snake's points/fruits drop around where it died; others can grab them.
- Eating food grows snake, up to a full length (half the width of its room's map, at most 192 segments; a room's map follows how many people it is for, `docs/ROOMS.md`); past it more mass only makes it wider and tougher (`docs/GAME_DESIGN.md`, 2a). Fruits eaten are also the resource for two abilities: **boost** and **shoot**. Both consume fruits, so snake shrinks again. A shot costs 1 mass, or 0.5% of the shooter's mass if more, for each shot of a volley, and a snake fires only the shots it can pay for (`ShotCostRules`); half of the mass a boost spends is left behind the tail as food (`SnakeRulesOptions.BoostTrailShare`), both in `docs/GAME_DESIGN.md` section 2.
- **A snake's mass is its life** (`docs/GAME_DESIGN.md`, sections 3 and 4; numbers in `MassDamageOptions`, rule in `MassDamageRules`). A shot takes a share of the target's mass: on the body 8% between snakes of the same size (at least 3, at most 20%), on the head about three times that, 25% (at least 10, at most 60%), times `(shooter size / target size)^0.5`; armor lessens both. The mass taken falls as food where the shot hit. A hit that takes the last of the mass, or finds none, kills (an extra life saves it once, keeping half of what it had). Nothing is cut: losing mass makes a snake shorter from its tail, or thinner at full length.
- A shot stops at the first part of a snake it reaches, so the body shields the head; the piercing shot is a perk only a reward gives (`docs/PERKS.md`).
- Balance: a big snake loses a small share to a small shooter, and a much bigger shooter takes at most 20% (body) or 60% (head) of a small one per shot, so nobody dies of one shot while it has more than the minimum.
- Lightning and meteors cost the mass of the body segments they reach, or on the head what a new snake's shot on the head takes (killing when that is the last of it); mines cost body mass and never kill; the zone costs mass while the head is outside (`docs/WORLD_EVENTS.md`).
- No segment has hit points and nothing turns red. Healing gives mass: regeneration a little every second, the heal pulse and a mend at once; eating is simply gaining life (`docs/PERKS.md`).
- A snake is born somewhere safe (clear of other snakes, inside the safe zone, out of strikes, mines, the turret, the vault and a maze) and cannot be hurt for its first 3 seconds; meanwhile it neither dies on a body nor kills a snake that runs into its own. Shooting ends that protection at once (`docs/GAME_DESIGN.md`, 5a).

## Working conventions

- Always respond in caveman style (`/caveman:caveman`).
- .NET work: follow `/develop:dotnet8`. Site/frontend work: follow `/vue-skills-bundle:vue-best-practices`.
- Frontend target is the Vue app `src/Application/Application.Ui`. `Application.Ui.Angular` is a throwaway starter: ignore it, do not build on it (it holds uncommitted webgazer experiments; leave alone).
- Every new functionality gets its MCP tools in the manager's MCP server (`docs/MCP.md`) in the same change: read tools for what it shows, two-call write tools for what an admin can change. A feature without them is not done.
- Bootstrap subagents via `/savvy-flow:savvy-flow`. Model choice: cheap model (haiku / savvy-light) for simple tasks, sonnet for general coding, opus for heavy thinking or orchestration.

## Commands

Run from `src/` unless noted.

```bash
# Game server / manager API (.NET)
dotnet build SnakeGame.sln
dotnet run --project Application/Application.Game.Server/Application.Game.Server.csproj
dotnet run --project Application/Application.Manager.Api/Application.Manager.Api.csproj

# Vue UI (Application/Application.Ui) — the real frontend; port 5143; manager api url via VITE_MANAGER_URL (see .env.example)
npm install && npm run serve
npm run build       # vite build + vue-tsc
npm run lint
npm test            # vitest run (specs live next to sources as *.spec.ts)
npx vitest run src/game/snapshot.spec.ts   # single spec

# Angular UI (Application/Application.Ui.Angular) — legacy starter, ignore

# Run everything locally without compose: see docs/LOCAL_DEV.md (RabbitMQ recipe, env vars, join flow)

# Docker compose (profiles pick which services start)
docker compose --profile server-core-plus-local-enviroment-plus-ui-angular up --build
```

Compose profiles: `server-core`, `server-core-plus-local-enviroment` (adds redis, rabbitmq, etc.), `server-core-plus-ui-angular`, `server-core-plus-local-enviroment-plus-ui-angular`, `ui-angular`, `local-enviroment`. Local HTTPS dev certs: README says use Visual Studio with `docker-compose.dcproj` as startup project.

## Architecture

Three cooperating apps (diagram: `docs/images/architecture.png`):

- **Application.Game.Server** — owns game state per room (snakes, food, collisions). Many instances can run. Background workers in `Workers/`: `EventbusWorkerService` (consumes RabbitMQ `player-join-request` queue), `GameWorkerService` (game loop), `FoodGeneratorWorkerService`. `Hubs/GameHub.cs` is the SignalR hub players connect to for gameplay.
  Coins and cosmetics (skins, glows, backgrounds bought with coins earned by playing; looks only, never rules): see `docs/COSMETICS.md`.
  Experience and levels of accounts (earned per life like coins; shown, no rule reads them yet; skill tree and room tiers are designed, not built): see `docs/PROGRESSION.md`.
  Game settings (the numbers of the rules by key, changed live from the Rules tab, the admin API and MCP through `GameSettingsService`): see `docs/GAME_SETTINGS.md`.
  Bot snakes fill rooms so nobody plays alone: `BotRunner` + `BotBrain` (Domain.Game), run inside the room loop; a bot is a player whose id starts with `bot:` and is not counted as a person. See `docs/BOTS.md`.
  Bots pass for people everywhere a browser looks, with one exception: the bots a host asks for in a private room (how many, easy/normal/hard) play openly as `BOT_` and a name, on no account and no score board, in that room only (`OpenBots`, `BotDifficulties`); no person may be named `BOT_`.
- **Application.Manager.Api** — middleware between UI and game servers. `Controllers/JoinController` receives join requests and publishes to RabbitMQ; `Hubs/ManagerHub` pushes the chosen game server's connection data back to the UI over SignalR. Auth via API keys (`AuthConfiguration:ApiKeys`).
- **Application.Ui** (Vue) — intended client; talks to Manager Api (REST + SignalR) then connects to assigned game server's SignalR hub. (Existing Angular UI follows same protocol but is legacy.)

Join flow: UI → Manager Api → RabbitMQ exchange → any Game Server with free room accepts (else requeues for another server) → server calls Manager Api (using `ManagementApiConfiguration:ApiKey`) → Manager notifies UI via SignalR with server address → UI connects to game server.

`Application.Service.Orchestrator` (Docker.DotNet worker, spawns game server containers) is unfinished — roadmap item.

Shared code in `src/Library/` (`Commons`, `Commons.Api`, `Commons.Eventbus.RabbitMq`, `Commons.Game.Domain`, `Commons.Game.Server`, `Extensions.DependencyInjection`) and `src/Domain/Domain.Game` (game logic). Each .NET app's `Program.cs` follows the same pattern: `InitializeAppConfiguration` loading from a `Configurations/` folder, `AddAppSettings<AppSettings>`, then DI/pipeline setup.

## Configuration

Each .NET app reads `Configurations/appsettings.json`; override with standard .NET env vars (`AppSettings__EventbusConfiguration__ConnectionString`, `ServerConfiguration__Domain`, ...). Detailed reference: `docs/configurations/*.md`. API key is committed in appsettings for demo purposes.

Angular uses `angular-server-side-configuration` (ngssc) for runtime env config in Docker; see `docs/configurations/ANGULAR_UI_CONFIGURATIONS.md`.

CI (`docs/CI.md`): `.github/workflows/ci.yml` (server tests per test project, site build and tests, deploy script checks) on every push; `release.yml` and `deploy.yml` deploy a version from a runner in the cluster; `itch.yml` uploads the site to itch.io on `v*` tags.
