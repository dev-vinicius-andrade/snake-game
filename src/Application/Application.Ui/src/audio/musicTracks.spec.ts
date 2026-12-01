import { describe, expect, it } from "vitest";
import { compileTrack, noteHz, notesPerMinute, tokensOf, type MusicTrack } from "./musicNotation";
import { MUSIC_TRACKS } from "./musicTracks";
import { SOUND_STYLES } from "./soundRecipes";

describe("the notation of the music", () => {
  it("knows the pitch of a note by its name", () => {
    expect(noteHz("A4")).toBeCloseTo(440);
    expect(noteHz("A3")).toBeCloseTo(220);
    expect(noteHz("C4")).toBeCloseTo(261.63, 1);
    expect(noteHz("C#4")).toBeCloseTo(277.18, 1);
    expect(noteHz("Bb3")).toBeCloseTo(233.08, 1);
    expect(noteHz("Db4")).toBeCloseTo(noteHz("C#4"));
  });

  it("refuses a name it does not understand", () => {
    for (const name of ["H4", "A", "4", "C##4", "x"]) expect(() => noteHz(name), name).toThrow();
  });

  const track = (patch: Partial<MusicTrack> = {}): MusicTrack => ({
    id: "t",
    bpm: 120,
    stepsPerBar: 8,
    bars: 2,
    bass: { wave: "triangle", gain: 0.2, env: "hold", gate: 1, bars: ["C3 _ _ _ . . . ."] },
    lead: { wave: "square", gain: 0.1, env: "pluck", gate: 0.5, bars: ["C4 _ D4 . E4 _ _ _", "G4 _ _ _ . . . ."] },
    drums: { gain: 0.3, bars: ["kh . s . kh . s o"] },
    ...patch,
  });

  it("holds a note for the steps it is held and rests for a rest", () => {
    const compiled = compileTrack(track());
    const notes = (step: number) => compiled.steps[step].filter((voice) => voice.type === "note");
    expect(notes(0)).toHaveLength(2);
    expect(notes(0).map((voice) => (voice.type === "note" ? voice.steps : 0)).sort()).toEqual([2, 4]);
    expect(notes(1)).toHaveLength(0);
    expect(notes(2)).toHaveLength(1);
    expect(notes(3)).toHaveLength(0);
  });

  it("goes round a channel shorter than the track, and puts drum hits together", () => {
    const compiled = compileTrack(track());
    const bassStarts = compiled.steps.map((voices) => voices.filter((voice) => voice.type === "note" && voice.wave === "triangle").length);
    expect(bassStarts[0]).toBe(1);
    expect(bassStarts[8]).toBe(1);
    expect(compiled.steps[0].filter((voice) => voice.type === "drum").map((voice) => (voice.type === "drum" ? voice.hit : ""))).toEqual(["k", "h"]);
  });

  it("times a step by the tempo and the grid: 120 bpm on eighths is a quarter second", () => {
    expect(compileTrack(track()).stepSeconds).toBeCloseTo(0.25);
    expect(compileTrack(track({ stepsPerBar: 16, bars: 1, bass: { wave: "triangle", gain: 0.2, env: "hold", gate: 1, bars: [". ".repeat(16)] }, lead: { wave: "square", gain: 0.1, env: "pluck", gate: 1, bars: [". ".repeat(16)] }, drums: { gain: 0.1, bars: [". ".repeat(16)] } })).stepSeconds).toBeCloseTo(0.125);
  });

  it("ends a note at the end of the loop, so a note never runs into the start of the next round", () => {
    const compiled = compileTrack(track({ lead: { wave: "square", gain: 0.1, env: "hold", gate: 1, bars: ["C4 _ _ _ . . . .", "G4 _ _ _ _ _ _ _"] } }));
    const last = compiled.steps[8].find((voice) => voice.type === "note" && voice.wave === "square");
    expect(last?.type === "note" ? last.steps : 0).toBe(8);
    const clipped = compileTrack(track({ bars: 1, lead: { wave: "square", gain: 0.1, env: "hold", gate: 1, bars: ["C4 _ _ _ . . . G4"] }, bass: { wave: "triangle", gain: 0.2, env: "hold", gate: 1, bars: [". . . . . . . ."] }, drums: { gain: 0.1, bars: [". . . . . . . ."] } }));
    expect(clipped.steps[7].some((voice) => voice.type === "note" && voice.steps === 1)).toBe(true);
  });

  it("refuses a bar with the wrong number of steps, a hold with nothing to hold and a drum letter it does not know", () => {
    expect(() => compileTrack(track({ lead: { wave: "square", gain: 0.1, env: "pluck", gate: 1, bars: ["C4 _ _", "G4 _ _ _ . . . ."] } }))).toThrow(/steps/);
    expect(() => compileTrack(track({ lead: { wave: "square", gain: 0.1, env: "pluck", gate: 1, bars: ["_ C4 _ _ . . . .", "G4 _ _ _ . . . ."] } }))).toThrow(/hold/);
    expect(() => compileTrack(track({ drums: { gain: 0.1, bars: ["x . . . . . . ."] } }))).toThrow(/drums/);
  });

  it("counts the notes a track starts in a minute", () => {
    const compiled = compileTrack(track());
    const perLoop = compiled.steps.reduce((sum, voices) => sum + voices.length, 0);
    expect(notesPerMinute(compiled)).toBeCloseTo((perLoop / (compiled.totalSteps * compiled.stepSeconds)) * 60);
  });

  it("splits a bar on any spaces", () => {
    expect(tokensOf("  A4   _\t. ")).toEqual(["A4", "_", "."]);
  });
});

describe("the tracks of the game", () => {
  const ids = Object.keys(MUSIC_TRACKS);

  it("has exactly the tracks the manager has styles for", () => {
    expect([...ids].sort()).toEqual([...SOUND_STYLES.music].sort());
    expect(ids).toHaveLength(5);
    for (const id of ids) expect(MUSIC_TRACKS[id].id).toBe(id);
  });

  it.each(ids)("%s: is a real piece of 8 to 16 bars with a bass, a lead and a drum, and compiles", (id) => {
    const track = MUSIC_TRACKS[id];
    expect(track.bars).toBeGreaterThanOrEqual(8);
    expect(track.bars).toBeLessThanOrEqual(16);
    expect(track.bpm).toBeGreaterThanOrEqual(60);
    expect(track.bpm).toBeLessThanOrEqual(170);
    const compiled = compileTrack(track);
    expect(compiled.totalSteps).toBe(track.bars * track.stepsPerBar);
    const kinds = new Set(compiled.steps.flat().map((voice) => (voice.type === "drum" ? "drum" : voice.wave)));
    expect(kinds.has("drum")).toBe(true);
    const melodic = compiled.steps.flat().filter((voice) => voice.type === "note");
    expect(melodic.length).toBeGreaterThan(track.bars * 4);
    // Every channel plays in at least half of the bars: nothing is a token piece.
    for (const channel of [track.bass, track.lead]) expect(channel.bars.filter((bar) => /[A-G]/.test(bar)).length).toBeGreaterThanOrEqual(Math.min(track.bars, channel.bars.length));
  });

  it.each(ids)("%s: keeps every pitch in a range small speakers play", (id) => {
    const hz = compileTrack(MUSIC_TRACKS[id]).steps.flat().flatMap((voice) => (voice.type === "note" ? [voice.hz] : []));
    expect(Math.min(...hz)).toBeGreaterThanOrEqual(45);
    expect(Math.max(...hz)).toBeLessThanOrEqual(1400);
  });

  it.each(ids)("%s: is not louder than a track may be, all its voices added", (id) => {
    const track = MUSIC_TRACKS[id];
    const channels = [track.bass, track.lead, ...(track.harmony ? [track.harmony] : [])];
    // The drum hits are the loudest single sound (a kick at its gain); the sum of every voice at its loudest stays under 1 so the master of the music never clips.
    expect(channels.reduce((sum, channel) => sum + channel.gain, 0) + track.drums.gain).toBeLessThan(1);
  });

  it.each(ids)("%s: costs little: well under two thousand notes a minute", (id) => {
    expect(notesPerMinute(compileTrack(MUSIC_TRACKS[id]))).toBeLessThan(2000);
  });

  it("gives the tracks different tempos and moods", () => {
    expect(new Set(ids.map((id) => MUSIC_TRACKS[id].bpm)).size).toBe(ids.length);
    expect(new Set(ids.map((id) => JSON.stringify(MUSIC_TRACKS[id].lead.bars))).size).toBe(ids.length);
  });
});
