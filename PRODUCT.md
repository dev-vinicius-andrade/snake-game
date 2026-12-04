# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

- **Players (primary):** casual players in a desktop or phone browser, on the game's own site (`snake.web.games.andradev.io`) and, later, on
  itch.io. They drop in for short real-time rounds, alone in a public room or with friends in a private one.
- **Players who steer with their eyes or face:** the reason the game exists. They play the same game, in the same rooms, through the camera
  (or a hardware eye tracker moving the pointer), and must never get a lesser version of any screen or flow.
- **Administrators (secondary):** the owner and the admins who run the live game from the admin page and through MCP: rules, settings, game
  styles, events, rewards, achievements, cosmetics, rooms (`docs/ROLES.md`).

## Product Purpose

Vue.JSnake is a real-time multiplayer pixel-art snake game in the browser: eat, grow, shoot and survive in rooms of up to 30 snakes. Success is
a round that is fun to drop into, fair between big and small snakes, and fully playable without hands.

## Positioning

A pixel-art, slither-like snake where mass is life (shots, boosts and hits all spend or take mass) that can be played end to end with the eyes
or the face through the camera, with camera frames processed in the browser and never uploaded.

## Operating Context

- Players arrive on the lobby, pick a nickname, and play now, create a private room, or join by invite code or link. Accounts are optional and
  carry coins, cosmetics, experience, skills and badges.
- Controls: keyboard, mouse aim, touch, game controller, and eyes or face by camera; a "How you play" page sets steering, sound and HUD once,
  following an account across devices (`docs/EYE_TRACKING_PLAN.md`, `docs/ACCOUNTS.md`).
- Rooms are filled with other snakes so nobody plays alone (`docs/BOTS.md`); survival mode is a private-room variant against a swarm
  (`docs/SURVIVAL_MODE.md`).
- Administrators change the live game without deploys: the admin page's tabs and the MCP server (`docs/MCP.md`), game styles kept in git
  (`docs/GAME_STYLES.md`).

## Capabilities and Constraints

- Stack: Vue 3 + Vuetify site (`src/Application/Application.Ui`), .NET 8 game server and manager API with SignalR, RabbitMQ, Redis and
  PostgreSQL, deployed to a home-lab Kubernetes cluster. The Angular app in the repo is a legacy starter and is not the product.
- Languages: English and Brazilian Portuguese for every visible text.
- Camera use is opt-in; frames never leave the browser. Keyboard, controller and touch always work whatever steering is chosen.
- Other snakes pass for people everywhere a browser or a non-owner can look; only the open `BOT_` bots a host asks for in a private room are
  named as such. No player-facing or admin-facing text may tell them apart.
- Cosmetics are looks only and never change a rule (`docs/COSMETICS.md`).
- The itch.io build exists but is on hold; nothing goes to itch.io until the owner says so (`docs/ITCH.md`).
- License: MIT. No GPL dependencies (why WebGazer was rejected for MediaPipe).

## Brand Commitments

- Name: **Vue.JSnake**. Pixel art is the game's identity.
- Voice: plain, short, friendly sentences; the rules are explained in everyday words (`docs/O_JOGO.md`).

## Evidence on Hand

- The live game at `https://snake.web.games.andradev.io`, and the itch.io page draft (`docs/itch-page.html`, `docs/itch/cover.html`).
- Player-facing rules in Portuguese (`docs/O_JOGO.md`) and the design in English (`docs/GAME_DESIGN.md`).
- No testimonials, player counts, press or reviews exist; do not invent them.

## Product Principles

1. Hands-free is first-class: every screen and flow works with eyes, face or mouse aim, not only the board.
2. Mass is life: one resource drives growth, abilities and damage, and every screen explains it the same way.
3. Fair at every size: no one dies of a single shot while above the minimum, and big snakes never simply erase small ones.
4. Others pass as people: nothing a player or an admin sees reveals which snakes are bots.
5. Change the live game without deploys: everything an admin can tune is a setting, a rule, an event or a style, reachable from the admin page and MCP.

## Accessibility & Inclusion

- WCAG 2.2 AA for the site, menus and admin page.
- Hands-free play (eyes or face by camera, mouse aim, hardware eye trackers through the pointer) works end to end, including menus and dialogs.
- Every text in English and Brazilian Portuguese.
