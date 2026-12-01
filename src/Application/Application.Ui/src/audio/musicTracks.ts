import type { MusicTrack } from "./musicNotation";

/**
 * The background music of the game (docs/SOUND.md): five little chiptune pieces, written for this game, each a bass, a lead, sometimes a third voice and a drum
 * made of noise. They are data in the notation of `musicNotation.ts`: a bar is a text with a token per step. No piece reproduces any other tune. A track here is
 * what the `style` of a cosmetic of kind `music` names (`soundStyles.json` lists the styles).
 */

/** A bar of eighth notes (8 steps) that plays the notes of a chord one after the other: a, b, c, b, ... as `pattern` says (indexes into the chord, or null for a rest). */
const arpeggio = (chord: [string, string, string], pattern: Array<0 | 1 | 2 | null>): string => pattern.map((index) => (index === null ? "." : chord[index])).join(" ");

/** The same bars again, `times` over. */
const again = (bars: string[], times: number): string[] => Array.from({ length: times }, () => bars).flat();

// --- calm: a slow walk in A minor and C major, one chord a bar, 76 bpm, 16 bars (about 50 s) -------------------------------------------------------------------

const CALM_CHORDS: Array<[string, string, string]> = [
  ["A3", "C4", "E4"], // Am
  ["F3", "A3", "C4"], // F
  ["C4", "E4", "G4"], // C
  ["G3", "B3", "D4"], // G
  ["A3", "C4", "E4"], // Am
  ["F3", "A3", "C4"], // F
  ["C4", "E4", "G4"], // C
  ["G3", "B3", "D4"], // G
  ["F3", "A3", "C4"], // F
  ["C4", "E4", "G4"], // C
  ["G3", "B3", "D4"], // G
  ["A3", "C4", "E4"], // Am
  ["F3", "A3", "C4"], // F
  ["C4", "E4", "G4"], // C
  ["D3", "F3", "A3"], // Dm
  ["G3", "B3", "D4"], // G
];

const CALM: MusicTrack = {
  id: "calm",
  bpm: 76,
  stepsPerBar: 8,
  bars: 16,
  bass: {
    wave: "triangle",
    gain: 0.22,
    env: "hold",
    gate: 0.92,
    bars: [
      "A2 _ _ _ E3 _ _ _",
      "F2 _ _ _ C3 _ _ _",
      "C3 _ _ _ G3 _ _ _",
      "G2 _ _ _ D3 _ _ _",
      "A2 _ _ _ E3 _ _ _",
      "F2 _ _ _ C3 _ _ _",
      "C3 _ _ _ G3 _ _ _",
      "G2 _ _ _ D3 _ _ _",
      "F2 _ _ _ C3 _ _ _",
      "C3 _ _ _ G3 _ _ _",
      "G2 _ _ _ D3 _ _ _",
      "A2 _ _ _ E3 _ _ _",
      "F2 _ _ _ C3 _ _ _",
      "C3 _ _ _ G3 _ _ _",
      "D3 _ _ _ A3 _ _ _",
      "G2 _ _ _ D3 _ _ _",
    ],
  },
  lead: {
    wave: "square",
    gain: 0.1,
    env: "hold",
    gate: 0.85,
    bars: [
      "E4 _ A4 _ C5 _ B4 A4",
      "A4 _ _ _ C5 _ A4 F4",
      "G4 _ E4 _ G4 _ C5 _",
      "B4 _ A4 _ G4 _ _ .",
      "E4 _ A4 _ C5 _ E5 _",
      "D5 _ C5 _ A4 _ C5 _",
      "E5 _ D5 _ C5 _ G4 _",
      "A4 _ B4 _ D5 _ _ _",
      "C5 _ A4 _ F4 _ A4 C5",
      "E5 _ _ _ D5 _ C5 _",
      "B4 _ D5 _ G5 _ D5 _",
      "C5 _ E5 _ A4 _ C5 _",
      "A4 _ C5 _ F5 _ E5 D5",
      "C5 _ _ _ G4 _ E4 _",
      "D5 _ F5 _ A4 _ D5 _",
      "B4 _ A4 _ G4 _ . .",
    ],
  },
  harmony: {
    wave: "triangle",
    gain: 0.07,
    env: "pluck",
    gate: 0.8,
    bars: CALM_CHORDS.map((chord) => arpeggio(chord, [0, null, 1, null, 2, null, 1, null])),
  },
  drums: { gain: 0.35, bars: ["k . h . h . h ."] },
};

// --- playful: a bouncing tune in C major, 128 bpm, 8 bars (15 s) ------------------------------------------------------------------------------------------------

const PLAYFUL: MusicTrack = {
  id: "playful",
  bpm: 128,
  stepsPerBar: 16,
  bars: 8,
  bass: {
    wave: "square",
    gain: 0.13,
    env: "pluck",
    gate: 0.6,
    bars: [
      "C3 . C4 . C3 . C4 . G2 . G3 . G2 . G3 .",
      "A2 . A3 . A2 . A3 . E3 . E4 . E3 . E4 .",
      "F2 . F3 . F2 . F3 . C3 . C4 . C3 . C4 .",
      "G2 . G3 . G2 . G3 . D3 . D4 . D3 . D4 .",
      "C3 . C4 . C3 . C4 . G2 . G3 . G2 . G3 .",
      "A2 . A3 . A2 . A3 . E3 . E4 . E3 . E4 .",
      "F2 . F3 . F2 . F3 . C3 . C4 . C3 . C4 .",
      "G2 . G3 . G2 . G3 . D3 . D4 . B2 . D3 .",
    ],
  },
  lead: {
    wave: "square",
    gain: 0.11,
    env: "pluck",
    gate: 0.7,
    bars: [
      "E5 . G5 . E5 . C5 . D5 . E5 . G5 _ _ .",
      "A4 . C5 . E5 . C5 . A4 . C5 . E5 _ D5 C5",
      "F5 . A5 . F5 . C5 . A4 . C5 . F5 _ _ .",
      "G5 . D5 . B4 . D5 . G5 . F5 . D5 _ B4 .",
      "E5 . G5 . C6 . G5 . E5 . G5 . C6 _ _ .",
      "C6 . B5 . A5 . E5 . C5 . E5 . A5 _ _ .",
      "A5 . G5 . F5 . E5 . F5 . A5 . C6 _ A5 .",
      "G5 . F5 . D5 . B4 . D5 . F5 . G5 _ _ _",
    ],
  },
  drums: { gain: 0.4, bars: ["kh . h . sh . h . k . h k sh . h ."] },
};

// --- drive: a hard riff in E minor, 150 bpm, 8 bars (about 13 s) ------------------------------------------------------------------------------------------------

const DRIVE: MusicTrack = {
  id: "drive",
  bpm: 150,
  stepsPerBar: 16,
  bars: 8,
  bass: {
    wave: "square",
    gain: 0.14,
    env: "pluck",
    gate: 0.55,
    bars: [
      "E2 . E2 . E2 . E2 . E2 . E2 . E3 . E2 .",
      "E2 . E2 . E2 . E2 . E2 . E2 . E3 . E2 .",
      "C3 . C3 . C3 . C3 . C3 . C3 . C4 . C3 .",
      "D3 . D3 . D3 . D3 . D3 . D3 . D4 . D3 .",
      "E2 . E2 . E2 . E2 . E2 . E2 . E3 . E2 .",
      "E2 . E2 . E2 . E2 . G2 . G2 . A2 . B2 .",
      "C3 . C3 . C3 . C3 . C3 . C3 . C4 . C3 .",
      "D3 . D3 . D3 . D3 . D3 . D3 . D4 . D3 .",
    ],
  },
  lead: {
    wave: "sawtooth",
    gain: 0.09,
    env: "pluck",
    gate: 0.75,
    bars: [
      "E4 . E4 G4 . B4 . G4 E4 . E4 G4 . A4 B4 .",
      "B4 . . A4 G4 . E4 . G4 . A4 . B4 . D5 .",
      "C5 . C5 E5 . G5 . E5 C5 . C5 E5 . D5 C5 .",
      "D5 . D5 F#5 . A5 . F#5 D5 . F#5 . A5 . F#5 D5",
      "E5 . . D5 B4 . G4 . B4 . D5 . E5 . G5 .",
      "A5 . G5 . E5 . D5 . B4 . D5 . E5 _ _ .",
      "C5 E5 G5 E5 C5 E5 G5 E5 C5 E5 G5 C6 _ _ G5 .",
      "D5 F#5 A5 F#5 D5 F#5 A5 F#5 D5 . B4 . A4 . B4 .",
    ],
  },
  drums: {
    gain: 0.4,
    bars: [
      "kh . h . sh . h . kh . h . sh . o .",
      "kh . h . sh . h . kh . h . sh . o .",
      "kh . h . sh . h . kh . h . sh . o .",
      "kh . h . sh . h . kh . k . s s s s",
    ],
  },
};

// --- tense: low pulses and half-step stabs in D minor, 108 bpm, 12 bars (about 27 s) ---------------------------------------------------------------------------

const pulse = (root: string): string => `${root} . . ${root} . . ${root} . . . ${root} . . ${root} . .`;

const TENSE: MusicTrack = {
  id: "tense",
  bpm: 108,
  stepsPerBar: 16,
  bars: 12,
  bass: {
    wave: "square",
    gain: 0.1,
    env: "pluck",
    gate: 0.5,
    bars: [pulse("D2"), pulse("D2"), pulse("Bb1"), pulse("A1"), pulse("D2"), pulse("D2"), pulse("G1"), pulse("A1"), pulse("D2"), pulse("Bb1"), pulse("A1"), pulse("A1")],
  },
  lead: {
    wave: "square",
    gain: 0.09,
    env: "hold",
    gate: 0.7,
    bars: [
      "A4 . . . . . Bb4 . A4 . . . . . . .",
      "F4 . . . . . E4 . F4 . . . A4 _ _ .",
      "D5 . . . . . C#5 . D5 . . . F5 _ _ .",
      "E5 . . . . . D#5 . E5 . . . A4 . C#5 .",
      "A4 . A4 . Bb4 . A4 . G#4 . A4 . . . . .",
      "D5 . . . C5 . Bb4 . A4 . . . F4 . A4 .",
      "G4 . Bb4 . D5 . Bb4 . G4 . F#4 . G4 . . .",
      "C#5 . E5 . A5 . G5 . E5 . C#5 . A4 . . .",
      "A4 . . . . . Bb4 . A4 . . . A4 . Bb4 A4",
      "D5 . D5 . C#5 . D5 . F5 . . . D5 . C#5 .",
      "E5 . . D#5 E5 . . D#5 E5 . A4 . C#5 . E5 .",
      "A4 _ _ _ _ _ _ _ E4 _ _ _ . . . .",
    ],
  },
  drums: { gain: 0.35, bars: ["kh . . . h . k . sh . . . h . . h"] },
};

// --- dark: a slow, low piece in C minor, 70 bpm, 16 bars (about 55 s) --------------------------------------------------------------------------------------------

const DARK_CHORDS: Array<[string, string, string]> = [
  ["C4", "Eb4", "G4"], // Cm
  ["C4", "Eb4", "G4"], // Cm
  ["Ab3", "C4", "Eb4"], // Ab
  ["G3", "B3", "D4"], // G
  ["C4", "Eb4", "G4"], // Cm
  ["C4", "Eb4", "G4"], // Cm
  ["F3", "Ab3", "C4"], // Fm
  ["G3", "B3", "D4"], // G
  ["Ab3", "C4", "Eb4"], // Ab
  ["G3", "B3", "D4"], // G
  ["F3", "Ab3", "C4"], // Fm
  ["Db4", "F4", "Ab4"], // Db
  ["C4", "Eb4", "G4"], // Cm
  ["F3", "Ab3", "C4"], // Fm
  ["G3", "B3", "D4"], // G
  ["G3", "B3", "D4"], // G
];

const DARK: MusicTrack = {
  id: "dark",
  bpm: 70,
  stepsPerBar: 8,
  bars: 16,
  bass: {
    wave: "triangle",
    gain: 0.26,
    env: "hold",
    gate: 0.95,
    bars: [
      "C2 _ _ _ G2 _ _ _",
      "C2 _ _ _ G2 _ _ _",
      "Ab2 _ _ _ Eb3 _ _ _",
      "G2 _ _ _ D3 _ _ _",
      "C2 _ _ _ G2 _ _ _",
      "C2 _ _ _ G2 _ _ _",
      "F2 _ _ _ C3 _ _ _",
      "G2 _ _ _ D3 _ _ _",
      "Ab2 _ _ _ Eb3 _ _ _",
      "G2 _ _ _ D3 _ _ _",
      "F2 _ _ _ C3 _ _ _",
      "Db2 _ _ _ Ab2 _ _ _",
      "C2 _ _ _ G2 _ _ _",
      "F2 _ _ _ C3 _ _ _",
      "G2 _ _ _ D3 _ _ _",
      "G2 _ _ _ D3 _ _ _",
    ],
  },
  lead: {
    wave: "square",
    gain: 0.09,
    env: "hold",
    gate: 0.9,
    bars: [
      "G4 _ _ _ Eb4 _ F4 G4",
      "C5 _ _ _ _ _ . .",
      "Eb5 _ _ _ C5 _ Ab4 _",
      "B4 _ D5 _ G4 _ _ _",
      "Eb5 _ D5 _ C5 _ G4 _",
      "G4 _ _ _ . . Bb4 C5",
      "Ab4 _ _ _ C5 _ Ab4 F4",
      "D5 _ _ _ B4 _ . .",
      "C5 _ Eb5 _ Ab4 _ Eb5 _",
      "D5 _ B4 _ G4 _ B4 D5",
      "C5 _ _ _ Ab4 _ F4 _",
      "F5 _ _ _ Db5 _ Ab4 _",
      "G4 _ C5 _ Eb5 _ G5 _",
      "F5 _ Eb5 _ C5 _ Ab4 _",
      "B4 _ D5 _ F5 _ D5 B4",
      "G4 _ _ _ _ _ _ _",
    ],
  },
  harmony: {
    wave: "triangle",
    gain: 0.07,
    env: "pluck",
    gate: 0.8,
    bars: DARK_CHORDS.map((chord) => arpeggio(chord, [0, null, 1, null, 2, null, 1, null])),
  },
  drums: { gain: 0.3, bars: again(["k . . . s . . ."], 1) },
};

/** Every track, by the style of the cosmetic that names it. */
export const MUSIC_TRACKS: Record<string, MusicTrack> = { calm: CALM, playful: PLAYFUL, drive: DRIVE, tense: TENSE, dark: DARK };
