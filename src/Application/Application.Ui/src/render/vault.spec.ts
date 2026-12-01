import { describe, expect, it } from "vitest";
import type { GameSnapshot, SnakeSnapshot, VaultSnapshot } from "@/types/game";
import { VAULT_SPRITE, vaultCompass, vaultSprite } from "./vault";

const room = { guid: null, width: 1920, height: 1080 };

const vault = (overrides: Partial<VaultSnapshot> = {}): VaultSnapshot => ({
  guid: "v1",
  position: { x: 800, y: 400 },
  size: 60,
  hpRatio: 0.5,
  msLeft: 42000,
  ...overrides,
});

function snake(headX: number, headY: number, overrides: Partial<SnakeSnapshot> = {}): SnakeSnapshot {
  const head = { x: headX, y: headY };
  return {
    guid: "me",
    connectionId: "c",
    name: "ana",
    head,
    path: [head],
    segmentHealth: [1],
    isAlive: true,
    isBoosting: false,
    perks: [],
    perkTiers: [],
    autoFire: false,
    foodsEaten: 0,
    score: 0,
    color: { fillColor: "#00ff00", border: "#00ff00" },
    direction: "right",
    ...overrides,
  };
}

const frame = (parts: Partial<GameSnapshot>): GameSnapshot => ({ room, snakes: [], foods: [], shots: [], strikes: [], boss: null, zone: null, ...parts });

describe("vaultCompass", () => {
  it("is null without a vault, as from a server that sends none", () => {
    expect(vaultCompass(frame({ snakes: [snake(0, 0)] }), "me")).toBeNull();
    expect(vaultCompass(frame({ snakes: [snake(0, 0)], vault: null }), "me")).toBeNull();
  });

  it("is null without a living own snake", () => {
    expect(vaultCompass(frame({ vault: vault(), snakes: [snake(0, 0, { isAlive: false })] }), "me")).toBeNull();
    expect(vaultCompass(frame({ vault: vault() }), "me")).toBeNull();
  });

  it("points at the vault and says how far it is, how much is left and how long it stays", () => {
    const compass = vaultCompass(frame({ vault: vault({ position: { x: 300, y: 600 }, hpRatio: 0.25, msLeft: 9100 }), snakes: [snake(300, 300)] }), "me")!;

    expect(compass.angle).toBeCloseTo(Math.PI / 2);
    expect(compass.distance).toBeCloseTo(300);
    expect(compass.hpRatio).toBe(0.25);
    expect(compass.msLeft).toBe(9100);
  });

  it("goes the short way round the world that wraps", () => {
    const compass = vaultCompass(frame({ vault: vault({ position: { x: 20, y: 300 } }), snakes: [snake(1900, 300)] }), "me")!;

    expect(compass.angle).toBeCloseTo(0);
    expect(compass.distance).toBeCloseTo(40);
  });
});

describe("vaultSprite", () => {
  it("is the drawing itself at its own size: a safe with a dial, a handle and hinges, nothing like the turret", () => {
    expect(vaultSprite(VAULT_SPRITE.length)).toEqual(VAULT_SPRITE);
    expect(VAULT_SPRITE.every((row) => row.length === VAULT_SPRITE.length)).toBe(true);
    const drawn = VAULT_SPRITE.join("");
    for (const part of ["e", "b", "s", "l", "h", "d", "c", "g"]) expect(drawn, part).toContain(part);
  });

  it.each([2, 4, 7, 12, 20, 36, 60])("keeps its outline and the dial in the middle at %i pixels across", (pixels) => {
    const sprite = vaultSprite(pixels);

    expect(sprite).toHaveLength(pixels);
    expect(sprite.every((row) => row.length === pixels)).toBe(true);
    expect(sprite[0]).toBe("e".repeat(pixels));
    expect(sprite[pixels - 1]).toBe("e".repeat(pixels));
    expect(sprite.every((row) => row[0] !== "b" && row[pixels - 1] === "e")).toBe(true);
    if (pixels >= 4) expect(["d", "c"]).toContain(sprite[Math.floor(pixels / 2)][Math.floor(pixels / 2)]);
  });

  it("is a single pixel of outline for a vault smaller than a pixel", () => {
    expect(vaultSprite(0)).toEqual(["e"]);
    expect(vaultSprite(1)).toEqual(["e"]);
  });
});
