import { describe, expect, it } from "vitest";
import fixture from "./__fixtures__/gameState.json";
import type { EventLook } from "./customEvents";
import {
  cellDots,
  decodeMinimapGrid,
  freshGrid,
  isMinimapKey,
  MINIMAP_COLORS,
  minimapMarks,
  minimapSize,
  screenRects,
  toMinimap,
  type MinimapInput,
} from "./minimap";
import { parseSnapshot } from "./snapshot";
import type { GameSnapshot, SnakeSnapshot } from "@/types/game";

const room = { width: 6400, height: 3600 };
const size = { width: 96, height: 54 };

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

const snapshotWith = (extra: Partial<GameSnapshot> = {}): GameSnapshot => ({
  room: { guid: "r", ...room },
  snakes: [],
  foods: [],
  shots: [],
  strikes: [],
  boss: null,
  zone: null,
  ...extra,
});

const inputOf = (snapshot: GameSnapshot, extra: Partial<MinimapInput> = {}): MinimapInput => ({
  snapshot,
  crowd: null,
  selfGuid: "me",
  screen: null,
  looks: new Map(),
  ...extra,
});

describe("decodeMinimapGrid", () => {
  it("reads the columns and adds up the steps into cells", () => {
    expect(decodeMinimapGrid([64, 21, 39, 0, 218])).toEqual({ columns: 64, cells: [21, 60, 60, 278] });
  });

  it.each([
    ["nothing", undefined],
    ["not a list", { columns: 64 }],
    ["only the columns", [64]],
    ["columns that are not whole", [64.5, 1]],
    ["too few columns", [1, 3]],
    ["too many columns", [4096, 3]],
    ["a step that is not a number", [64, "3"]],
    ["a step back", [64, 3, -1]],
    ["a step that is not whole", [64, 1.5]],
  ])("is nothing for %s", (_, raw) => {
    expect(decodeMinimapGrid(raw)).toBeNull();
  });

  it("does not read a list longer than a room sends", () => {
    expect(decodeMinimapGrid([64, ...new Array(2000).fill(1)])).toBeNull();
  });
});

describe("freshGrid", () => {
  const kept = { grid: { columns: 64, cells: [1] }, at: 10_000 };

  it("gives the list while it is recent", () => expect(freshGrid(kept, 11_500)).toBe(kept.grid));
  it("gives nothing once it is stale: a room that stopped saying has no news", () => expect(freshGrid(kept, 14_000)).toBeNull());
  it("gives nothing when none was heard", () => expect(freshGrid(null, 0)).toBeNull());
});

describe("minimapSize", () => {
  it("keeps the shape of the room, the longer side as asked", () => {
    expect(minimapSize({ width: 5760, height: 3240 })).toEqual({ width: 96, height: 54 });
    expect(minimapSize({ width: 2280, height: 1320 })).toEqual({ width: 96, height: 56 });
    expect(minimapSize({ width: 1000, height: 4000 }, 80)).toEqual({ width: 20, height: 80 });
  });

  it("is never flat", () => expect(minimapSize({ width: 100000, height: 10 }).height).toBe(1));
  it("has a size while the room is not known", () => expect(minimapSize(null)).toEqual({ width: 96, height: 54 }));
});

describe("toMinimap", () => {
  it("scales a place of the world", () => expect(toMinimap({ x: 3200, y: 1800 }, room, size)).toEqual({ x: 48, y: 27 }));

  it("wraps a place past an edge to the other side", () => {
    expect(toMinimap({ x: 6400 + 3200, y: -1800 }, room, size)).toEqual({ x: 48, y: 27 });
  });
});

describe("cellDots", () => {
  it("puts a dot in the middle of its cell", () => {
    // 64 columns over 6400: a cell is 100 across. Cell 1 * 64 + 2 is column 2, row 1: its middle is (250, 150).
    const [dot] = cellDots({ columns: 64, cells: [66] }, room, size);

    expect(dot.x).toBeCloseTo((250 * 96) / 6400);
    expect(dot.y).toBeCloseTo((150 * 54) / 3600);
  });

  it("makes a dot for each head, two in a cell too", () => {
    expect(cellDots({ columns: 64, cells: [5, 5, 9] }, room, size)).toHaveLength(3);
  });

  it("leaves out a cell below the room", () => {
    expect(cellDots({ columns: 64, cells: [64 * 36] }, room, size)).toEqual([]);
  });
});

describe("screenRects", () => {
  it("is one rectangle where the screen is inside the room", () => {
    const [rect, ...rest] = screenRects({ origin: { x: 640, y: 360 }, size: { width: 1280, height: 720 } }, room, size);

    expect(rest).toEqual([]);
    expect(rect.x).toBeCloseTo(9.6);
    expect(rect.y).toBeCloseTo(5.4);
    expect(rect.width).toBeCloseTo(19.2);
    expect(rect.height).toBeCloseTo(10.8);
  });

  it("is two where the screen goes over the right edge, one on each side", () => {
    const rects = screenRects({ origin: { x: 6000, y: 0 }, size: { width: 1000, height: 720 } }, room, size);

    expect(rects).toHaveLength(2);
    expect(rects[0].x + rects[0].width).toBeCloseTo(96);
    expect(rects[1].x).toBe(0);
    expect(rects[0].width + rects[1].width).toBeCloseTo((1000 * 96) / 6400);
  });

  it("is four over a corner", () => {
    expect(screenRects({ origin: { x: 6000, y: 3300 }, size: { width: 1000, height: 720 } }, room, size)).toHaveLength(4);
  });

  it("is the whole map when the screen is as big as the room", () => {
    expect(screenRects({ origin: { x: -100, y: 5 }, size: { width: 7000, height: 4000 } }, room, size)).toEqual([{ x: 0, y: 0, width: 96, height: 54 }]);
  });

  it("starts from where the screen is when it is left of the room", () => {
    const [rect] = screenRects({ origin: { x: -100, y: 0 }, size: { width: 200, height: 100 } }, room, size);

    expect(rect.x).toBeCloseTo(((6400 - 100) * 96) / 6400);
  });
});

describe("minimapMarks", () => {
  it("is nothing for a room that has no size", () => {
    expect(minimapMarks(inputOf(snapshotWith({ room: { guid: null, width: 0, height: 0 } })), size)).toEqual([]);
  });

  it("marks the own snake, and only while it is alive", () => {
    const alive = snapshotWith({ snakes: [snake("me", { x: 3200, y: 1800 })] });
    const dead = snapshotWith({ snakes: [snake("me", { x: 3200, y: 1800 }, false)] });

    expect(minimapMarks(inputOf(alive), size)).toEqual([{ kind: "self", x: 48, y: 27 }]);
    expect(minimapMarks(inputOf(dead), size)).toEqual([]);
  });

  it("shows no other snake of the snapshot: the others are the crowd, the same dot for all", () => {
    const snapshot = snapshotWith({ snakes: [snake("me", { x: 100, y: 100 }), snake("them", { x: 3200, y: 1800 })] });

    const kinds = minimapMarks(inputOf(snapshot, { crowd: { columns: 64, cells: [5, 70] } }), size).map((mark) => mark.kind);

    expect(kinds.filter((kind) => kind === "dot")).toHaveLength(2);
    expect(kinds.filter((kind) => kind === "self")).toHaveLength(1);
  });

  it("draws the crowd as dots whatever kind of snake they are: nothing but a place", () => {
    const marks = minimapMarks(inputOf(snapshotWith(), { crowd: { columns: 64, cells: [1, 2, 3] } }), size);

    expect(marks.every((mark) => mark.kind === "dot" && Object.keys(mark).sort().join() === "kind,x,y")).toBe(true);
  });

  it("marks the vault, the boss and each prize with their places", () => {
    const snapshot = snapshotWith({
      vault: { guid: "v", position: { x: 640, y: 360 }, size: 100, hpRatio: 1, msLeft: 1000 },
      boss: { guid: "b", position: { x: 1280, y: 720 }, size: 100, hpRatio: 1, angle: 0, arms: 4 },
      foods: [
        { guid: "a", kind: "normal", position: { x: 5, y: 5 }, color: { fillColor: "#fff", border: "#fff" }, value: 1 },
        { guid: "p", kind: "prize", position: { x: 3200, y: 1800 }, color: { fillColor: "#fff", border: "#fff" }, value: 20 },
      ],
    });

    const spots = minimapMarks(inputOf(snapshot), size).filter((mark) => mark.kind === "spot");

    expect(spots).toEqual([
      { kind: "spot", what: "vault", x: 9.6, y: 5.4 },
      { kind: "spot", what: "boss", x: 19.2, y: 10.8 },
      { kind: "spot", what: "prize", x: 48, y: 27 },
    ]);
  });

  it("marks the wanted snake while it lives, wherever it is, and not one that died", () => {
    const base = { bounty: { guid: "w", msLeft: 5000, rewardMass: 30 } };
    const living = snapshotWith({ ...base, snakes: [snake("w", { x: 640, y: 360 })] });
    const dead = snapshotWith({ ...base, snakes: [snake("w", { x: 640, y: 360 }, false)] });

    expect(minimapMarks(inputOf(living), size)).toContainEqual({ kind: "spot", what: "wanted", x: 9.6, y: 5.4 });
    expect(minimapMarks(inputOf(dead), size).some((mark) => mark.kind === "spot")).toBe(false);
  });

  it("shows a closing zone as its circle now and a dashed one where it will close", () => {
    const zone = { position: { x: 3200, y: 1800 }, radius: 1500, finalRadius: 800, phase: "closing" as const, msLeft: 4000 };

    const areas = minimapMarks(inputOf(snapshotWith({ zone })), size).filter((mark) => mark.kind === "area");

    expect(areas).toEqual([
      { kind: "area", x: 48, y: 27, r: 22.5, color: MINIMAP_COLORS.zone, filled: true, dashed: false },
      { kind: "area", x: 48, y: 27, r: 12, color: MINIMAP_COLORS.zone, filled: false, dashed: true },
    ]);
  });

  it("shows only where the zone will close to while it warns, since it covers the whole room until then", () => {
    const zone = { position: { x: 3200, y: 1800 }, radius: 99999, finalRadius: 800, phase: "warning" as const, msLeft: 4000 };

    const areas = minimapMarks(inputOf(snapshotWith({ zone })), size).filter((mark) => mark.kind === "area");

    expect(areas).toEqual([{ kind: "area", x: 48, y: 27, r: 12, color: MINIMAP_COLORS.zone, filled: false, dashed: true }]);
  });

  it("shows a holding zone as one filled circle", () => {
    const zone = { position: { x: 3200, y: 1800 }, radius: 800, finalRadius: 800, phase: "holding" as const, msLeft: 4000 };

    const areas = minimapMarks(inputOf(snapshotWith({ zone })), size).filter((mark) => mark.kind === "area");

    expect(areas).toHaveLength(1);
    expect(areas[0]).toMatchObject({ filled: true, dashed: false });
  });

  it("draws a circle that goes over the edge again on the side it comes back on", () => {
    const zone = { position: { x: 100, y: 1800 }, radius: 800, finalRadius: 800, phase: "holding" as const, msLeft: 1 };

    const areas = minimapMarks(inputOf(snapshotWith({ zone })), size).filter((mark) => mark.kind === "area");

    expect(areas.map((area) => area.kind === "area" && Math.round(area.x))).toEqual([2, 98]);
  });

  it("colours a running custom event by its look, and shows it dashed while it only warns", () => {
    const looks = new Map<number, EventLook>([[7, { id: 7, name: {}, color: "#ff00aa", compass: false }]]);
    const ev: GameSnapshot["ev"] = [
      { id: 7, phase: "warning", msLeft: 1000, area: { position: { x: 3200, y: 1800 }, radius: 640 } },
      { id: 8, phase: "on", msLeft: 1000, area: { position: { x: 1600, y: 900 }, radius: 640 } },
      { id: 9, phase: "on", msLeft: 1000 },
    ];

    const areas = minimapMarks(inputOf(snapshotWith({ ev }), { looks }), size).filter((mark) => mark.kind === "area");

    expect(areas).toEqual([
      { kind: "area", x: 48, y: 27, r: 9.6, color: "#ff00aa", filled: false, dashed: true },
      { kind: "area", x: 24, y: 13.5, r: 9.6, color: MINIMAP_COLORS.event, filled: true, dashed: false },
    ]);
  });

  it("paints in order: the areas, the crowd, the screen, the places, and the own snake last", () => {
    const snapshot = snapshotWith({
      snakes: [snake("me", { x: 3200, y: 1800 })],
      zone: { position: { x: 3200, y: 1800 }, radius: 800, finalRadius: 800, phase: "holding", msLeft: 1 },
      vault: { guid: "v", position: { x: 640, y: 360 }, size: 100, hpRatio: 1, msLeft: 1000 },
    });

    const kinds = minimapMarks(inputOf(snapshot, { crowd: { columns: 64, cells: [5] }, screen: { origin: { x: 0, y: 0 }, size: { width: 100, height: 100 } } }), size).map((mark) => mark.kind);

    expect(kinds).toEqual(["area", "dot", "screen", "spot", "self"]);
  });
});

describe("a snapshot with the list", () => {
  it("is read into the grid, and one without it has none", () => {
    const raw = { ...(JSON.parse(JSON.stringify(fixture)) as object), mm: [64, 3, 4] };

    expect(parseSnapshot(raw)!.minimap).toEqual({ columns: 64, cells: [3, 7] });
    expect("minimap" in parseSnapshot(fixture)!).toBe(false);
  });

  it("ignores a list that is not one", () => {
    const raw = { ...(JSON.parse(JSON.stringify(fixture)) as object), mm: "no" };

    expect("minimap" in parseSnapshot(raw)!).toBe(false);
  });
});

describe("isMinimapKey", () => {
  it("is the M key", () => expect(isMinimapKey({ code: "KeyM" })).toBe(true));
  it("is no other key", () => expect(isMinimapKey({ code: "KeyN" })).toBe(false));
  it("is not a key held down", () => expect(isMinimapKey({ code: "KeyM", repeat: true })).toBe(false));
  it("is not M with ctrl, alt, meta or shift", () => {
    for (const key of ["ctrlKey", "altKey", "metaKey", "shiftKey"]) expect(isMinimapKey({ code: "KeyM", [key]: true })).toBe(false);
  });
  it("is not M typed in a field", () => {
    expect(isMinimapKey({ code: "KeyM", target: { tagName: "INPUT" } })).toBe(false);
    expect(isMinimapKey({ code: "KeyM", target: { tagName: "TEXTAREA" } })).toBe(false);
    expect(isMinimapKey({ code: "KeyM", target: { tagName: "DIV", isContentEditable: true } })).toBe(false);
    expect(isMinimapKey({ code: "KeyM", target: { tagName: "CANVAS" } })).toBe(true);
  });
});
