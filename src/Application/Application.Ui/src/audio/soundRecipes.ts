import styles from "./soundStyles.json";
import type { Note, Wave } from "./sounds";

/**
 * The recipes of the sound cosmetics of kind `eat` and `kill` (docs/SOUND.md): the same notes the engine plays for the game's own sounds, so nothing is downloaded.
 * The style of a cosmetic names its recipe. A style this client does not have is the default sound of the game, silently: an older client keeps working when the
 * catalogue gets a new one.
 */

/** The styles of each kind, as the manager has them (`soundStyles.json` is the one list; a test of the manager keeps it equal to the manager's). */
export const SOUND_STYLES = styles as { music: string[]; eat: string[]; kill: string[] };

const tone = (start: number, duration: number, wave: Wave, from: number, to: number | undefined, gain: number): Note => ({ start, duration, wave, from, to, gain });
const noise = (start: number, duration: number, gain: number): Note => tone(start, duration, "noise", 0, undefined, gain);
/** A run of equal short notes, one per pitch. */
const run = (pitches: number[], step: number, wave: Wave, gain: number, length = step * 1.1): Note[] => pitches.map((pitch, index) => tone(index * step, length, wave, pitch, undefined, gain));

/** The longest an eating sound may last (seconds): it is heard five times a second. */
export const EAT_MAX_SECONDS = 0.15;
/** The longest a kill sound may last (seconds). */
export const KILL_MAX_SECONDS = 0.6;

/**
 * The sound of eating, by style. Short (under 150 ms), soft (the loudest note is 0.22, like the game's own) and pleasant to hear several times a second:
 * nothing harsh, no long tail.
 */
export const EAT_RECIPES: Record<string, Note[]> = {
  /** Two small crumbs: a bite. */
  crunch: [noise(0, 0.035, 0.12), tone(0, 0.05, "triangle", 190, 120, 0.12), noise(0.055, 0.04, 0.1), tone(0.055, 0.06, "triangle", 170, 105, 0.1)],
  /** A bubble that rises and pops. */
  bubble: [tone(0, 0.1, "sine", 320, 760, 0.2), tone(0.05, 0.07, "sine", 560, 980, 0.07)],
  /** The two notes of a coin. */
  coin: [tone(0, 0.045, "square", 988, undefined, 0.12), tone(0.045, 0.1, "square", 1319, undefined, 0.12)],
  /** A small bird. */
  chirp: [tone(0, 0.055, "sine", 1250, 1900, 0.16), tone(0.065, 0.05, "sine", 1650, 2150, 0.12)],
  /** The gulp of an old console: a drop in pitch and another one. */
  gulp: [tone(0, 0.075, "square", 260, 120, 0.17), tone(0.07, 0.07, "square", 330, 150, 0.14)],
  /** A little bell: the note and its octave above. */
  bell: [tone(0, 0.15, "sine", 1047, undefined, 0.16), tone(0, 0.1, "sine", 2093, undefined, 0.06)],
};

/** The sound of a kill, by style. Up to about 600 ms and satisfying, never loud: every note is at most 0.4 and the master ceiling still holds. */
export const KILL_RECIPES: Record<string, Note[]> = {
  /** Trumpets: three rising notes and a long one, with a low note under it. */
  fanfare: [...run([392, 523, 659], 0.08, "square", 0.22, 0.09), tone(0.24, 0.3, "square", 784, undefined, 0.24), tone(0.24, 0.3, "triangle", 392, undefined, 0.2)],
  /** A laser: a fast fall in pitch with a low echo. */
  zap: [tone(0, 0.2, "sawtooth", 1800, 180, 0.18), tone(0.04, 0.26, "square", 900, 90, 0.12), noise(0, 0.05, 0.06)],
  /** Three notes together, held, and a low one under them. */
  chord: [tone(0, 0.45, "square", 196, undefined, 0.13), tone(0, 0.45, "square", 294, undefined, 0.13), tone(0, 0.45, "square", 392, undefined, 0.13), tone(0, 0.5, "sawtooth", 98, undefined, 0.12)],
  /** Kick, snare, kick and a crash. */
  drums: [
    tone(0, 0.18, "sine", 170, 45, 0.38),
    tone(0.14, 0.12, "triangle", 210, 120, 0.22),
    noise(0.14, 0.14, 0.2),
    tone(0.28, 0.2, "sine", 150, 40, 0.38),
    noise(0.34, 0.26, 0.1),
  ],
  /** Six notes climbing a major chord. */
  rise: run([523, 659, 784, 1047, 1319, 1568], 0.065, "triangle", 0.22, 0.1),
  /** A low boom with a puff of noise. */
  boom: [tone(0, 0.58, "sine", 130, 30, 0.36), noise(0, 0.38, 0.14), tone(0, 0.3, "triangle", 70, 35, 0.2)],
};

/** The recipe of an eating sound by style; null for the game's own sound (no style, or one this client does not know). */
export const eatRecipe = (style: string | undefined): Note[] | null => (style && Object.hasOwn(EAT_RECIPES, style) ? EAT_RECIPES[style] : null);

/** The recipe of a kill sound by style; null for the game's own sound. */
export const killRecipe = (style: string | undefined): Note[] | null => (style && Object.hasOwn(KILL_RECIPES, style) ? KILL_RECIPES[style] : null);
