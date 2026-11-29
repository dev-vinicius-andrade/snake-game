# Desktop version: is it worth it, and how

Investigation of 2026-11-29. No product code was changed and no dependency was added. Facts marked **[checked]** were tried
against the live site or in a throwaway shell outside the repository; **[docs]** come from current documentation (links at the
end); **[code]** were read in this repository. What could not be confirmed is said so.

## Short answer

**A real desktop application (Tauri or Electron installer) is not worth it today.** It gives players almost nothing the web
site does not already give, and it costs a second release pipeline, code signing, and a rework of the social sign-in.

What is worth doing, in this order:

1. **Polish the installable web app (PWA)** the site already almost is, and add a full screen button. About one day. Every
   player gets it, on every system, with no installer, no signing and no second build.
2. **Optional, for discoverability: list that PWA in the Microsoft Store.** Free account, Microsoft signs the package, updates
   are the site itself. About two days, mostly listing work.
3. **Only if the Steam audience is wanted:** a thin Electron shell that loads the live site, published on Steam. About one to
   two weeks plus USD 100 and three to four weeks of calendar time. This is the only case where a native shell earns its keep,
   and the reason is the store, not the technology.

## What a desktop build would and would not give

| Hoped for | Reality |
| --- | --- |
| Performance | No gain on Windows. Tauri uses WebView2, the same Chromium engine as Edge; Electron ships Chromium, the same as Chrome [docs]. On macOS Tauri uses the Safari engine, which may be slower for this canvas, not faster. The frame cost is the game's own drawing and the 30 Hz snapshots, not the browser frame around it. |
| Full screen | The web can already do it (`document.fullscreenEnabled` is true in every shell tried [checked]). The client simply has no full screen control yet [code]: one button fixes this on the web for everybody. |
| Offline start | Not possible and not wanted: the game is online-only. A shell would only start a window faster to then show "cannot connect". |
| Controller support | Already in the web client (`src/composables/useGamepadControls.ts`, the Gamepad API) [code]. WebView2 and Electron expose the same API [checked]. On macOS and Linux webviews it is worse than in a browser (open WebKit bugs) [docs]. |
| Own window, icon on the taskbar and Start menu | An installed PWA gives exactly this [docs]. |
| Discoverability | The one real gain, and it comes from a **store listing**, not from being native. Microsoft Store takes the PWA as it is. Steam needs an executable. |

What it would cost to keep, for a native shell with its own installer:

- A second build and release job (Windows runner, plus macOS if wanted). The repository is public, so GitHub's Windows and
  macOS runners are free [docs]; the cost is the upkeep, not the minutes.
- Code signing every release, and a certificate to renew about every 15 months (maximum validity is 460 days since
  2026-03-01) [docs].
- An update channel with its own signing key. Losing that key means installed copies can never update again (Tauri) [docs].
- Support for a new class of problems: SmartScreen and antivirus warnings, a missing or old webview, camera permission
  dialogs that differ per system, players on an old shell version.
- Two ways to sign in to keep working (browser redirect and desktop return).

## The options compared

| | PWA from the browser | PWA in Microsoft Store | Tauri 2 shell | Electron shell | Steam (Electron inside) | itch.io |
| --- | --- | --- | --- | --- | --- | --- |
| What it is | The site, installed by Chrome or Edge into its own window | The same site, packaged by PWABuilder as MSIX | Small Rust program around the system webview | Program with its own Chromium | The Electron shell delivered by Steam | A page with a link or web build, or the installer as a download |
| Client changes | None required. Nice: manifest MIME type, `id`, full screen button | Same as PWA | Thin (loads the live URL): none. Bundled files: manager URL, invite links, social sign-in, see below | Same as Tauri | Same, plus Steam sign-in inside the client | None for a link; a bundled web build needs the absolute manager URL |
| Server changes | None | None | Thin: none. Bundled: sign-in return address | Same as Tauri | Steam ticket sign-in (new endpoint) if done properly | None |
| Download size | 0 | Small (the site is loaded from the network) | **1.36 MiB installer measured** [checked]; WebView2 must exist (it does on Windows 11) | About 80 to 100 MB download [docs]; the runtime alone is **358 MB unpacked** [checked] | Same as Electron | Same as what is uploaded |
| Updates | The site deploy is the update | The site deploy; the package itself rarely changes | Thin: site deploy, shell rarely. Bundled: updater plugin, signed with its own key | Thin: site deploy. Bundled: electron-updater (NSIS) | Steam delivers updates | itch app and `butler`, or manual |
| Signing, Windows | Not needed | Microsoft signs it for free | Needed, or SmartScreen warns on each new version and Smart App Control blocks it | Same | Not required by Steam | Not required, but warnings apply to a downloaded installer |
| Signing, macOS | Not needed (Safari "Add to Dock" or Chrome) | Not applicable | Apple Developer Program, USD 99 a year, and notarization | Same | Same in practice | Same |
| Money | 0 | 0 (individual account is free now) | Certificate: about EUR 49 (Certum open source) to USD 130+ a year | Same | USD 100 once per game, not recovered by a free game | 0 |
| Camera (face control) | As in the browser | As in the browser | Windows: works like Edge. macOS: extra plist and entitlement. **Linux: unreliable** | Works; the shell must answer the permission request itself | Same as Electron | As uploaded |
| Social sign-in | Works unchanged | Works unchanged | Thin: works inside the webview except Google, which forbids it. Bundled: must be reworked | Same | Steam's own sign-in expected | As uploaded |
| Discoverability | None | Store search, Windows search | None by itself | None by itself | The largest PC game store | Indie audience, small |
| Effort to ship | About 1 day | About 2 days | Thin: 3 to 5 days. Bundled: 2 to 3 weeks | Thin: 3 to 5 days. Bundled: 2 to 3 weeks | 1 to 2 weeks, plus 3 to 4 weeks of waiting periods | Half a day |
| Upkeep | None | Almost none | Real | Real | Moderate | Small |

Also looked at and set aside:

- **Wails** (Go), **Neutralinojs**, **Electrobun**, **NW.js**: the same two ideas (system webview or bundled Chromium) with
  smaller communities. No advantage over Tauri or Electron for a project that has no native code to share.
- **Chrome Isolated Web Apps**: still ChromeOS only [docs].
- **Mac App Store**: guideline 4.2 rejects apps that are "a repackaged website", and sandboxing is mandatory [docs]. Not a fit.
- **Epic Games Store**: USD 100 per game and store requirements similar to Steam's, with a much smaller free-game audience.
- **Web game portals (CrazyGames, Poki)**: a discoverability route with no desktop build at all, but they forbid external
  sign-in and want their own SDK; Poki asks for web exclusivity [docs]. Worth a separate look, not part of "desktop".
- **Discord Activities**: the game inside Discord as an embedded web app. Also a discoverability route rather than a desktop
  build; requirements not confirmed.

## Two ways to build a shell, and why it matters

Everything below depends on one choice.

**Thin shell: the window loads `https://snake.web.games.andradev.io`.** The page has the same origin as in a browser, so
the relative manager URL (`/api`), history-mode routing, the sign-in cookie and the invite links all behave exactly as they
do today. A site deploy updates every installed copy. The shell changes only when the shell itself changes. Checked in both
frameworks: the live site loads in an Electron 45 window and in a Tauri 2.13 window [checked]; in Electron the page reached
the manager API, opened the manager hub over a websocket and reached the game hub [checked].

**Bundled shell: the built `dist` ships inside the installer.** The page then has a different origin, and several things
in the client assume the site's origin.

### What changes in `src/Application/Application.Ui` for a bundled shell

| Area | Today [code] | With bundled files |
| --- | --- | --- |
| Manager URL | The production image is built with `VITE_MANAGER_URL=/api` (relative, `Dockerfile`), resolved in `src/config/env.ts` | A second build with `VITE_MANAGER_URL=https://snake.web.games.andradev.io/api`. `resolveManagerUrl` already accepts an absolute address. |
| Game server URL | Sent by the manager as an absolute address (`ServerConfiguration__Domain`, scheme and port set by `deploy.sh`) | Nothing to change. |
| Routing | `createWebHistory` in `src/router/index.ts`; nginx answers every path with `index.html` | Tauri's file handler falls back to `index.html` (seen in its source, not in its documentation; not tried). Electron needs its own `protocol.handle` with that fallback; `file://` is the wrong base. A custom scheme registered as standard and secure gave a secure context, `localStorage` and `getUserMedia` [checked]. |
| Invite links | `InviteBadge.vue` builds the link from `window.location.origin` | Would produce `http://tauri.localhost/join/ABC234`, useless to a friend. Needs a configured public site address. |
| Device token | `localStorage`, per origin (`useAccount.ts`) | Works [checked], but it is a separate store: the origin is `http://tauri.localhost` on Windows and `tauri://localhost` on macOS and Linux [docs], or `app://…` in Electron. A player signed in on the web is not signed in to the app and uses the recovery phrase or the provider once. Changing the scheme later wipes stored data [docs]. |
| Social sign-in | A plain link to `/accounts/oauth/{provider}/start`; the manager sets a `SameSite=Lax` state cookie, and after the provider it redirects to `{PublicUiUrl}/account/oauth?ticket=…` (`OAuthController.Back`, address from settings only) | Breaks. The redirect lands on the **web site**, not in the app's bundled page, so the ticket is exchanged by the wrong origin and the app stays signed out. Fix: open the system browser, and have the manager return to the app (see "Server"). |
| Linking a provider | `POST /accounts/oauth/{provider}/link` with credentials sets the state cookie, then `window.location.assign` (`AccountSettings.vue`) | Breaks twice: a `Lax` cookie is not accepted from a cross-site call, and the system browser would not hold it anyway. Needs a link start that does not depend on a cookie set by the page. |
| Camera | `getUserMedia` in `mediapipeGazeSource.ts`; MediaPipe wasm and the face model come from jsDelivr and Google storage unless overridden | Windows (WebView2): available [checked]; the decision is saved in the webview profile by default [docs]. Whether Tauri shows the prompt was not tried with a real camera. macOS: `NSCameraUsageDescription` in `Info.plist` and the camera entitlement; a double prompt is reported [docs]. Linux (WebKitGTK): `getUserMedia` is denied without extra work and custom builds are reported as needed [docs]. Electron: approves every permission unless the shell sets a handler; macOS also needs `askForMediaAccess` [docs]. The module worker the face model runs in works [checked]. |
| Sound | Web Audio, started on a user gesture (`soundEngine.ts`) | Works the same [checked that `AudioContext` exists]. Electron can lift the gesture rule; not needed. |
| Full screen | No full screen code in the client | Add `requestFullscreen` to the web client (benefits the web too), or bind F11 in the shell to the window's own full screen. |
| Window resize and canvas | `GameStage.vue` sizes the canvas with `useElementSize` | Nothing to change; a resizable window is the same as a resized browser. Set a sensible minimum window size in the shell. |
| Fonts and model files | Google Fonts, jsDelivr and Google storage at run time | Fine while online. Could be bundled to drop third-party requests (`VITE_FACE_LANDMARKER_MODEL_URL`, `VITE_MEDIAPIPE_WASM_URL` exist for that). |
| Admin area | Uses `sessionStorage` | Works; consider leaving the admin routes out of a store build. |

A thin shell needs none of the rows above.

### Social sign-in inside a webview

Even in a thin shell, where the redirect flow works technically, there are two limits:

- **Google forbids** sending its sign-in to an embedded webview the application controls, and answers
  `disallowed_useragent`; desktop applications must open the system browser and use a loopback address [docs]. Google is not
  switched on in production today (the live `/accounts/oauth/providers` lists GitHub, Discord and Steam [checked]), so this
  bites only if Google is added.
- Players are asked for their GitHub, Discord or Steam password in a window with no address bar, without the sessions and
  password manager of their browser. It works but it is poor practice, and RFC 8252 says native applications must use the
  system browser [docs].

The correct flow for any shell: the application opens the system browser at the manager's start address, the browser does
the whole provider round trip (the state cookie lives and is checked in that browser, as today), and the manager's final
redirect goes to the application: either `http://127.0.0.1:<port>/` on a small listener the shell opens, or a custom scheme
such as `snake://oauth?ticket=…` (Tauri deep-link plus single-instance plugins; Electron `setAsDefaultProtocolClient`). The
application then trades the ticket at `POST /accounts/oauth/exchange` exactly as the site does. GitHub documents loopback
redirects; Discord and Steam were not confirmed [docs].

## Does the server need to change

**For a different origin: no.** Both the manager and the game server register the allow-all CORS policy
(`AddAllowAllCorsPolicy` in each `Program.cs`: any origin, any header, credentials allowed) [code]. Checked against
production:

- Preflight and calls with `Origin: http://tauri.localhost`, `tauri://localhost` and `app://snake` are answered with that
  origin allowed [checked with curl].
- From a real Tauri window on `http://tauri.localhost` and a real Electron window on `app://snake`: the providers list
  returned 200, the manager hub negotiated and its websocket handshake completed, and the game hub negotiated [checked].
  No room was joined and nothing was written.

Websockets do not go through CORS, and the hubs do not check `Origin`, so nothing blocks a shell.

**For social sign-in from a bundled shell: yes, a small change.** `OAuthController.Back` always redirects to
`OAuth:PublicUiUrl`. A desktop return needs a second, fixed return target chosen at `start` (for example `?client=desktop`,
kept with the state) from an allow list in settings, never taken from the request as a free address. Linking needs a start
that carries a one-time value instead of a cookie set by a cross-site call. Estimated two to three days with tests.

**For Steam done properly: a new sign-in path.** Inside a Steam-launched client Valve recommends a session ticket
(`GetAuthTicketForWebApi`) verified by the server with `AuthenticateUserTicket` [docs], not the OpenID web redirect.

Not required, but worth knowing: "any origin, with credentials" is as open as CORS gets. It is tolerable because the device
token travels in an `Authorization` header from `localStorage`, not in a cookie, and the only cookie is the short-lived
sign-in state. If the policy is ever tightened to a list, the shell's origin has to be on it.

## Installers, updates, signing and stores

### Size

- Tauri: the NSIS installer of the throwaway shell is **1.36 MiB**, the program 4.3 MB [checked], because the webview is the
  system's. Windows 11 has WebView2; for older systems the installer can download it (default) or embed it, at about 127 MB
  for the offline variant [docs]. The site's own `dist` is 4.4 MB [checked].
- Electron: about 80 to 100 MB to download [docs]; the runtime folder is 358 MB unpacked [checked].

### Updates

- Thin shell: the web deploy is the update. Only the shell itself needs an updater, rarely.
- Tauri updater: a static JSON on GitHub Releases is enough; every update must be signed with the updater's own key and the
  check cannot be turned off; works with NSIS, MSI, macOS and AppImage [docs].
- Electron: `electron-updater` with NSIS on Windows; on macOS the application must be signed for updates to work [docs].
- Stores (Microsoft Store, Steam, itch app) deliver updates themselves.

### Code signing on Windows

- Unsigned: SmartScreen shows "Windows protected your PC" and the reputation starts again with each new version. Windows 11
  with Smart App Control blocks unsigned programs with no per-program bypass [docs].
- A certificate does not remove the warning at once any more: Microsoft says EV no longer bypasses SmartScreen, and OV and
  EV both build reputation over weeks and hundreds of installs. Paying for EV is not justified [docs].
- Keys must sit on a hardware token or a cloud signing service; an exportable `.pfx` in a GitHub secret is no longer issued.
  Validity is at most 460 days [docs].
- **Microsoft's Artifact Signing (formerly Trusted Signing, about USD 10 a month) is not open to Brazil**: individuals must
  be in the United States or Canada, and organisations in a list of countries that does not include Brazil [docs].
- What is open to this project (public, MIT): **Certum Open Source Code Signing**, about EUR 49 in the cloud, shown as "Open
  Source Developer, <name>"; **SignPath Foundation**, free for open source with conditions (signing policy page, builds from
  CI, approval per release); or an ordinary OV certificate, about USD 130 a year at SSL.com plus token or cloud fee, more
  elsewhere [docs].

### Code signing on macOS

Apple Developer Program, USD 99 a year, for a Developer ID certificate and notarization. Without it, recent macOS gives no
right-click bypass: the player must open System Settings and allow the application there [docs]. macOS builds can be made on
GitHub's runners, free for this public repository, but cannot be tested without a Mac.

### Distribution

| Channel | Cost | Rules that matter here [docs] |
| --- | --- | --- |
| Direct download (GitHub Releases) | Free; files up to 2 GiB | All the signing above applies. |
| Microsoft Store | Individual account is now free; identity check with a document and a selfie. "Nearly 200 markets"; Brazil is not named on the page | Accepts a PWA packaged by PWABuilder with no code change and **re-signs it with Microsoft's certificate**, so no own certificate and no SmartScreen warning. Games cannot use the "installer by URL" route, so a game goes in as PWA or MSIX anyway. Web apps must be published by the owner of the domain. Needs a privacy policy address (accounts, camera), an IARC age rating, a test account if sign-in is needed, and the server up during review. |
| Steam | USD 100 per game, returned only after USD 1,000 of revenue, so never for a free game | Identity, bank and tax paperwork; 21 days between paying and release; the store page must be up as "coming soon" for two weeks; review takes days. No advertising-funded products. Third-party accounts must be declared. Any purchase must use the Steam Wallet. No written rule against a webview game was found. Steam Deck "Verified" asks for full controller support and readable text at 1280x800. |
| itch.io | Free; revenue share is the creator's choice | Web build as a zip (up to 1,000 files, 500 MB) that may call an HTTPS server elsewhere, or downloadable builds updated with `butler`. No signing rule, so system warnings still apply to downloads. |

## Recommendation and steps

### Step 1: the installable web app, properly (about 1 day)

State today [checked]: the site serves `manifest.webmanifest` with a name, `start_url`, `display: standalone` and 192 and
512 pixel icons, which is what Chrome and Edge ask for [docs]. There is no service worker (`/sw.js` answers with
`index.html`), and nginx serves the manifest as `application/octet-stream`. Whether Chrome on desktop still wants a service
worker before it *offers* installation by itself could not be confirmed; installing from the browser menu does not need one
[docs].

1. Serve the manifest as `application/manifest+json` (one `types` line in `nginx.conf`).
2. Add `id`, `description`, `scope`, a maskable icon and two screenshots to the manifest; PWABuilder and the Store ask for
   them.
3. Add a full screen toggle to the game view (`requestFullscreen` on the stage) with F11 or a key hint. This is the feature
   players most associate with "desktop".
4. Fix the page title (`VueJsSnake` in `index.html`): it becomes the window title of the installed app.
5. Try the installed app in Edge and Chrome on Windows: join, sound, controller, camera permission, invite link, social
   sign-in. Add a short "Install" hint on the home page (the `beforeinstallprompt` event where the browser fires it).
6. Decide on a service worker only if step 5 shows the install offer is missing. If added, it must not cache `index.html`
   or the API: a stale shell on an online-only game is worse than none.

### Step 2, optional: Microsoft Store (about 2 days, then review)

1. Open the individual developer account at `storedeveloper.microsoft.com` and confirm Brazil is accepted.
2. Reserve the name, run PWABuilder on the live address, upload the package.
3. Listing: screenshots, description in English and Portuguese, age rating questionnaire, the privacy policy address (the
   `/legal` page, which must cover accounts and the camera), a test account for the reviewers.
4. Nothing to add to `.github/workflows`: the package points at the site and only needs a new upload when the manifest or
   the icons change.

### Step 3, only on a decision to go to Steam (1 to 2 weeks of work)

Electron rather than Tauri for this one: the Steam overlay draws over Chromium with known launch flags, WebView2 has open
overlay problems, and the size does not matter on Steam [docs, community sources]. A thin shell that loads the live site;
Steamworks sign-in through a new manager endpoint; Steam delivers updates, so no updater and no certificate are strictly
needed. One new workflow that builds the shell on a Windows runner and uploads it with `steamcmd`. Budget USD 100 and about
a month of calendar time for the paperwork and waiting periods.

### Not recommended

A Tauri or Electron installer offered for direct download. It carries all the costs (signing with the limited choices open
from Brazil, reputation warnings, an updater, the sign-in rework if bundled) and none of the store reach, for a window that
the PWA gives for free.

## Risks

- **Store review of a web game.** Microsoft's policy asks that the value be clear on first run and that web apps come from
  the domain owner; a rejection costs only time. Steam has no written rule against it, which is not the same as approval.
- **Bots presented as players.** A store listing brings reviewers and written rules about describing the product honestly.
  Check the listing text against what the rooms actually contain.
- **The home lab is the server.** A store listing makes an outage visible in reviews and ratings, and store review needs the
  server up at an unknown hour.
- **Camera in a store build.** A privacy policy that names the camera is required, and the face control should be tried in
  the packaged app, not assumed.
- **Thin shell and offline.** A window with a connection error is the first thing a player without network sees; the shell
  or the page needs a clear message and a retry.
- **Lock-in to keys.** A Tauri updater key or a signing token that is lost strands installed copies.

## Open questions for the owner

1. What is the goal: a nicer way to launch the game for people who already play, or new players? The first is the PWA; only
   the second justifies a store.
2. Is the Microsoft Store individual account available from Brazil? (To be checked at sign-up; the page does not list
   countries.)
3. Is Steam worth USD 100, a tax interview and a Steam-specific sign-in for a free game with no purchases?
4. Is macOS wanted at all? Nothing here was tried on a Mac, and a signed macOS build costs USD 99 a year.
5. Will Google sign-in be switched on? If yes, any shell must use the system browser for it.
6. Should the admin area be reachable from a store build?
7. Is a privacy policy that covers accounts and the camera already published at `/legal`, in the form a store accepts?

## What was checked and how

Throwaway projects in a temporary folder outside the repository; nothing was installed into the project.

| Claim | How |
| --- | --- |
| CORS answers any origin, with credentials | `curl` preflight and calls to the live manager with `Origin` set to `http://tauri.localhost`, `tauri://localhost`, `app://snake` |
| A bundled page reaches production | Tauri 2.13 (WebView2) page on `http://tauri.localhost` and Electron 45.5 (Chromium 156) page on `app://snake`: providers list 200, manager hub negotiate 200 and websocket handshake, game hub negotiate 200 |
| The live site runs in a shell window | Electron: page loaded, home screen text read, same calls from the site's own origin. Tauri: the window navigated to the live address and finished loading; calls from that page back to the Rust side did not arrive in the proof and were not pursued (a thin shell does not need them) |
| APIs present in the shells | `localStorage`, `getUserMedia`, `getGamepads`, `fullscreenEnabled`, `AudioContext`, module workers, secure context: all present in both, for both origins |
| Tauri installer size | Built: 1.36 MiB NSIS installer, 4.3 MB program (release profile tuned for size) |
| Electron size | `node_modules/electron/dist` is 358 MB unpacked; the download figure is from the documentation |
| PWA state of the live site | Manifest fetched (content type `application/octet-stream`); `/sw.js` returns the page, so there is no service worker |
| Live sign-in providers | `GET /api/accounts/oauth/providers`: GitHub, Discord, Steam |

Not tried: a real camera stream in any shell, a controller, the Steam overlay, any macOS or Linux build, a full social
sign-in inside a shell, installing the PWA, any store submission.

## Sources

- Tauri: <https://v2.tauri.app/reference/webview-versions/>, <https://v2.tauri.app/reference/config/>,
  <https://v2.tauri.app/distribute/windows-installer/>, <https://v2.tauri.app/plugin/updater/>,
  <https://v2.tauri.app/plugin/deep-linking/>, <https://v2.tauri.app/security/capabilities/>,
  <https://v2.tauri.app/distribute/sign/windows/>, <https://v2.tauri.app/distribute/sign/macos/>,
  <https://v2.tauri.app/distribute/pipelines/github/>
- Electron: <https://releases.electronjs.org/schedule>, <https://www.electronjs.org/docs/latest/why-electron>,
  <https://www.electronjs.org/docs/latest/tutorial/security>, <https://www.electronjs.org/docs/latest/api/protocol>,
  <https://www.electronjs.org/docs/latest/api/auto-updater>, <https://www.electron.build/docs/features/auto-update/>,
  <https://www.electronjs.org/docs/latest/tutorial/code-signing>
- Sign-in: <https://developers.google.com/identity/protocols/oauth2/policies>,
  <https://developers.google.com/identity/protocols/oauth2/native-app>, <https://www.rfc-editor.org/rfc/rfc8252>,
  <https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps>,
  <https://partner.steamgames.com/doc/features/auth>
- PWA: <https://web.dev/articles/install-criteria>, <https://web.dev/learn/pwa/installation>,
  <https://developer.mozilla.org/en-US/docs/Web/Progressive_web_apps/Guides/Making_PWAs_installable>,
  <https://learn.microsoft.com/en-us/microsoft-edge/progressive-web-apps/how-to/microsoft-store>,
  <https://support.apple.com/en-us/104996>
- Windows signing: <https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation>,
  <https://support.microsoft.com/en-us/topic/what-is-smart-app-control-285ea03d-fa88-4d56-882e-6698afdb7003>,
  <https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart>,
  <https://cabforum.org/2025/11/17/ballot-csc-31-maximum-validity-reduction>,
  <https://shop.certum.eu/open-source-code-signing-on-simplysign.html>, <https://signpath.org/terms>,
  <https://www.ssl.com/certificates/code-signing/buy/>
- Microsoft Store: <https://learn.microsoft.com/en-us/windows/apps/publish/whats-new-individual-developer>,
  <https://learn.microsoft.com/en-us/windows/apps/publish/store-policies>,
  <https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements>
- Steam: <https://partner.steamgames.com/doc/gettingstarted/appfee>, <https://partner.steamgames.com/doc/gettingstarted/onboarding>,
  <https://partner.steamgames.com/doc/store/releasing>, <https://partner.steamgames.com/doc/store/freetoplay>,
  <https://partner.steamgames.com/doc/steamdeck/compat>
- itch.io: <https://itch.io/docs/creators/html5>, <https://itch.io/docs/butler/>
- Apple: <https://developer.apple.com/developer-id/>, <https://developer.apple.com/news/?id=saqachfa>,
  <https://developer.apple.com/app-store/review/guidelines/>
- GitHub: <https://docs.github.com/en/billing/concepts/product-billing/github-actions>,
  <https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases>
