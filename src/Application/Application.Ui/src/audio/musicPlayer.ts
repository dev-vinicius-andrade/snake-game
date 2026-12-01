import { compileTrack, type CompiledTrack, type DrumHit, type DrumVoice, type MusicTrack, type NoteVoice, type Voice } from "./musicNotation";
import { MUSIC_TRACKS } from "./musicTracks";
import type { AudioContextLike, GainNodeLike } from "./soundEngine";

/** The compiled tracks, made the first time one is asked for. */
const compiled = new Map<string, CompiledTrack>();

/** The compiled track of a style, or null for one this client has no music for (and for none at all). */
export function compiledTrack(style: string | null | undefined): CompiledTrack | null {
  if (!style || !Object.hasOwn(MUSIC_TRACKS, style)) return null;
  let track = compiled.get(style);
  if (!track) {
    track = compileTrack(MUSIC_TRACKS[style] as MusicTrack);
    compiled.set(style, track);
  }
  return track;
}

/** How far ahead of the audio clock notes are handed to the browser, in seconds. */
export const LOOKAHEAD_SECONDS = 1.2;
/** How often the scheduler looks for more notes to hand over, in milliseconds. It makes no sound by itself: it only keeps the queue filled. */
export const TICK_MS = 250;
export const FADE_IN_SECONDS = 1.5;
export const FADE_OUT_SECONDS = 0.8;

export interface MusicPlayerOptions {
  context: AudioContextLike;
  /** Where the music goes: its own volume and mute are on this node. */
  destination: unknown;
  /** The shared buffer of white noise (drums are noise). */
  noise: () => { getChannelData(channel: number): Float32Array };
  /** Timers, replaceable in a spec. They only wake the scheduler: no note is ever timed by one. */
  setTimer?: (callback: () => void, ms: number) => unknown;
  clearTimer?: (handle: unknown) => void;
}

/**
 * Plays a track of `musicTracks.ts` with the audio clock. A timer wakes it every `TICK_MS` and it hands the browser the notes that start in the next
 * `LOOKAHEAD_SECONDS`, each with the time it must start at, so a late timer (a busy page) delays nothing that was already handed over. At the end of the track it
 * goes on to the start with no gap. Starting and stopping fade the music through its own gain, so there is never a hard cut. Stopping keeps the place: starting
 * again goes on from there.
 */
export class MusicPlayer {
  /** How many oscillators and noise sources were handed to the browser: what the scheduler costs, counted. */
  scheduledNotes = 0;

  private track: CompiledTrack | null = null;
  private running = false;
  private timer: unknown = null;
  /** The next step to hand over and the audio time it starts at. */
  private step = 0;
  private nextTime = 0;
  private fade: GainNodeLike;
  private readonly destination: unknown;
  private readonly context: AudioContextLike;
  private readonly noise: MusicPlayerOptions["noise"];
  private readonly setTimer: (callback: () => void, ms: number) => unknown;
  private readonly clearTimer: (handle: unknown) => void;
  private noiseBuffer: unknown = null;

  constructor(options: MusicPlayerOptions) {
    this.context = options.context;
    this.noise = options.noise;
    this.setTimer = options.setTimer ?? ((callback, ms) => setTimeout(callback, ms));
    this.clearTimer = options.clearTimer ?? ((handle) => clearTimeout(handle as ReturnType<typeof setTimeout>));
    this.destination = options.destination;
    this.fade = this.makeFade();
  }

  /** The node every voice of the current track goes through, and the one that fades it. */
  private makeFade(): GainNodeLike {
    const fade = this.context.createGain();
    fade.gain.value = 0;
    fade.connect(this.destination);
    return fade;
  }

  get playing(): boolean {
    return this.running;
  }

  get trackId(): string | null {
    return this.track?.id ?? null;
  }

  /** The track to play: another one starts from its beginning. Null (or a style with no music) is silence. */
  setTrack(style: string | null | undefined) {
    const next = compiledTrack(style);
    if (next?.id === this.track?.id) return;
    const wasRunning = this.running;
    if (wasRunning) this.halt(0.2);
    // What the old track had handed over still rings on its own node, which is fading out: the new track has a node of its own.
    if (wasRunning) this.fade = this.makeFade();
    this.track = next;
    this.step = 0;
    this.nextTime = 0;
    if (wasRunning && next) this.begin(FADE_IN_SECONDS);
  }

  start(fadeSeconds = FADE_IN_SECONDS) {
    if (this.running || !this.track) return;
    this.begin(fadeSeconds);
  }

  stop(fadeSeconds = FADE_OUT_SECONDS) {
    if (!this.running) return;
    this.halt(fadeSeconds);
  }

  private begin(fadeSeconds: number) {
    this.running = true;
    const now = this.context.currentTime;
    const gain = this.fade.gain;
    gain.cancelScheduledValues(now);
    gain.setValueAtTime(gain.value, now);
    gain.linearRampToValueAtTime(1, now + Math.max(0.01, fadeSeconds));
    // Notes handed over before it stopped are still queued: go on after them when they have not played yet, else from now.
    this.nextTime = Math.max(this.nextTime, now + 0.05);
    this.tick();
  }

  private halt(fadeSeconds = FADE_OUT_SECONDS) {
    this.running = false;
    if (this.timer !== null) this.clearTimer(this.timer);
    this.timer = null;
    const now = this.context.currentTime;
    const gain = this.fade.gain;
    gain.cancelScheduledValues(now);
    gain.setValueAtTime(gain.value, now);
    gain.linearRampToValueAtTime(0, now + Math.max(0.01, fadeSeconds));
  }

  /** Hands over the notes that start before `LOOKAHEAD_SECONDS` from now, and asks to be woken again. Public so a spec can drive it with a fake clock. */
  tick() {
    if (!this.running || !this.track) return;
    const track = this.track;
    const now = this.context.currentTime;
    // A page that was too busy to wake us for a while: go on from now, not in a burst of everything that was missed.
    if (this.nextTime < now) this.nextTime = now + 0.03;
    const horizon = now + LOOKAHEAD_SECONDS;
    while (this.nextTime < horizon) {
      for (const voice of track.steps[this.step]) this.play(voice, this.nextTime, track.stepSeconds);
      this.nextTime += track.stepSeconds;
      this.step = (this.step + 1) % track.totalSteps;
    }
    this.timer = this.setTimer(() => this.tick(), TICK_MS);
  }

  private play(voice: Voice, at: number, stepSeconds: number) {
    try {
      if (voice.type === "note") this.note(voice, at, stepSeconds);
      else this.drum(voice, at);
    } catch {
      // A browser that cannot make this note leaves it out.
    }
  }

  private note(voice: NoteVoice, at: number, stepSeconds: number) {
    const length = voice.steps * stepSeconds * voice.gate;
    const end = at + length;
    const envelope = this.context.createGain();
    envelope.gain.setValueAtTime(0.0001, at);
    envelope.gain.linearRampToValueAtTime(voice.gain, at + Math.min(0.012, length / 3));
    if (voice.env === "hold") envelope.gain.setValueAtTime(voice.gain, at + length * 0.75);
    envelope.gain.exponentialRampToValueAtTime(0.001, end);
    envelope.connect(this.fade);
    const oscillator = this.context.createOscillator();
    oscillator.type = voice.wave;
    oscillator.frequency.setValueAtTime(voice.hz, at);
    oscillator.connect(envelope);
    oscillator.start(at);
    oscillator.stop(end + 0.02);
    this.scheduledNotes++;
  }

  private drum(voice: DrumVoice, at: number) {
    const hit: DrumHit = voice.hit;
    if (hit === "k") this.tone(at, 0.14, "sine", 150, 45, 1.0 * voice.gain);
    else if (hit === "s") {
      this.noiseBurst(at, 0.13, 0.7 * voice.gain);
      this.tone(at, 0.08, "triangle", 200, 110, 0.5 * voice.gain);
    } else if (hit === "h") this.noiseBurst(at, 0.035, 0.28 * voice.gain);
    else this.noiseBurst(at, 0.12, 0.26 * voice.gain);
  }

  private tone(at: number, length: number, wave: string, from: number, to: number, gain: number) {
    const envelope = this.context.createGain();
    envelope.gain.setValueAtTime(gain, at);
    envelope.gain.exponentialRampToValueAtTime(0.001, at + length);
    envelope.connect(this.fade);
    const oscillator = this.context.createOscillator();
    oscillator.type = wave;
    oscillator.frequency.setValueAtTime(from, at);
    oscillator.frequency.exponentialRampToValueAtTime(to, at + length);
    oscillator.connect(envelope);
    oscillator.start(at);
    oscillator.stop(at + length);
    this.scheduledNotes++;
  }

  private noiseBurst(at: number, length: number, gain: number) {
    const envelope = this.context.createGain();
    envelope.gain.setValueAtTime(gain, at);
    envelope.gain.exponentialRampToValueAtTime(0.001, at + length);
    envelope.connect(this.fade);
    const source = this.context.createBufferSource();
    this.noiseBuffer ??= this.noise();
    source.buffer = this.noiseBuffer;
    source.connect(envelope);
    source.start(at);
    source.stop(at + length);
    this.scheduledNotes++;
  }
}
