# A mobile app for Android and iOS: Capacitor, React Native or PWA

Investigation of 2026-11-29. No product code was changed and nothing was added to the project. Every claim says where it comes from:
**[code]** read in this repository, **[live]** checked against the running site, **[proof]** checked with a throwaway project outside the
repository, **[doc]** current official documentation (links at the end), **[memory]** general knowledge that was *not* checked and must be
tested on a device before it is relied on. Nothing here was run on a phone: there was no device, no Android SDK and no Mac in this session.

## Short answer

Yes, it can ship as an app, and **Capacitor is the way**: it wraps the Vue client that already exists, so there is still one client to
maintain. React Native means writing a second client (about 60 Vue components, the canvas renderer, the sound and the face control) and then
building every new feature twice, for no gain that a player would see. A PWA is nearly free (the site is already installable) but it is not
in the stores and is weak on iOS.

Recommended order:

1. **Fix the web client on phones first** (it helps the site, the PWA and the app alike): the iPhone ping that climbs, keeping the screen
   awake, what happens when the app comes back from the background, safe areas in the game screen.
2. **Build what both stores demand whatever the technology**: deleting an account from inside the app, a way to report a player name.
3. **Capacitor app, Android first** (no Mac needed, 25 USD once), then iOS (needs a Mac or a cloud Mac, 99 USD a year, and a decision about
   social sign-in).

Rough effort for one developer: about 3 weeks of work for Android in the store, 1 to 2 more for iOS, spread over 5 to 8 calendar weeks
because Google makes a new personal account run a 14 day closed test with 12 testers before it may publish.

## The three paths side by side

| | PWA (installable site) | Capacitor 8 (wrap the Vue client) | React Native 0.88 / Expo 58 (new client) |
| --- | --- | --- | --- |
| What it is | The site, added to the home screen | The same built site, inside a native shell with a WebView | A second client, native views, drawn with Skia |
| Code reused | All of it | All of it, plus a thin platform layer | `src/game` (about 1 650 lines), the pure parts of `src/render` and `src/input`, the texts. Not the 63 `.vue` files, not the canvas drawing, not the sound, not the camera pipeline |
| Work to first release | Days (it is installable today; polish only) | About 3 weeks Android, plus 1 to 2 for iOS | 3 to 5 months to reach what the site does today, without the admin page; face control about 1 month more |
| Work after that | None extra | Small: a store release when the bundled client must change, the yearly store requirements | Every feature built twice, for ever |
| In Google Play | Only as a Trusted Web Activity (Bubblewrap), which is still a Play listing with all Play rules | Yes | Yes |
| In the App Store | No | Yes; must be more than "a repackaged website" (guideline 4.2) | Yes |
| iOS install | By hand: Share, Add to Home Screen. No prompt | Store | Store |
| Drawing speed | The phone's browser engine | The same engine as the phone's browser (WKWebView, Android System WebView). Expect the same speed, not more | Native Skia; could be faster, at the cost of rewriting the renderer |
| Face control (camera) | Works as on the site | Should work: Capacitor grants the WebView's camera request on both systems. Needs a device test | Rewrite: MediaPipe has no official React Native binding |
| Screen awake | Web Wake Lock API (in home screen apps on iOS only from 18.4) | Plugin `@capacitor-community/keep-awake` | Library |
| Push notifications | Android yes; iOS only once added to the home screen (16.4+) | Plugin; FCM on Android, APNs on iOS, plus a sender in the manager | Library; same server work |
| Sign in with GitHub, Discord, Steam | Works (same origin) | Needs a small change in the manager: return to the app, see below | Same change |
| Mac needed for iOS | No | Yes, or a cloud Mac in CI | Expo's cloud builds iOS without a Mac (free plan: 15 iOS builds a month) |
| Costs | None | Apple 99 USD a year, Google 25 USD once | The same |
| Main risk | iOS limits; no store presence | Store review of a wrapped site; client in the store lags behind the server | Cost; two clients drift apart |

## What the code looks like today (the facts the rest builds on)

- The client is plain web: Vue 3, Vuetify, Vite 4, a Canvas 2D renderer, Web Audio, `@microsoft/signalr` 7, MediaPipe Face Landmarker in a
  module worker. **[code]** `src/Application/Application.Ui/package.json`, `vite.config.ts`
- In production one host serves everything, so the browser never needs CORS: `/` the site, `/api/` the manager, `/game` the game server hub.
  The site is built with `VITE_MANAGER_URL=/api`, a relative address. **[code]** `nginx.conf`, `Dockerfile`
- CORS is nevertheless open: both servers call `AddAllowAllCorsPolicy()` (any origin, with credentials) whatever the settings say.
  **[code]** `Application.Manager.Api/Program.cs:34`, `Application.Game.Server/Program.cs:35`, `Library.Commons.Api/Extensions/DependencyInjection.cs:14`
- A preflight from `capacitor://localhost` and from `https://localhost` to `/api/join`, to `/api/accounts/oauth/providers` and to
  `/game/negotiate` is answered with `access-control-allow-origin` set to that origin and `access-control-allow-credentials: true`.
  **[live]** read-only requests with `curl`, 2026-11-29
- The device token is kept in `localStorage`; the place is already injectable. **[code]** `useAccount.ts:133`, `useManagerJoin.ts:24`
- Social sign-in is a browser redirect: the state lives in an `HttpOnly` cookie, and the manager sends the browser back to
  `{PublicUiUrl}/account/oauth?ticket=...`, an address taken from the settings. **[code]** `OAuthController.cs:112`, `docs/ACCOUNTS.md`
- Live providers today: GitHub, Discord, Steam (no Google). **[live]** `GET /api/accounts/oauth/providers`
- There is **no way to delete an account**: no `DELETE` in `AccountsController`, and the site points to GitHub issues for deletion requests.
  **[code]** `AccountsController.cs`, `src/config/links.ts`
- The game does **not** keep the screen awake and does **not** react to the page being hidden or shown again (only the face detection and
  the polling pause). **[code]** search for `wakeLock`, `visibilitychange`, `pagehide` in `src`
- `viewport-fit=cover` is set, but `env(safe-area-inset-*)` is used only on the home and about pages, not in the game screen.
  **[code]** `index.html`, `views/Home.vue:94`, `views/about/index.vue:85`
- The invite link is built from `window.location.origin`. **[code]** `components/rooms/InviteBadge.vue:13`
- Three things are fetched from other hosts at run time: the pixel font (Google Fonts), the MediaPipe wasm (jsDelivr) and the face model
  (Google storage). The last two already have build variables to self host them. **[code]** `index.html`, `src/config/env.ts`
- There is a web manifest (`display: standalone`, icons) and no service worker. **[code]** `public/manifest.webmanifest`
- `/.well-known/assetlinks.json` and `/.well-known/apple-app-site-association` answer `200 text/html`: the single page fallback, not the
  files. **[live]**
- There is no chat. What players write and others see is their name (and room names, if those are shown to others). **[code]**
- Terms and privacy pages exist (`/terms`, `/privacy`). **[code]** `router/routes/legal`

## Capacitor: wrapping the Vue client

Capacitor 8.6.3 is current (8 came out 2025-12-08; 7 is out of maintenance). It needs Node 22+, Android Studio 2025.2.1+, Xcode 26+;
minimum Android 7 (API 24), minimum iOS 15; it targets API 36, which is what Google Play demands of new apps since 2026-08-31. **[doc]**
**[proof]** `npm view`, and the generated `android/variables.gradle` says `minSdk 24`, `compileSdk 36`, `targetSdk 36`.

**[proof]** A scratch project (`@capacitor/core`, `cli`, `android`, `ios` 8.6.3) took a copy of the existing `dist` folder as it is:
`cap add android` and `cap add ios` both succeed on Windows and copy the site into the native projects (the iOS project can be *generated*
on Windows, not built). The generated Android manifest asks only for `INTERNET`. The template has no native `.so` libraries, so the 16 KB
page size rule of Google Play (updates from 2027-02-01) does not bite unless a plugin brings native code.

### What has to change

| Topic | Today | In the app | Size |
| --- | --- | --- | --- |
| Manager address | `/api`, relative | The page's origin is `capacitor://localhost` (iOS) and `https://localhost` (Android) **[proof: Capacitor source]**, so a build mode for the app with `VITE_MANAGER_URL=https://snake.web.games.andradev.io/api`. The game server address already arrives absolute from the manager (`ServerConfiguration__Scheme` and `__Domain`) **[code]** | Small |
| CORS | Open to any origin | Nothing to do **[live]**. If it is ever tightened, both app origins must be on the list. Do not change the WebView's host or scheme to dodge this: the docs say to keep `localhost` | None |
| SignalR | WebSocket through nginx and the Cloudflare tunnel | Same client library, standard WebSocket in both WebViews; the negotiate request becomes cross origin, which the preflight above allows. Not run on a device | None expected |
| Public links | `window.location.origin` | A configured public site address for the invite link, or it would read `capacitor://localhost/join/ABC234` | Small |
| Invite links open the app | A normal page | App Links (Android) and Universal Links (iOS) for `/join/*`: two real files under `/.well-known/` served as JSON by nginx (today they return the page), an intent filter, the Associated Domains capability, and a listener for `appUrlOpen` that hands the path to the router **[doc]** | Small |
| Device token | `localStorage` | Capacitor's docs call WebView storage transient: the system may reclaim it when the device is short of space. Losing it signs the player out; a social account gets back in through the provider, a phrase account needs its phrase. Keep the token with the Preferences plugin (UserDefaults, SharedPreferences) or in the Keychain and Keystore through a secure storage plugin. The storage is already injectable; it is synchronous today and the plugins are not, so read it once at start **[doc]** | Small |
| Social sign-in | Same-browser redirect, state in a cookie | See the next section | Medium, in the manager |
| Camera for face control | `getUserMedia` | Capacitor answers the WebView's request itself: on Android it asks for the `CAMERA` permission, on iOS it grants the web prompt, so the player sees the system prompt once **[proof: Capacitor source, `BridgeWebChromeClient.onPermissionRequest`, `WebViewDelegationHandler`]**. To add by hand: `CAMERA` in the Android manifest and `NSCameraUsageDescription` in `Info.plist`. Whether the module worker, the wasm and `createImageBitmap` behave under the `capacitor://` scheme is **not known**: first thing to test on a device | Small, with a real risk |
| Model and wasm | Fetched from jsDelivr and Google | Put them in the bundle with the two existing variables (a few MB). The app then works without third parties, and nobody can say it downloads executable code after review (guideline 2.5.2) | Small |
| Font | Google Fonts link | Bundle the font file | Tiny |
| Sound | Web Audio, unlocked on the first touch | Capacitor turns the "needs a gesture" rule off in both WebViews **[proof: Capacitor source]**, and the existing unlock is harmless. To add: resume the audio context when the app comes back to the front. On iOS the ring/silent switch may mute Web Audio **[memory]**: test | Small |
| Safe areas | Only two pages | The game screen (touch stick, buttons, HUD) must keep clear of the notch and the home bar; Android 15+ draws edge to edge, and Capacitor 8 passes the insets to CSS by default **[doc]**. This is a fix for the site as well | Small to medium |
| Orientation | Free | Lock in the native projects or with `@capacitor/screen-orientation`. From Android 16 a lock is ignored on large screens, and the iPad needs `UIRequiresFullScreen`, so the layout must survive both orientations anyway **[doc]** | Small |
| Screen awake | Nothing | `@capacitor-community/keep-awake` 8.0.1 while playing, release in the lobby. (On the site: the Wake Lock API.) | Tiny |
| Background and resume | Nothing | When the app goes to the background the system soon freezes the WebView and the socket dies. SignalR's automatic reconnect tries four times over about 40 seconds and then gives up **[memory of the library's default]**. On `resume`: look at the connection, and either rejoin or show "you left the room" instead of a frozen picture. The mobile site has the same hole today | Medium |
| Android back button | n/a | Listening to `backButton` replaces the default: map it to "leave the room?" in a game and to history elsewhere **[doc]** | Small |
| Admin page | In the bundle | Leave `/admin` (and its code editor) out of the app build: it is not for players and it is review surface | Small |
| Old clients | The site is always the newest | A store build keeps its bundled client until the player updates. The manager needs to tell a client that is too old to update (a minimum client version on join), or the web bundle must be updated over the air (see maintenance) | Small, but needs a decision |

### Social sign-in from the app

Three things break if nothing changes:

1. The provider's page must open in the system browser (Custom Tabs, `SFSafariViewController`), not in the WebView. Google refuses embedded
   WebViews outright (`disallowed_useragent`) **[doc, announcement of 2021]**; Google is not switched on today, but the rule of thumb holds
   for every provider.
2. At the end the manager redirects to `https://snake.web.games.andradev.io/account/oauth?ticket=...`. In the system browser that opens the
   *site* and signs the *browser* in, not the app. A universal link on that path is not dependable, because the systems do not always hand a
   server redirect to an app **[memory]**.
3. Linking a provider to an existing account sets the state cookie through a call made *by the page* (`POST /accounts/oauth/{provider}/link`
   with credentials). In the app that cookie lands in the WebView and the provider's page runs in the system browser, which has no such
   cookie: the callback answers `invalidState`.

A change that fits the present design (the cookie stays, the address still never comes from the request):

- `GET /accounts/oauth/{provider}/start?client=app&challenge=<S256 of a secret the app made>`. The state remembers both.
- The callback, for such a state, redirects to a fixed app address from the settings (for example `io.andradev.snake://account/oauth?ticket=...`)
  instead of `PublicUiUrl`.
- `POST /accounts/oauth/exchange { ticket, verifier }`: the ticket only works with the secret, so another app that registered the same
  scheme on the phone cannot use a ticket it intercepted.
- Linking: the call returns a one time address at the manager that sets the cookie in whatever browser opens it, then goes on to the provider.
- In the app: open the start address with `@capacitor/browser`, catch the return with `appUrlOpen`, close the browser, trade the ticket.

**Apple guideline 4.8** is the other half. An app that offers third party sign-in for the main account must also offer an equivalent option
that asks for no more than name and email, lets the email stay private and does no ad tracking; Sign in with Apple is the usual answer
**[doc, summary of the guideline]**. This game also has its own account with no email at all, which may or may not count as that option:
only review can say. Choices: (a) build Sign in with Apple (`docs/ACCOUNTS.md` lists it as not built: signed client secret, form post
callback; deletion must then also revoke Apple's token), (b) leave the social buttons out of the iOS app at first, which locks out players
whose account is social only, (c) submit with the phrase account as the equivalent and see. Google Play has no such rule.

### Canvas speed in a WebView against the mobile browser

- iOS: every browser and every WebView is WebKit. A `WKWebView` runs the page in its own process with the same JavaScript engine as Safari
  **[memory]**. So the app will draw as fast as Safari does, and **the ping that climbs with play time on the iPhone will be in the app
  too**: it is a cost in the page, and the page is the same. That bug has to be solved before an iOS app is worth submitting.
- Android: the app uses Android System WebView, the same Chromium as Chrome and updated through the Play Store on current phones. Old phones
  with a stale WebView are the weak spot; Capacitor's floor is Android 7.
- Frame rate: both are driven by `requestAnimationFrame`. Whether a 120 Hz iPhone gives a WebView more than 60 frames a second was not found
  in the documentation read; low power mode halves it **[memory]**.
- This can be measured rather than argued: the game already has its frame meter and `?perf=hide` reports to the manager. Run the wrapped app
  and Safari on the same phone and compare the two reports. That is the first job of the spike in the steps below.
- If the WebView proves too slow *after* the page's own cost is fixed, the next step is still not React Native: it is a WebGL renderer
  inside the same client (the renderer is already isolated in `src/render`).

## React Native

React Native is at 0.88.1 and Expo at 58.1.0; the old architecture is gone since 0.82; the official advice for a new app is to use a
framework, and it names Expo **[doc]**.

Reusable as it is, because it is plain TypeScript with no Vue and no DOM **[code]**:

- `src/game` (snapshot format, perks, achievements, rooms, account name rules): about 1 650 lines with their specs.
- The mathematics in `src/render` (camera, smoothing, snapshot buffer, geometry, colours) and in `src/input` (angles, touch stick, arbiter,
  gesture and calibration logic).
- The wire protocol as knowledge, and the `@microsoft/signalr` client: React Native is **not** on Microsoft's list of supported platforms
  (browsers and Node only) **[doc]**; it is widely used there over WebSocket **[memory]**.
- The texts in `src/locales`.

To write again:

- All 63 Vue components (about 6 300 lines) and Vuetify: lobby, account, profile, rooms, achievements, HUD, touch controls, dialogs, legal.
- The composables (about 4 200 lines): the logic survives, the Vue reactivity they are written in does not; they become hooks.
- The renderer's drawing: `pixelRenderer` and its helpers call Canvas 2D; with `@shopify/react-native-skia` 2.14 (needs React Native 0.78+,
  Reanimated 4 and worklets **[proof: `npm view`]**) every draw call is rewritten. Its documentation page did not load, so its drawing API
  was not confirmed here.
- Sound: there is no Web Audio in React Native; the chiptune engine needs an audio library or recorded files.
- Face control: MediaPipe ships for Web, Android, iOS, Python and Flutter, with no React Native binding **[doc]**. It means a camera
  library plus a native frame processor on each system, in Kotlin and in Swift.
- The specs of everything above (the UI has about 1 780 tests today).

Honest estimate for one developer who knows the game: 3 to 5 months to match today's site without the admin page, about a month more for
face control, and after that every perk, world event and HUD change is built and tested twice. In return: native lists and transitions,
perhaps a faster renderer, and iOS builds without a Mac through Expo's cloud. Nothing in that list is something the game needs today.

## PWA

The site is already installable: manifest, standalone display, icons, apple touch icon **[code]**. What it lacks:

- **No store.** People must find the site. On Android, Chrome offers to install; on iOS there is no prompt at all, only Share, Add to Home
  Screen. (iOS 26 at least opens every site added that way as an app.) **[doc]**
- **iOS limits.** Push only after it is on the home screen (iOS 16.4+). Screen wake lock in home screen apps only from iOS 18.4. A home
  screen app has its own storage, apart from Safari, so the player signs in again there. No vibration and no orientation lock on iOS
  **[memory]**. Whether the social sign-in redirect returns into the home screen app or strands the player in Safari is **untested**.
- **No service worker** in this project, so no offline shell and no web push; the game is online only, so the shell matters little.
- **Trusted Web Activity**: the PWA can be listed on Google Play with Bubblewrap. It runs in the user's browser, not a WebView, and needs
  `assetlinks.json` **[doc]**. It is the cheapest Play listing, but it is still a Play app: the 12 tester test, account deletion, data
  safety and the rating all apply, and there is no equivalent on iOS. With Capacitor wanted for iOS anyway, the TWA only adds a second
  kind of Android build.

Worth doing whatever else happens: add `id`, `orientation` and screenshots to the manifest, the Wake Lock API, the safe areas.

## Store rules and costs (the same for Capacitor and React Native)

| | Google Play | Apple App Store |
| --- | --- | --- |
| Fee | 25 USD once **[memory; the fee page did not load]** | 99 USD a year; a free account cannot distribute, TestFlight included **[doc]** |
| Before the first release | A personal account made after 2023-11-13 must run a closed test with at least 12 testers opted in for 14 days in a row, then apply for production (about a week) **[doc]** | TestFlight is optional; review of each build |
| Build requirements | Target API 36 for new apps and updates **[doc]** | Built with Xcode 26 and the iOS 26 SDK since 2026-04-28 **[doc]** |
| Account deletion | Required when accounts can be made in the app: a path inside the app **and** a web address where it can be asked for **[doc]** | Required inside the app; the whole account, not a deactivation; no "send us an email" **[doc]** |
| Names other players see | Counts as user content if read strictly: terms accepted first, a way to report and block **[doc; the page does not rule on names]** | 1.2: a filter, a way to report with timely answers, blocking abusive users, published contact details **[doc]** |
| Wrapped web content | No rule against it | 4.2: more than "a repackaged website" **[doc]**. A real game with touch controls usually passes; plain web pages, dead ends and "open in browser" links are what get refused **[memory]** |
| Social sign-in | No rule | 4.8, see above |
| Privacy form | Data safety: what leaves the device. User IDs (account, name), app activity, diagnostics if the perf reports are on. On-device camera use is not declared **[doc]** | Privacy labels: User ID ("screen name, handle, account ID"), Gameplay Content, Diagnostics if perf reports are sent. Data handled only on the device is not "collected". A privacy policy address is required **[doc]** |
| Age rating | IARC questionnaire in the console **[doc]** | New questionnaire (4+, 9+, 13+, 16+, 18+): cartoon violence puts it at 9+ if infrequent, 13+ if frequent; a game about shooting snakes should expect 13+ **[doc for the levels; the placement is my reading]** |
| Camera | `CAMERA` permission, explained in the listing | `NSCameraUsageDescription` with an honest sentence |
| Seller identity | Identity check; the EU wants trader status declared | The EU wants trader status declared **[doc]** |

Already in good shape for the forms: no email, no password, no avatar, provider ids kept only as a keyed hash, camera frames never leave the
device (`docs/ACCOUNTS.md`, `src/config/env.ts`). One thing to check before answering them: nginx logs the visitor's address and country.

### Build, release, Mac, push, upkeep

- **Android build**: Gradle, on Windows, on Linux or in GitHub Actions. Signing key kept as a secret; let Play App Signing hold the release
  key. The existing tag-driven release can gain a job that builds the bundle (`.aab`) and uploads it to a test track.
- **iOS build**: needs macOS and Xcode 26 **[doc]**. Without a Mac at home: a macOS runner in GitHub Actions or a service such as Codemagic,
  with signing through an App Store Connect API key. It works, but debugging a WebView on an iPhone (Safari's Web Inspector) and the first
  signing setup are painful without a Mac at hand. A real iPhone is needed either way.
- **Push**: `@capacitor/push-notifications`: Firebase Cloud Messaging on Android, APNs on iOS (a capability of the paid account) **[doc]**.
  The server side is the real work: keep a push token per device, a sender in the manager, new lines in the privacy forms. The game has no
  use for push yet (no friends, no invitations to absent players), so leave it out of the first version.
- **Upkeep next to the site**: the site ships many times a week and a store build does not. Either the protocol stays compatible with the
  oldest app in the wild and the manager can say "update needed", or the web bundle inside the app is updated over the air. Capacitor's own
  docs say the stores allow updating web content **[doc, from a page that sells such a service]**; Apple's 2.5.2 forbids downloaded code
  that changes what the app is for, so over the air is for fixes and content, not for dodging review. Loading the live site in the WebView
  (`server.url`) would end the lag, but Capacitor marks it "not intended for use in production" **[doc]** and it is exactly the repackaged
  website of guideline 4.2. Yearly chores besides: the new target API (Google), the new Xcode (Apple), a Capacitor major, the Apple fee.

## Recommended path: steps and rough effort

Days are working days for one developer; every phase ends in something that can be used.

**Phase 0: a spike on real phones (2 to 3 days).** The scratch project of this investigation, built with Android Studio and installed on an
Android phone (and with Xcode on an iPhone if a Mac can be borrowed), pointed at the live servers. Answers to get: does the game join and
play (SignalR through the tunnel); frame meter in the app against the browser on the same phone; does face control start (worker, wasm,
camera); does sound play; what does the ring/silent switch do. If face control fails in the WebView, decide then whether the app ships
without it.

**Phase 1: the web client on phones (4 to 6 days; ships to the site at once).**
- The iPhone cost per snapshot (already under investigation).
- Screen awake while playing; resume and reconnect handling; safe areas in the game screen; both orientations.
- Manifest polish for the PWA.

**Phase 2: what the stores demand (4 to 6 days; also ships to the site).**
- `DELETE /accounts/me` with a confirmation, and the page that does it: device tokens, social links, stats and achievements gone.
- Report a player name (a button on the ranking, a list for the admin), and a contact address on the legal pages.
- A minimum client version in the join answer, and the "please update" screen.
- The real `/.well-known/` files in nginx.

**Phase 3: the Capacitor app, Android (6 to 8 days, then the 14 day test).**
- Capacitor inside `src/Application/Application.Ui` (`capacitor.config.ts`, `android/`, later `ios/`), a Vite mode for the app with the
  absolute manager address and the public site address, the admin page left out, font, wasm and model bundled.
- One small platform module: token storage, lifecycle, keep awake, back button, orientation, opening links.
- Social sign-in return to the app (manager and client), deep links for `/join/*`.
- Icons, splash, signing, the CI job, the listing, data safety, rating; closed test with 12 testers; production.

**Phase 4: iOS (5 to 8 days plus review).**
- A Mac or a cloud Mac; the Apple membership; signing; TestFlight.
- The decision on guideline 4.8, and Sign in with Apple if that is the choice (2 to 3 of those days).
- Privacy labels, age rating, review, and one or two rounds of answers to the reviewer.

## Risks

- **The iPhone performance bug follows the game into the app.** An app that lags after ten minutes earns bad reviews that stay.
- **Face control in the WebView is unproven.** It is the game's distinguishing feature; test it first.
- **Apple may refuse the app** as a wrapped site (4.2) or over sign-in (4.8). Both have known answers, but each costs a review round.
- **Google's 12 testers for 14 days** needs real people who stay opted in; it is the longest fixed wait in the plan.
- **Client lag**: a protocol change without the version check breaks every installed app at once.
- **Sign-in tickets through a custom address scheme** can be caught by another app on Android unless bound to a secret as proposed.
- **Open CORS with credentials** on both servers is convenient here and would be a finding in a security review; if it is tightened, the app
  origins must be allowed in the same change.
- **A home cluster behind a tunnel** now has store reviews attached: an outage during Apple's review fails the review.
- **Names are moderated by a substring blocklist** with known gaps (`docs/ACCOUNTS.md`); stores expect someone to answer reports.

## Open questions for the owner

1. Is a Mac available, or should iOS go through a cloud Mac? Is an iPhone and an Android phone at hand for the spike?
2. Android first and iOS later, or both together?
3. Social sign-in on iOS: build Sign in with Apple, leave social sign-in out of the iOS app at first, or try review with the phrase account
   as the equivalent option?
4. Should face control be in the first app version if it needs extra work in the WebView?
5. Deleting an account: at once, or after a grace period? May the achievements and ranking rows be erased with it?
6. Who answers name reports, and where do players write (the stores want a contact that is not only GitHub issues)?
7. Publish as a person or as an organisation? (A person's account brings the 12 tester test on Google; an organisation needs a D-U-N-S
   number **[memory]**.) Under what name, and which app id (for example `io.andradev.snake`)? The id cannot be changed later.
8. Portrait, landscape or both?
9. Is push wanted at all, and for what?
10. Free, with no purchases and no ads? Purchases would bring the stores' billing rules, which this report does not cover.
11. Which countries? The EU needs trader status declared; some countries have their own age ratings.

## What was checked, and how

| Claim | How |
| --- | --- |
| Both servers accept the app's origins, with credentials | **[live]** `curl` preflights and a `GET`, with `Origin: capacitor://localhost` and `Origin: https://localhost` |
| Live sign-in providers; `/.well-known/*` returns the page | **[live]** |
| Capacitor 8.6.3 accepts the existing build output; Android and iOS projects generate on Windows; SDK levels; only `INTERNET` asked; no native libraries | **[proof]** scratch project outside the repository, deleted with the session's temporary folder |
| Capacitor answers the WebView's camera request on both systems; it lifts the gesture rule for media; default schemes `capacitor` and `https` | **[proof]** reading the installed Capacitor 8.6.3 native source |
| Package versions (Capacitor, React Native, Expo, Skia, keep-awake, SignalR) | **[proof]** `npm view` |
| Everything about this project's code | **[code]** files named in the text |
| Store rules, Capacitor configuration and plugins, WebKit features, Expo builds | **[doc]** pages below, read 2026-11-29; parts of Apple's guidelines (4.x, 5.x) came through a summary of a long page, so check the exact wording before submitting |
| Not checked at all | Anything on a device: speed, SignalR in a WebView, face control, sound, the silent switch, universal links after a redirect, the PWA sign-in return on iOS |

## Sources

- Capacitor: [support policy](https://capacitorjs.com/docs/main/reference/support-policy), [environment](https://capacitorjs.com/docs/getting-started/environment-setup), [config](https://capacitorjs.com/docs/config), [deep links](https://capacitorjs.com/docs/guides/deep-links), [App](https://capacitorjs.com/docs/apis/app), [Browser](https://capacitorjs.com/docs/apis/browser), [Screen Orientation](https://capacitorjs.com/docs/apis/screen-orientation), [Preferences](https://capacitorjs.com/docs/apis/preferences), [Push](https://capacitorjs.com/docs/apis/push-notifications), [Status Bar](https://capacitorjs.com/docs/apis/status-bar), [storage guide](https://capacitorjs.com/docs/guides/storage), [deploying updates](https://capacitorjs.com/docs/guides/deploying-updates), [keep-awake](https://github.com/capacitor-community/keep-awake)
- Apple: [review guidelines](https://developer.apple.com/app-store/review/guidelines/), [account deletion](https://developer.apple.com/support/offering-account-deletion-in-your-app/), [upcoming requirements](https://developer.apple.com/news/upcoming-requirements/), [what membership includes](https://developer.apple.com/programs/whats-included/), [age ratings](https://developer.apple.com/help/app-store-connect/reference/age-ratings-values-and-definitions/), [privacy details](https://developer.apple.com/app-store/app-privacy-details/)
- Google Play: [target API level](https://support.google.com/googleplay/android-developer/answer/11926878), [testing for new personal accounts](https://support.google.com/googleplay/android-developer/answer/14151465), [account deletion](https://support.google.com/googleplay/android-developer/answer/13327111), [user generated content](https://support.google.com/googleplay/android-developer/answer/9876937), [data safety](https://support.google.com/googleplay/android-developer/answer/10787469), [content ratings](https://support.google.com/googleplay/android-developer/answer/9859655), [16 KB pages](https://developer.android.com/guide/practices/page-sizes), [Trusted Web Activity](https://developer.chrome.com/docs/android/trusted-web-activity/), [OAuth in embedded WebViews](https://developers.googleblog.com/en/upcoming-security-changes-to-googles-oauth-20-authorization-endpoint-in-embedded-webviews/)
- React Native and others: [set up your environment](https://reactnative.dev/docs/set-up-your-environment), [EAS Build](https://docs.expo.dev/build/introduction/), [Expo pricing](https://expo.dev/pricing), [SignalR supported platforms](https://learn.microsoft.com/en-us/aspnet/core/signalr/supported-platforms), [MediaPipe Face Landmarker](https://developers.google.com/edge/mediapipe/solutions/vision/face_landmarker)
- WebKit: [web push for home screen apps](https://webkit.org/blog/13878/web-push-for-web-apps-on-ios-and-ipados/), [Safari 18.4](https://webkit.org/blog/16574/webkit-features-in-safari-18-4/), [getUserMedia in WKWebView](https://webkit.org/blog/11353/mediarecorder-api/), [storage cap](https://webkit.org/blog/10218/full-third-party-cookie-blocking-and-more/), [Safari 26](https://webkit.org/blog/17333/webkit-features-in-safari-26-0/), [Screen Wake Lock on MDN](https://developer.mozilla.org/en-US/docs/Web/API/Screen_Wake_Lock_API)
