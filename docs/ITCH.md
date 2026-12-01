# The game on itch.io

Only the **site** goes to itch.io, as an HTML5 game. The manager api and the game server stay in the home lab, at
`https://snake.web.games.andradev.io` (`/api` the manager, `/game` the game server). itch shows the game in an iframe, from its own
domain and from a sub-folder (`https://html-classic.itch.zone/html/<number>/index.html`), and serves the files as they are: one
`index.html`, no rewrites.

```
tag v1.0.5 (or Actions > itch.io > Run workflow)
  └─► .github/workflows/itch.yml: npm ci, npm run build:itch, butler push dist <ITCH_TARGET>:html5 --userversion 1.0.5
                                                     │
              itch.io page (iframe on *.itch.zone) ──┴──► https://snake.web.games.andradev.io/api and /game (cross-origin)
```

## The itch build

`npm run build:itch` (`vite build --mode itch`, then the type check) in `src/Application/Application.Ui`. The normal `npm run build`
is unchanged. What differs is decided in one place, `src/config/buildTarget.ts` (with its spec):

| | Site (`npm run build`) | itch (`npm run build:itch`) |
| --- | --- | --- |
| File paths in `index.html` (Vite `base`) | `/assets/...` | `./assets/...`, so they load from any sub-folder |
| Routes | the address itself (`/join/ABC234`), nginx answers every path | after `#` (`index.html#/account`) |
| Manager address | `VITE_MANAGER_URL` (`/api` behind nginx) | `VITE_MANAGER_URL`, which must be absolute (`https://.../api`) |
| Invite links | the page's own origin | `VITE_PUBLIC_SITE_URL` (else the origin of the manager address) |
| Sign in with GitHub, Discord... | shown when the manager offers it | hidden; sign in with name and phrase works |

Every place that assumed the page's own origin, and what the itch build does about it:

- **Manager address**: every call already goes through `resolveManagerUrl()` (`VITE_MANAGER_URL`); the itch build gets an absolute one.
- **Game server address**: the manager hands it over when a player joins (`gameServerUrl`), built by the game server from
  `ServerConfiguration` as an absolute `https://<host>/game?...` address, so it works from any origin. Nothing to change.
- **Invite links** (`InviteBadge.vue`): from the itch page they point at the public site, because the itch page cannot be opened into a
  room. A player there can still type or paste a code on the home page.
- **Social sign in** (`views/account`, `AccountSettings.vue`): leaves the page for the provider's and comes back to the site, which an
  iframe cannot follow. `useAccount` offers no provider in the itch build, so both the sign in and the link buttons are hidden.
- **Router**: hash history, since itch has no rewrites.
- **Icons, manifest, the face worker, fonts**: relative to `index.html` (checked in the built `dist`). The game icons are bundled into
  the code. The MediaPipe model and wasm come from their CDNs by absolute address (`VITE_FACE_LANDMARKER_MODEL_URL`,
  `VITE_MEDIAPIPE_WASM_URL` to change them).

## Cross-origin on the services

The page on `*.itch.zone` calls the manager and the game server on another host, with credentials (SignalR and the account calls send
them). Both services read `AppSettings:CorsConfiguration`:

- `AllowAll` (default `true`, as it has always been): any origin gets in, with credentials. **The itch page works with this as it is.**
- To let in only the itch page (and the site itself, which is on the same host and needs no entry): `AllowAll=false` and the origins in
  `AllowedOriginPatterns`, where a host may start with `*.` (`https://*.itch.zone`). `*` alone or a wildcard on a top-level domain lets
  in nothing. Details: `docs/configurations/MANAGER_API_CONFIGURATIONS.md` and `GAME_SERVER_CONFIGURATIONS.md`.

In the home lab this is one deploy setting, unset by default, for both services at once:

```bash
CORS_ORIGIN_PATTERNS='https://*.itch.zone,https://v6p9d9t4.ssl.hwcdn.net' ./deploy/homelab/deploy.sh
```

From GitHub, set the repository **variable** `CORS_ORIGIN_PATTERNS` to the same value; `deploy.yml` passes it on. Leave it unset to
keep `AllowAll`. `https://v6p9d9t4.ssl.hwcdn.net` is the older host itch used for HTML games; it is listed exactly and not as
`*.hwcdn.net`, because that domain is a CDN shared with other sites. If the browser console on the itch page shows a CORS error, its
message names the origin to add.

By hand, outside the deploy script, the environment variables are
`AppSettings__CorsConfiguration__AllowAll=false`, `AppSettings__CorsConfiguration__AllowedOriginPatterns__0=https://*.itch.zone`,
`AppSettings__CorsConfiguration__AllowedOriginPatterns__1=...`. Keep in mind that the local setup (site on `localhost:5143`, manager on
`localhost:60510`) is cross-origin too: with `AllowAll=false` there, list `http://localhost:5143`.

## The pipeline

`.github/workflows/itch.yml`, on a pushed tag `v*` (the same tags that deploy the home lab) and by hand (Actions > itch.io > Run
workflow). It checks out, sets up Node 22 (as CI and the site's Dockerfile), runs `npm ci` and `npm run build:itch`, fails if
`dist/index.html` has a root-relative path, downloads butler from itch's own server (`broth.itch.zone`, the latest build: itch publishes
no checksums to pin one against) and runs

```
butler push src/Application/Application.Ui/dist <ITCH_TARGET>:html5 --userversion <tag without the v>
```

A manual run on a branch uploads with the version `dev-<commit>`. The job has `contents: read` only; the key is given to the upload step
alone and GitHub masks it in the log. Only `actions/checkout` and `actions/setup-node` (GitHub's own) are used.

**Until itch.io is set up** the run ends green with the notice *itch.io is not configured: set ...* and uploads nothing, so the
workflow can be merged first.

### What to create in the repository (Settings > Secrets and variables > Actions)

| Kind | Name | Value |
| --- | --- | --- |
| Secret | `BUTLER_API_KEY` | An API key from itch.io: Settings > API keys > Generate new API key (or `butler login` locally and use the key it saves). |
| Variable (a secret of the same name is taken too) | `ITCH_TARGET` | `<itch user>/<project slug>`, for example `andradev-io/vue-jsnake`. |
| Variable | `ITCH_MANAGER_URL` | Optional. Default `https://snake.web.games.andradev.io/api`. Must be absolute https. |
| Variable | `ITCH_PUBLIC_SITE_URL` | Optional. Default `https://snake.web.games.andradev.io`. Where invite links point. |
| Variable | `CORS_ORIGIN_PATTERNS` | Optional, for the deploy (see above). Unset keeps `AllowAll`. |

## First upload and test

1. On itch.io: *Create new project* with the values in [Page](#page) below, **Visibility: Draft**, and save without a file.
2. Set the secret and `ITCH_TARGET`, then Actions > itch.io > Run workflow (on `main`). butler creates the `html5` channel.
3. Back on the project's edit page, the upload shows up: tick **This file will be played in the browser**, set the embed options
   below, save. A draft is visible only to you, from the project page.
4. Test on the draft page: the home page loads with its pixel font and icons, *Play now* enters a room, an *Account* sign in with
   name and phrase works, a private room can be created and its invite link opens the public site, the camera control either works or
   shows its usual message. The browser console should show no CORS or 404 errors.
5. For screenshots, use open rooms (not a private room filled with `BOT_` players: those names must not appear on the page).
6. When it plays well: Visibility **Public**. From then on every release tag uploads a new version.

To check a build without uploading: `npm run build:itch` and serve `dist` from any sub-folder with a plain static server (no rewrites),
then open `http://localhost:<port>/<folder>/index.html`.

## What does not work inside itch's frame

- **Sign in with a social account** and linking one: hidden. Name and phrase work; an account made on the site signs in on itch too.
  The browser keeps the device token per site, so a player already signed in on the site signs in once more on itch.
- **Links into a room**: the itch page always opens on the home page. Invite links point at the public site; codes work everywhere.
- **Copying the invite link** may be refused by the frame (no clipboard permission); the code stays on screen to read out.
- **Camera control** needs the frame to be allowed the camera. When the browser has no camera API or the player (or the frame)
  refuses it, the game shows its usual camera message and the other controls keep working.
- **`?perf`** and other address flags: the itch address is itch's.
- **Installing as an app** (the web manifest): not from inside a frame.

## Page

Ready to paste into itch.io *Create a new project*.

| Field | Value |
| --- | --- |
| Title | `Vue.JSnake` |
| Project URL | `vue-jsnake` |
| Short description or tagline | `Multiplayer pixel-art snake: eat, grow, shoot. Steer with keys, mouse, touch, a controller, or just your face.` |
| Classification | Games |
| Kind of project | HTML |
| Release status | In development |
| Pricing | No payments |
| Genre | Action |
| Tags (10) | `snake`, `multiplayer`, `pixel-art`, `io-game`, `pvp`, `arcade`, `accessibility`, `eye-tracking`, `face-tracking`, `online` |
| Made with | Vue.js, Vite, ASP.NET Core (SignalR), MediaPipe |
| Average session | A few minutes |
| Languages | English, Portuguese (Brazil) |
| Inputs | Keyboard, Mouse, Gamepad, Touchscreen, Webcam (face and eye control) |
| Accessibility | Hands-free play with the head and face or the eyes through the webcam (say it in the description; none of itch's fixed checkboxes fits it exactly) |
| Multiplayer | Server-based networked multiplayer |
| Player count | Up to 30 per room |
| Embed options | Viewport 1280 x 720, Fullscreen button on, Mobile friendly on, Orientation: Landscape |

### Description

```markdown
**Vue.JSnake** is a real-time multiplayer snake in pixel art, right in your browser. Rooms are always alive: jump in, eat, grow, and
outplay up to 30 snakes at once.

**Your mass is your ammo.** Eating makes you longer, then wider and tougher. Boosting and shooting spend that mass, so every shot is a
choice. Hit another snake's body with your head and you are out, and everything you ate spills onto the floor for the others.

**Your mass is your life.** A shot takes a share of it, and that share spills onto the floor where it hit. A head shot takes about
three times what a body shot does, and a bigger shooter takes more. Run out of mass and you are out; eating is getting life back. A
shot stops at the first part of a snake it touches, so a long body shields the head.

**Every round is different.** Pick up perks as you grow (double shot, shield, magnet, armor and more), and survive lightning storms,
meteors, a shrinking safe zone, a turret boss, a vault in the open that everyone shoots at (the last shot takes the prize, every hit
earns a share of the loot), and bounties on marked snakes.

**Play your way, even hands-free.** Face and eye control run entirely in your browser through the webcam: turn your head or look where
you want to go. The camera images never leave your device.

Create a private room for friends, choose its rules, and share the code. With a free account you keep stats, levels, 88 achievements,
and coins for skins, glows, eyes, trails and backgrounds. Cosmetics only, never power.

| Action | Keyboard / mouse | Controller | Touch | Head and face | Eyes |
| --- | --- | --- | --- | --- | --- |
| Steer | Arrows / WASD, or mouse aim | Left stick | Drag | Turn your head | Look there |
| Shoot | Space / left click | A | SHOOT | Open your mouth | Long blink |
| Boost | Hold Shift / right click | B | BOOST | Raise your eyebrows | Look far to the side |
| Perk power | E / Q | X / Y | POWER | | |

Open source, in English and Portuguese.
```

### Images to provide

- **Cover image**, 630 x 500 (PNG or JPG): a big snake in the middle of a busy room, the title in the pixel font.
- **Screenshots**, 3 to 5, 1280 x 720 or larger: a crowded fight with shots in the air; a world event (lightning or the shrinking zone);
  the face control with its camera preview; the shop with skins; the private room dialog with its rules.
- Optional: a short GIF or a video link for the page, and a background image for the page theme.

## Pictures of the page

All in `docs/itch/`, in the site's own look (colours and the faint grid of `styles.scss`, the title of `SnakeLogo.vue`):

- `cover.png` (630 x 500, saved at twice that) from `cover.html`: goes in "Cover image".
- `banner.png` (960 x 260, saved at twice that) from `banner.html`: goes in "Edit theme", "Banner", and takes the place of the title in plain text.
- `background-tile.png` (24 x 24): one square of the site's grid, for "Edit theme", "Background", repeated.
- `shot-*.png`: screenshots.

The two HTML pages share `art.js` (the pixel snakes) and take the logo's icons from the UI's packages, so run `npm install` in
`src/Application/Application.Ui` first. To make a picture again, with Chrome:

```
chrome --headless=new --hide-scrollbars --force-device-scale-factor=2 --window-size=630,500 --virtual-time-budget=10000 --screenshot=cover.png file:///<repo>/docs/itch/cover.html
```

## Theme of the page

Set in "Edit theme" on the page: BG `#0b0d17`, BG 2 `#161a2b`, text `#e6e9f5`, links `#4ade80`, buttons `#22a45a`, font JetBrains Mono,
header font Press Start 2P (through "Select Google Font..."), screenshots in the sidebar. The banner is the first image of the
description, so the description of `docs/itch-page.html` goes below it.
