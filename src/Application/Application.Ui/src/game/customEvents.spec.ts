import { describe, expect, it } from "vitest";
import type { GameSnapshot, SnakeSnapshot } from "@/types/game";
import {
  beginLook,
  endLook,
  eventBanners,
  fillPlaceholders,
  noLooks,
  parseEventBegin,
  parseEventEnd,
  pickLocalized,
  soundsToPlay,
  type EventLook,
} from "./customEvents";

const goldRush = {
  i: 7,
  n: { en: "Gold rush", pt: "Corrida do ouro" },
  ic: "game-icons:two-coins",
  col: "#ffd23f",
  snd: "shower",
  tx: { en: "{n}: gold falls on the circle, {s}s, {d} away", pt: "{n}: ouro cai no círculo, {s}s" },
  tint: { c: "#000000", a: 0.4 },
  cmp: true,
};

const look = (overrides: Partial<EventLook> = {}): EventLook => ({ id: 7, name: { en: "Gold rush" }, color: "#ffd23f", compass: false, ...overrides });

function snake(guid: string, head: { x: number; y: number }, isAlive = true): SnakeSnapshot {
  return {
    guid,
    connectionId: guid,
    name: guid,
    head,
    path: [head],
    isAlive,
    isBoosting: false,
    perks: [],
    perkTiers: [],
    autoFire: false,
    foodsEaten: 0,
    score: 0,
    color: { fillColor: "#fff", border: "#fff" },
    direction: "right",
    widthScale: 1,
    lives: 0,
    protectedMs: 0,
  };
}

function snapshotWith(ev: GameSnapshot["ev"], snakes: SnakeSnapshot[] = []): GameSnapshot {
  return { room: { guid: "r", width: 2000, height: 1000 }, snakes, foods: [], shots: [], strikes: [], boss: null, zone: null, ...(ev ? { ev } : {}) };
}

describe("parseEventBegin", () => {
  it("reads the whole look", () => {
    expect(parseEventBegin(goldRush)).toEqual({
      id: 7,
      name: { en: "Gold rush", pt: "Corrida do ouro" },
      icon: "game-icons:two-coins",
      color: "#ffd23f",
      sound: "shower",
      text: { en: "{n}: gold falls on the circle, {s}s, {d} away", pt: "{n}: ouro cai no círculo, {s}s" },
      tint: { color: "#000000", alpha: 0.4 },
      compass: true,
    });
  });

  it("leaves out what is missing or not usable", () => {
    expect(parseEventBegin({ i: 3, n: { en: "Storm" }, col: "red", snd: "nope", tint: { c: "#000", a: 0 }, cmp: "yes" })).toEqual({
      id: 3,
      name: { en: "Storm" },
      color: "#ffffff",
      compass: false,
    });
  });

  it("reads a text that is one string as the English one, and keeps a tint below the most", () => {
    const parsed = parseEventBegin({ i: 1, n: "Fog", tx: "{n} {s}", tint: { c: "#112233", a: 5 } })!;
    expect(parsed.name).toEqual({ en: "Fog" });
    expect(parsed.text).toEqual({ en: "{n} {s}" });
    expect(parsed.tint).toEqual({ color: "#112233", alpha: 0.7 });
  });

  it("is null without an instance", () => {
    for (const raw of [null, "x", [], { n: { en: "a" } }, { i: 1.5 }, { i: "7" }]) expect(parseEventBegin(raw)).toBeNull();
  });
});

describe("parseEventEnd", () => {
  it("reads the instance, or null", () => {
    expect(parseEventEnd({ i: 7 })).toBe(7);
    expect(parseEventEnd({})).toBeNull();
    expect(parseEventEnd(7)).toBeNull();
  });
});

describe("looks", () => {
  it("begins, replaces and ends a look without changing the map it was given", () => {
    const empty = noLooks();
    const one = beginLook(empty, look());
    expect(empty.size).toBe(0);
    expect(one.get(7)?.name.en).toBe("Gold rush");
    const replaced = beginLook(one, look({ color: "#000000" }));
    expect(replaced.size).toBe(1);
    expect(replaced.get(7)?.color).toBe("#000000");
    const ended = endLook(replaced, 7);
    expect(ended.size).toBe(0);
    expect(replaced.size).toBe(1);
  });

  it("ending one it does not have gives the same looks", () => {
    const one = beginLook(noLooks(), look());
    expect(endLook(one, 99)).toBe(one);
  });

  it("keeps at most sixteen, dropping the oldest", () => {
    let looks = noLooks();
    for (let id = 1; id <= 20; id++) looks = beginLook(looks, look({ id }));
    expect(looks.size).toBe(16);
    expect(looks.has(1)).toBe(false);
    expect(looks.has(20)).toBe(true);
  });
});

describe("pickLocalized", () => {
  it("chooses the language shown, else English, else any", () => {
    expect(pickLocalized({ en: "Gold", pt: "Ouro" }, "pt")).toBe("Ouro");
    expect(pickLocalized({ en: "Gold" }, "pt")).toBe("Gold");
    expect(pickLocalized({ pt: "Ouro" }, "en")).toBe("Ouro");
    expect(pickLocalized(undefined, "en")).toBe("");
  });
});

describe("fillPlaceholders", () => {
  it("fills the name, the seconds and the distance", () => {
    expect(fillPlaceholders("{n}: {s}s, {d} away", { name: "Gold", seconds: 12, distance: 340 })).toBe("Gold: 12s, 340 away");
  });

  it("takes out what it cannot fill and leaves other braces", () => {
    expect(fillPlaceholders("{n} {d} {hp}% {who} {x}", { name: "Gold", seconds: 1 })).toBe("Gold % {x}");
  });
});

describe("eventBanners", () => {
  const looks = beginLook(noLooks(), parseEventBegin(goldRush)!);

  it("is empty without ev or without looks", () => {
    expect(eventBanners(snapshotWith(undefined), looks, null, "en")).toEqual([]);
    expect(eventBanners(snapshotWith([{ id: 7, phase: "on", msLeft: 1000 }]), noLooks(), null, "en")).toEqual([]);
  });

  it("skips an event whose look it has not got", () => {
    expect(eventBanners(snapshotWith([{ id: 9, phase: "on", msLeft: 1000 }]), looks, null, "en")).toEqual([]);
  });

  it("fills the text, the countdown, and points at the area the short way round", () => {
    const own = snake("me", { x: 1900 - 7.5, y: 500 - 7.5 });
    const snapshot = snapshotWith([{ id: 7, phase: "warning", msLeft: 38_400, area: { position: { x: 100, y: 500 }, radius: 400 } }], [own]);
    const [banner] = eventBanners(snapshot, looks, "me", "en");
    expect(banner).toMatchObject({ id: 7, icon: "game-icons:two-coins", color: "#ffd23f", phase: "warning", seconds: 39, saysSeconds: true });
    expect(banner.text).toBe("Gold rush: gold falls on the circle, 39s, 200 away");
    expect(banner.angle).toBeCloseTo(0);
  });

  it("uses the language shown", () => {
    const snapshot = snapshotWith([{ id: 7, phase: "on", msLeft: 2000 }]);
    expect(eventBanners(snapshot, looks, null, "pt")[0].text).toBe("Corrida do ouro: ouro cai no círculo, 2s");
  });

  it("has no arrow without an area, an own snake or the compass", () => {
    const own = snake("me", { x: 0, y: 0 });
    expect(eventBanners(snapshotWith([{ id: 7, phase: "on", msLeft: 1 }], [own]), looks, "me", "en")[0].angle).toBeUndefined();
    const area = { position: { x: 10, y: 10 }, radius: 50 };
    expect(eventBanners(snapshotWith([{ id: 7, phase: "on", msLeft: 1, area }]), looks, "me", "en")[0].angle).toBeUndefined();
    const plain = beginLook(noLooks(), look());
    expect(eventBanners(snapshotWith([{ id: 7, phase: "on", msLeft: 1, area }], [own]), plain, "me", "en")[0].angle).toBeUndefined();
  });

  it("shows the name without a text, and the fallback without a name", () => {
    const named = beginLook(noLooks(), look());
    expect(eventBanners(snapshotWith([{ id: 7, phase: "on", msLeft: 3000 }]), named, null, "en")[0]).toMatchObject({ text: "Gold rush", saysSeconds: false });
    const nameless = beginLook(noLooks(), look({ name: {} }));
    expect(eventBanners(snapshotWith([{ id: 7, phase: "on", msLeft: 3000 }]), nameless, null, "en", "Event")[0].text).toBe("Event");
  });

  it("shows at most two", () => {
    let many = noLooks();
    for (let id = 1; id <= 3; id++) many = beginLook(many, look({ id }));
    const ev = [1, 2, 3].map((id) => ({ id, phase: "on" as const, msLeft: 1000 }));
    expect(eventBanners(snapshotWith(ev), many, null, "en").map((banner) => banner.id)).toEqual([1, 2]);
  });
});

describe("soundsToPlay", () => {
  it("plays each look's sound once, and again after it ended and began anew", () => {
    const played = new Set<number>();
    const looks = beginLook(noLooks(), look({ sound: "shower" }));
    expect(soundsToPlay(looks, played)).toEqual(["shower"]);
    expect(soundsToPlay(looks, played)).toEqual([]);
    expect(soundsToPlay(endLook(looks, 7), played)).toEqual([]);
    expect(soundsToPlay(looks, played)).toEqual(["shower"]);
  });

  it("plays nothing for a look without a sound", () => {
    expect(soundsToPlay(beginLook(noLooks(), look()), new Set())).toEqual([]);
  });
});
