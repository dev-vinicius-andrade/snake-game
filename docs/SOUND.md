# Sound

The Vue UI (`src/Application/Application.Ui`) makes its sounds in the browser with the Web Audio API: pixel-art chiptune blips
(square, triangle and sawtooth tones, quick pitch slides, a little noise). There are no audio files, so nothing is downloaded or licensed.

## Pieces (`src/audio`, `src/composables/useGameSounds.ts`)

- `sounds.ts`: the recipe of every sound as a list of notes (start, length, wave, pitch, slide, gain). Add a sound by adding an id and a recipe.
- `soundEngine.ts`: the `SoundEngine` interface (`play`, `unlock`, `setVolume`, `setMuted`) and `WebAudioEngine`. The audio context is created
  only by `unlock()`, called from the first pointer, key or touch event (browser autoplay rules). The same sound is not restarted inside 60 ms,
  and master volume is capped so full volume is not painful. Without Web Audio it stays silent.
- `soundDirector.ts`: turns what changes between snapshots, plus damage and death notices, into `play` calls. It holds no audio, so specs use
  `FakeSoundEngine` (`src/test/fakeAudio.ts`). The first snapshot after a reset only seeds it, so joining a room is quiet.
- `soundSettings.ts`: mute and volume, saved in `localStorage` under `snake.sound` (every access in try/catch; blocked storage means defaults). The game now starts from the player's preferences object (`snake.controls`, [ACCOUNTS.md](ACCOUNTS.md#control-preferences-how-a-player-prefers-to-play)), where sound is chosen too, and tells it every change; `snake.sound` is still written and is read once as the starting value when there is no preferences object.
- `useGameSounds.ts`: wires the director to the game connection, listens for the first gesture, and exposes `muted`, `volume`, `toggleMute`, `setVolume`.

## Where it is heard

The `♪` button at the top centre of the game HUD mutes and unmutes. The volume slider is in the details panel (the `?` button). Texts are in
`game.sound` in `locales/messages/en.ts` and `pt.ts`.

| Sound | Trigger |
| --- | --- |
| `eat`, `prize`, `mazePrize` | own `foodsEaten` goes up; `prize` when a prize vanished next to the head; `mazePrize` when a maze stands |
| `shoot`, `boost` | a new shot of the own snake appears; own snake starts boosting |
| `hurt`, `broke` | `DamageDealt` against the own snake (`hit` or `lost`; `broke` only from a server from before a snake's mass was its life, when a segment broke off) |
| `hit`, `kill`, `turretHit` | own shot lands, kills, or lands on the boss (turret) or the vault |
| `vaultOpen` | own shot opens the vault: a `DamageDealt` of kind `kill` whose target is the vault (the last vault seen, so a notice that comes after the snapshot without it still counts) |
| `die` | `PlayerDied` |
| `lightning`, `meteor` | a strike warning is gone from the newest snapshot |
| `mine` | a mine is gone from the newest snapshot |
| `bountyStart`, `bountyClaimed` | a bounty appears; it ends because the wanted snake died |
| `shower`, `rush` | fruit shower or sugar rush begins |
| `saved` | a `DamageDealt` of kind `saved` against the own snake: an extra life saved it |
| `ability` | a cooldown perk of the own snake goes from ready to recharging in the snapshots |
| `mazeOpen`, `mazeEnter`, `mazeWall` | a maze rises; the own head crosses into it; the own snake shrinks inside it without boosting |

## Sound cosmetics: music, eating, kill

Three kinds of cosmetic ([COSMETICS.md](COSMETICS.md)) are sound: `music`, `eat` and `kill`. Each is a recipe named by the cosmetic's `style`, made of the
same notes as above, so there are still no audio files. They are heard only by the player who wears them: nothing is sent to the room, to other players or to a
game server, and the snapshot does not change. A style this client has no recipe for plays the game's own sound (no music), silently, so an older client keeps
working when the catalogue grows. `audio/soundStyles.json` is the one client list of styles; a manager test keeps it equal to the manager's list.

- `soundRecipes.ts`: the eating and kill recipes. Eating: `crunch`, `bubble`, `coin`, `chirp`, `gulp`, `bell`, each under 150 ms and no louder than the game's
  own `eat` (it is heard five times a second, and the 60 ms rule still stops a restart). Kill: `fanfare`, `zap`, `chord`, `drums`, `rise`, `boom`, up to 600 ms.
  They replace the `eat` and `kill` recipe through `engine.setLook({ eat, kill })`.
- `musicNotation.ts`, `musicTracks.ts`: a track is data. `bpm`, `stepsPerBar` (8 or 16), `bars` (8 to 16) and a bass, a lead, an optional harmony and a noise drum
  channel, each a list of bars written as text, one token per step: a note name (`A3`, `C#4`, `Bb2`) starts a note, `_` holds it, `.` rests. Drum letters are
  `k` kick, `s` snare, `h` hat, `o` open hat, and can be put together (`kh`). A channel with fewer bars than the track goes round. `compileTrack` refuses a bar of
  the wrong length, a hold with nothing to hold and an unknown letter. To add a track: write it in `musicTracks.ts`, add its id to `soundStyles.json` and to the
  manager's `CosmeticStyles.MusicTracks`, and add a default in `Cosmetics.Defaults`.
- `musicPlayer.ts`: the lookahead scheduler. A timer wakes it every 250 ms and it hands the browser the notes that start in the next 1.2 s, each with its start
  time on the audio clock; the timer times no note. A late timer (a busy page) delays nothing already handed over, and after a long stall the music goes on from now,
  not in a burst. At the end of a track it goes on to the start with no gap. Start fades in over 1.5 s and stop out over 0.8 s on its own gain node; stopping keeps
  the place; another track gets a node of its own and the old one fades.

| Track | Mood | Tempo | Length | Notes handed to the browser per minute |
| --- | --- | --- | --- | --- |
| `calm` | calm, A minor and C major, soft arpeggio | 76 bpm | 16 bars, 50 s | about 260 |
| `playful` | bright, C major | 128 bpm | 8 bars, 15 s | about 880 |
| `drive` | driving, E minor | 150 bpm | 8 bars, 13 s | about 1100 |
| `tense` | tense, D minor | 108 bpm | 12 bars, 27 s | about 500 |
| `dark` | dark, C minor, slow | 70 bpm | 16 bars, 55 s | about 200 |

What it costs: no more than about 1100 oscillators and noise sources a minute (under 20 a second), made at most 1.2 s before they sound and gone at once when
they end, and 4 timer wake-ups a second while playing, none while stopped. `musicPlayer.spec.ts` runs a minute of every track on a fake clock and counts the
notes handed over.

The music is its own channel: `setMusicVolume`, `setMusicMuted`, its own gain with a ceiling of 0.35 (the effects' is 0.6), separate from the effects' volume and
mute. It starts only after the first gesture (the audio context does not exist before), never in the lobby (`useGameMusic` plays only while the player is in a
life), and pauses while the tab is hidden. No music is equipped by default: without a worn track, nothing plays.

Settings, in `snake.sound` (`SoundSettings` in `soundSettings.ts`): `{ muted, volume, musicMuted, musicVolume }`. `muted` and `volume` are the effects. A value
saved before music (`{ muted, volume }`) loads with the music at its defaults (on, 0.5); a wrong field takes its default alone; `saveSoundSettings` takes a
partial and merges it over what is saved, so the two sides never wipe each other. The details panel (`?`) has the music mute and volume next to the effects' ones.

Hearing before buying: the shop shows a play button on each sound cosmetic (`SoundPreview.vue`, `useSoundPreview.ts`). A short sound plays once; a track plays for
8 seconds and fades. Only one preview is heard at a time, pressing another stops the first, and it works for a guest. A preview ignores the mute switches (the
player asked to hear it) and is never softer than 0.3 so a game turned down can still be previewed.

## Limits

- The recipes of the sound cosmetics and the five tracks were written by arithmetic and never listened to. Pitches, gains and the drum mix need an ear: listen
  first to the eating sounds in a row (five a second) and then to the balance of music against effects.

- Only the own snake's meals, shots and wounds are heard; other snakes are silent. Strikes, mines and the other world events are heard room-wide
  (no distance fade, no stereo).
- `mazeWall` is inferred from the own snake shrinking in the maze: the server sends no notice for a wall hit. A shot that breaks a segment
  inside the maze can trigger it too.
- Chiptune recipes were written by ear-less arithmetic and never listened to in a browser; tune pitches and gains in `sounds.ts`.
