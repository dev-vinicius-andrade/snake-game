import { describe, expect, it } from "vitest";
import { EAT_MAX_SECONDS, EAT_RECIPES, KILL_MAX_SECONDS, KILL_RECIPES, SOUND_STYLES, eatRecipe, killRecipe } from "./soundRecipes";
import { SOUNDS, type Note } from "./sounds";

const length = (notes: Note[]) => Math.max(...notes.map((note) => note.start + note.duration));
const loudest = (notes: Note[]) => Math.max(...notes.map((note) => note.gain));

describe("the recipes of the eating and kill sounds", () => {
  it("has a recipe for every style the manager has, and no other", () => {
    expect(Object.keys(EAT_RECIPES).sort()).toEqual([...SOUND_STYLES.eat].sort());
    expect(Object.keys(KILL_RECIPES).sort()).toEqual([...SOUND_STYLES.kill].sort());
    expect(SOUND_STYLES.eat).toHaveLength(6);
    expect(SOUND_STYLES.kill).toHaveLength(6);
  });

  it("keeps every note of every recipe valid", () => {
    for (const [style, notes] of [...Object.entries(EAT_RECIPES), ...Object.entries(KILL_RECIPES)])
      for (const note of notes) {
        expect(note.duration, style).toBeGreaterThan(0);
        expect(note.start, style).toBeGreaterThanOrEqual(0);
        expect(note.gain, style).toBeGreaterThan(0);
        expect(note.gain, style).toBeLessThanOrEqual(1);
        if (note.wave !== "noise") expect(note.from, style).toBeGreaterThan(0);
        if (note.to !== undefined) expect(note.to, style).toBeGreaterThan(0);
      }
  });

  it("makes every eating sound short and no louder than the game's own, because it is heard five times a second", () => {
    for (const [style, notes] of Object.entries(EAT_RECIPES)) {
      expect(length(notes), style).toBeLessThanOrEqual(EAT_MAX_SECONDS + 1e-9);
      expect(loudest(notes), style).toBeLessThanOrEqual(loudest(SOUNDS.eat));
    }
  });

  it("makes every kill sound last up to about 600 ms and never painful", () => {
    for (const [style, notes] of Object.entries(KILL_RECIPES)) {
      expect(length(notes), style).toBeLessThanOrEqual(KILL_MAX_SECONDS + 1e-9);
      expect(length(notes), style).toBeGreaterThan(0.25);
      expect(loudest(notes), style).toBeLessThanOrEqual(0.4);
      // Notes that sound together add up: the sum of the gains at the loudest moment stays under what the master ceiling is made for.
      const together = notes.map((note) => notes.filter((other) => other.start <= note.start && other.start + other.duration > note.start).reduce((sum, other) => sum + other.gain, 0));
      expect(Math.max(...together), style).toBeLessThanOrEqual(0.8);
    }
  });

  it("gives each recipe a character of its own", () => {
    const written = [...Object.values(EAT_RECIPES), ...Object.values(KILL_RECIPES)].map((notes) => JSON.stringify(notes));
    expect(new Set(written).size).toBe(written.length);
    expect(new Set(Object.values(EAT_RECIPES).map((notes) => JSON.stringify(notes))).has(JSON.stringify(SOUNDS.eat))).toBe(false);
  });

  it("finds a recipe by style, and nothing for none or for a style it does not have", () => {
    expect(eatRecipe("bubble")).toBe(EAT_RECIPES.bubble);
    expect(killRecipe("boom")).toBe(KILL_RECIPES.boom);
    for (const style of [undefined, "", "nope", "constructor", "toString", "boom"]) expect(eatRecipe(style), String(style)).toBeNull();
    for (const style of [undefined, "", "nope", "__proto__", "bubble"]) expect(killRecipe(style), String(style)).toBeNull();
  });
});
