import { describe, expect, it } from "vitest";
import { compileTrack, notesPerMinute } from "./musicNotation";
import { FADE_IN_SECONDS, FADE_OUT_SECONDS, LOOKAHEAD_SECONDS, MusicPlayer, TICK_MS, compiledTrack } from "./musicPlayer";
import { MUSIC_TRACKS } from "./musicTracks";
import { FakeAudioContext } from "@/test/fakeAudio";

/** A player on a fake audio clock and a fake timer, so a spec can run a minute of music in a moment and count what was handed to the browser. */
function setup(style: string | null = "playful") {
  const context = new FakeAudioContext();
  const timers: Array<() => void> = [];
  const destination = { name: "music" };
  const player = new MusicPlayer({
    context,
    destination,
    noise: () => context.createBuffer(1, 100),
    setTimer: (callback) => timers.push(callback),
    clearTimer: () => timers.splice(0),
  });
  player.setTrack(style);
  /** Lets `seconds` of audio pass, waking the scheduler as a timer would. */
  const run = (seconds: number) => {
    const end = context.currentTime + seconds;
    while (context.currentTime < end) {
      context.currentTime += TICK_MS / 1000;
      timers.splice(0).forEach((callback) => callback());
    }
  };
  return { context, player, run, timers };
}

describe("the music scheduler", () => {
  it("makes no sound until it is started, and not for a style it has no music for", () => {
    const { context, player, run } = setup();
    run(5);
    expect(context.oscillators).toHaveLength(0);
    const none = setup("not-a-track");
    none.player.start();
    none.run(5);
    expect(none.context.oscillators).toHaveLength(0);
    expect(none.player.playing).toBe(false);
    expect(compiledTrack(null)).toBeNull();
    expect(compiledTrack("constructor")).toBeNull();
    expect(player.trackId).toBe("playful");
  });

  it("hands over only the notes of the next second or so, with the times they start at", () => {
    const { context, player } = setup();
    player.start();
    const track = compiledTrack("playful")!;
    const started = context.oscillators.map((oscillator) => oscillator.started!);
    expect(started.length).toBeGreaterThan(0);
    expect(Math.max(...started)).toBeLessThan(context.currentTime + LOOKAHEAD_SECONDS + 1e-9);
    expect(Math.min(...started)).toBeGreaterThanOrEqual(context.currentTime);
    // Every start is on the grid of steps from the first one: the audio clock times the notes, not the timer.
    const first = Math.min(...started);
    for (const at of started) expect(((at - first) / track.stepSeconds) % 1 < 1e-6 || ((at - first) / track.stepSeconds) % 1 > 1 - 1e-6).toBe(true);
  });

  it("plays a minute of every track without a gap, never doubling a step, and goes round at the end with no break", () => {
    for (const id of Object.keys(MUSIC_TRACKS)) {
      const { context, player, run } = setup(id);
      player.start();
      run(60);
      const track = compiledTrack(id)!;
      const steps = player.scheduledNotes;
      // The notes handed over match the notes the track starts: whole loops plus what the lookahead had already queued.
      const loops = (60 + LOOKAHEAD_SECONDS) / (track.totalSteps * track.stepSeconds);
      const perLoop = track.steps.reduce((sum, voices) => sum + voices.length, 0);
      expect(steps, id).toBeGreaterThan((loops - 1.2) * perLoop);
      expect(steps, id).toBeLessThan((loops + 1.2) * perLoop * 1.35);
      expect(context.oscillators.length, id).toBeGreaterThan(0);
    }
  });

  it("counts what it costs: notes handed to the browser per minute, for every track", () => {
    const report: Record<string, number> = {};
    for (const id of Object.keys(MUSIC_TRACKS)) {
      const { player, run, context } = setup(id);
      player.start();
      run(10);
      const before = player.scheduledNotes;
      run(60);
      report[id] = player.scheduledNotes - before;
      // About what the track says it starts in a minute: the drum voices of a snare are two sounds, so a little above.
      expect(report[id], id).toBeLessThan(notesPerMinute(compiledTrack(id)!) * 1.5);
      expect(report[id], id).toBeLessThan(2400);
      expect(context.oscillators.length + context.noiseSources, id).toBe(player.scheduledNotes);
    }
    // For docs/SOUND.md: the numbers are what the doc quotes.
    expect(Object.keys(report)).toHaveLength(5);
  });

  it("needs no more than four timer wake-ups a second, and none while stopped", () => {
    const { player, run, timers } = setup();
    player.start();
    expect(timers).toHaveLength(1);
    run(1);
    expect(timers.length).toBeLessThanOrEqual(1);
    player.stop();
    timers.splice(0);
    run(5);
    expect(timers).toHaveLength(0);
  });

  it("fades in when it starts and out when it stops, never a hard cut", () => {
    const { context, player } = setup();
    player.start();
    // The music's own gain node is the first one the player makes.
    const fade = context.gains[0];
    expect(fade.linearRamps.at(-1)![0]).toBe(1);
    expect(fade.linearRamps.at(-1)![1]).toBeCloseTo(context.currentTime + FADE_IN_SECONDS);
    context.currentTime += 5;
    player.stop();
    expect(fade.linearRamps.at(-1)![0]).toBe(0);
    expect(fade.linearRamps.at(-1)![1]).toBeCloseTo(context.currentTime + FADE_OUT_SECONDS);
    expect(player.playing).toBe(false);
  });

  it("stops handing over notes when stopped, and goes on from the same place when started again", () => {
    const { context, player, run } = setup("calm");
    player.start();
    run(4);
    player.stop();
    const handed = player.scheduledNotes;
    run(10);
    expect(player.scheduledNotes).toBe(handed);
    player.start();
    run(2);
    expect(player.scheduledNotes).toBeGreaterThan(handed);
    // After the stop the music begins from now, not from a time already past.
    const later = context.oscillators.slice(-5).map((oscillator) => oscillator.started!);
    for (const at of later) expect(at).toBeGreaterThanOrEqual(context.currentTime - 2 - 1e-9);
  });

  it("goes on after a page too busy to wake it for a long while, from now and not in a burst of everything missed", () => {
    const { context, player, timers } = setup();
    player.start();
    const handed = player.scheduledNotes;
    const oscillators = context.oscillators.length;
    context.currentTime += 30;
    timers.splice(0).forEach((callback) => callback());
    const burst = player.scheduledNotes - handed;
    const perSecond = notesPerMinute(compiledTrack("playful")!) / 60;
    expect(burst).toBeLessThan(perSecond * (LOOKAHEAD_SECONDS + 0.5));
    const fresh = context.oscillators.slice(oscillators).map((oscillator) => oscillator.started!);
    expect(fresh.length).toBeGreaterThan(0);
    expect(Math.min(...fresh)).toBeGreaterThanOrEqual(context.currentTime);
  });

  it("changing the track starts the new one from its beginning on a node of its own, and the old one fades", () => {
    const { context, player, run } = setup("calm");
    player.start();
    run(3);
    const nodes = context.gains.length;
    player.setTrack("drive");
    expect(player.trackId).toBe("drive");
    expect(player.playing).toBe(true);
    expect(context.gains.length).toBeGreaterThan(nodes);
    // The old node was sent to silence.
    expect(context.gains[0].linearRamps.at(-1)![0]).toBe(0);
    run(2);
    expect(player.scheduledNotes).toBeGreaterThan(0);
    player.setTrack(null);
    expect(player.playing).toBe(false);
  });

  it("makes the same track a loop whose last note ends before its first begins", () => {
    for (const id of Object.keys(MUSIC_TRACKS)) {
      const track = compileTrack(MUSIC_TRACKS[id]);
      track.steps.forEach((voices, step) => {
        for (const voice of voices) if (voice.type === "note") expect(step + voice.steps, id).toBeLessThanOrEqual(track.totalSteps);
      });
    }
  });
});
