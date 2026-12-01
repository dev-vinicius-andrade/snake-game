import { describe, expect, it } from "vitest";
import type { GameSnapshot } from "@/types/game";
import { emptyEnemies } from "./swarm";
import { enemyCountOf, resolveSurvivalFlag, survivalFlagOf, withSurvivalMode } from "./survivalDev";

function memory(initial?: string): Pick<Storage, "getItem" | "setItem" | "removeItem"> {
  const items = new Map<string, string>(initial ? [["snake.survival", initial]] : []);
  return {
    getItem: (key) => items.get(key) ?? null,
    setItem: (key, value) => void items.set(key, value),
    removeItem: (key) => void items.delete(key),
  };
}

describe("survivalFlagOf", () => {
  it("is asked for with ?survival, taken away with ?survival=off, and says nothing without it", () => {
    expect(survivalFlagOf("?survival")).toBe(true);
    expect(survivalFlagOf("?perf&survival=1")).toBe(true);
    expect(survivalFlagOf("?survival=off")).toBe(false);
    expect(survivalFlagOf("?perf")).toBeUndefined();
  });
});

describe("resolveSurvivalFlag", () => {
  it("is kept for the rest of the tab, since going to another page drops the query", () => {
    const storage = memory();

    expect(resolveSurvivalFlag("?survival", storage)).toBe(true);
    expect(resolveSurvivalFlag("", storage)).toBe(true);
    expect(resolveSurvivalFlag("?survival=off", storage)).toBe(false);
    expect(resolveSurvivalFlag("", storage)).toBe(false);
  });

  it("is off by default, and works without storage", () => {
    expect(resolveSurvivalFlag("", memory())).toBe(false);
    expect(resolveSurvivalFlag("?survival", null)).toBe(true);
    expect(resolveSurvivalFlag("", null)).toBe(false);
  });
});

describe("withSurvivalMode", () => {
  it("adds the mode, keeps the other choices and drops the bots", () => {
    expect(withSurvivalMode({ perks: "off", bots: "3", botDifficulty: "hard", skills: "0.5" })).toEqual({ perks: "off", skills: "0.5", mode: "survival" });
    expect(withSurvivalMode(undefined)).toEqual({ mode: "survival" });
  });
});

describe("enemyCountOf", () => {
  it("counts the enemies of a survival room, and is nothing in any other", () => {
    const base: GameSnapshot = { room: { guid: "r", width: 10, height: 10 }, snakes: [], foods: [], shots: [], strikes: [], boss: null, zone: null };
    const enemies = emptyEnemies(3);
    enemies.count = 3;

    expect(enemyCountOf({ ...base, enemies })).toBe(3);
    expect(enemyCountOf({ ...base, enemies: emptyEnemies() })).toBe(0);
    expect(enemyCountOf(base)).toBeNull();
    expect(enemyCountOf(null)).toBeNull();
  });
});
