import type { Wave } from "./sounds";

/**
 * The notation the music tracks are written in (docs/SOUND.md). A bar is one text with a token for each step of the bar, separated by spaces:
 *
 * - a note name starts a note: `A2`, `C#4`, `Bb3` (octave number as in `A4` = 440 Hz);
 * - `_` holds the note before it for one more step;
 * - `.` is a rest;
 * - on the drum channel a token is a mix of the letters `k` (kick), `s` (snare), `h` (closed hat) and `o` (open hat) played together (`kh`), or `.`.
 *
 * A channel is a list of bars. It may be shorter than the track: it then goes round (a drum pattern of one bar plays under a track of eight).
 */

export type Envelope = "pluck" | "hold";

export interface MelodicChannel {
  wave: Wave;
  /** 0..1. All the channels sound together, so the sum of the loudest of each stays well under 1. */
  gain: number;
  /** `pluck`: the note dies away from its start. `hold`: it stays and falls away at its end. */
  env: Envelope;
  /** How much of its length a note sounds, 0..1: under 1 leaves a little air between two notes. */
  gate: number;
  bars: string[];
}

export interface DrumChannel {
  gain: number;
  bars: string[];
}

/** A track as it is written: the tempo and the channels, nothing else. */
export interface MusicTrack {
  id: string;
  /** Beats (quarter notes) per minute. */
  bpm: number;
  /** Steps in a bar: 8 (eighth notes) or 16 (sixteenth notes). A bar is four beats. */
  stepsPerBar: 8 | 16;
  /** Bars before it goes round to the start. */
  bars: number;
  bass: MelodicChannel;
  lead: MelodicChannel;
  /** An optional third voice: arpeggios or a pad. */
  harmony?: MelodicChannel;
  drums: DrumChannel;
}

export type DrumHit = "k" | "s" | "h" | "o";

/** What starts on one step, ready for the scheduler. */
export interface NoteVoice {
  type: "note";
  wave: Wave;
  hz: number;
  /** Steps it lasts (before the gate). */
  steps: number;
  gain: number;
  env: Envelope;
  gate: number;
}
export interface DrumVoice {
  type: "drum";
  hit: DrumHit;
  gain: number;
}
export type Voice = NoteVoice | DrumVoice;

export interface CompiledTrack {
  id: string;
  /** Seconds in a step. */
  stepSeconds: number;
  totalSteps: number;
  /** What starts on each step of the loop. */
  steps: Voice[][];
}

const SEMITONES: Record<string, number> = { C: 0, D: 2, E: 4, F: 5, G: 7, A: 9, B: 11 };
const NOTE = /^([A-G])([#b]?)(-?\d)$/;
const DRUM_LETTERS = new Set(["k", "s", "h", "o"]);

/** The pitch of a note name in Hz (equal temperament, A4 = 440). Throws on a name it does not understand. */
export function noteHz(name: string): number {
  const match = NOTE.exec(name);
  if (!match) throw new Error(`Not a note: "${name}"`);
  const [, letter, accidental, octave] = match;
  const midi = 12 * (Number(octave) + 1) + SEMITONES[letter] + (accidental === "#" ? 1 : accidental === "b" ? -1 : 0);
  return 440 * 2 ** ((midi - 69) / 12);
}

/** The tokens of a bar. */
export const tokensOf = (bar: string): string[] => bar.trim().split(/\s+/);

/** The channel's bars spread over the whole track: a channel shorter than the track goes round. */
function barAt(bars: string[], index: number): string {
  return bars[index % bars.length];
}

function melodic(channel: MelodicChannel, trackBars: number, stepsPerBar: number, trackId: string, name: string): Array<Voice | null> {
  const total = trackBars * stepsPerBar;
  const tokens: string[] = [];
  for (let bar = 0; bar < trackBars; bar++) tokens.push(...tokensOf(barAt(channel.bars, bar)));
  if (tokens.length !== total) throw new Error(`${trackId}/${name}: ${tokens.length} steps, ${total} wanted`);
  const starts: Array<Voice | null> = new Array(total).fill(null);
  let open: NoteVoice | null = null;
  tokens.forEach((token, step) => {
    if (token === "_") {
      if (!open) throw new Error(`${trackId}/${name}: a held note with nothing to hold at step ${step}`);
      open.steps++;
    } else if (token === ".") {
      open = null;
    } else {
      open = { type: "note", wave: channel.wave, hz: noteHz(token), steps: 1, gain: channel.gain, env: channel.env, gate: channel.gate };
      starts[step] = open;
    }
  });
  return starts;
}

function drums(channel: DrumChannel, trackBars: number, stepsPerBar: number, trackId: string): Voice[][] {
  const total = trackBars * stepsPerBar;
  const tokens: string[] = [];
  for (let bar = 0; bar < trackBars; bar++) tokens.push(...tokensOf(barAt(channel.bars, bar)));
  if (tokens.length !== total) throw new Error(`${trackId}/drums: ${tokens.length} steps, ${total} wanted`);
  return tokens.map((token, step) => {
    if (token === ".") return [];
    return [...token].map((letter) => {
      if (!DRUM_LETTERS.has(letter)) throw new Error(`${trackId}/drums: "${token}" at step ${step}`);
      return { type: "drum", hit: letter as DrumHit, gain: channel.gain } satisfies DrumVoice;
    });
  });
}

/** Turns a written track into what starts on each step. Throws on a bar with the wrong number of steps or a token it does not know: a spec compiles every track. */
export function compileTrack(track: MusicTrack): CompiledTrack {
  const { id, stepsPerBar, bars } = track;
  const channels = [melodic(track.bass, bars, stepsPerBar, id, "bass"), melodic(track.lead, bars, stepsPerBar, id, "lead")];
  if (track.harmony) channels.push(melodic(track.harmony, bars, stepsPerBar, id, "harmony"));
  const hits = drums(track.drums, bars, stepsPerBar, id);
  const total = bars * stepsPerBar;
  const steps: Voice[][] = Array.from({ length: total }, (_, step) => [...hits[step]]);
  for (const channel of channels)
    channel.forEach((voice, step) => {
      if (voice) steps[step].push(voice);
    });
  // A held note ends at the end of the loop and never runs into its start: the loop has no overlap and so no click.
  steps.forEach((voices, step) => {
    for (const voice of voices) if (voice.type === "note" && step + voice.steps > total) voice.steps = total - step;
  });
  return { id, stepSeconds: ((60 / track.bpm) * 4) / stepsPerBar, totalSteps: total, steps };
}

/** How many notes (every tone and every drum hit) the track starts in a minute of playing: what the scheduler costs, as a number. */
export function notesPerMinute(track: CompiledTrack): number {
  const perLoop = track.steps.reduce((sum, voices) => sum + voices.length, 0);
  return (perLoop / (track.totalSteps * track.stepSeconds)) * 60;
}
