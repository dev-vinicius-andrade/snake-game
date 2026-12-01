import { describe, expect, it } from "vitest";
import type { EnemyList, GameSnapshot } from "@/types/game";
import { parseSnapshot } from "./snapshot";
import { blendSnapshots } from "@/render/snapshotBuffer";
import { SILENT_SNAPSHOTS, SwarmKeeper, blendEnemies, enemyHealth, enemyHeading, enemyKind, enemyWasHit, parseEnemies } from "./swarm";

const room = { width: 2280, height: 1320 };
const full = 15 << 3;

/** The flat list the server sends for these enemies: [id, x, y, look] each, ids going up. */
function wire(...enemies: Array<[number, number, number, number?]>): number[] {
  let previous = 0;
  return enemies.flatMap(([id, x, y, look]) => {
    const entry = [id - previous, x, y, look ?? full];
    previous = id;
    return entry;
  });
}

const ids = (list: EnemyList | undefined) => Array.from(list?.ids.subarray(0, list.count) ?? []);
const xs = (list: EnemyList | undefined) => Array.from(list?.xs.subarray(0, list.count) ?? []);

describe("parseEnemies", () => {
  it("reads four whole numbers an enemy, the ids from their differences", () => {
    const list = parseEnemies([3, 100, 200, full, 2, 150, 250, full | (4 << 7)]);

    expect(ids(list)).toEqual([3, 5]);
    expect(xs(list)).toEqual([100, 150]);
    expect(Array.from(list!.ys.subarray(0, 2))).toEqual([200, 250]);
    expect(enemyHeading(list!.looks[1])).toBeCloseTo(Math.PI / 2);
  });

  it("is nothing when the snapshot has no list, as in any room but a survival one", () => {
    expect(parseEnemies(undefined)).toBeUndefined();
    expect(parseEnemies({ x: 1 })).toBeUndefined();
  });

  it("skips what is not a number and ids that do not go up, and leaves a broken tail", () => {
    const list = parseEnemies([1, 10, 10, 0, 1, "x", 10, 0, 0, 30, 30, 0, 1, 40, 40]);

    expect(ids(list)).toEqual([1]);
  });
});

describe("the look of an enemy", () => {
  it("unpacks kind, health, heading and hit", () => {
    const look = 0 | (8 << 3) | (12 << 7) | (1 << 11);

    expect(enemyKind(look)).toBe("mite");
    expect(enemyHealth(look)).toBeCloseTo(8 / 15);
    expect(enemyHeading(look)).toBeCloseTo((3 * Math.PI) / 2);
    expect(enemyWasHit(look)).toBe(true);
    expect(enemyKind(5)).toBe("unknown");
  });
});

describe("SwarmKeeper", () => {
  it("keeps the half of the swarm a snapshot leaves out", () => {
    const keeper = new SwarmKeeper();

    keeper.observe(parseEnemies(wire([1, 100, 100], [3, 300, 300])), room);
    const kept = keeper.observe(parseEnemies(wire([2, 200, 200], [4, 400, 400])), room);

    expect(ids(kept)).toEqual([1, 2, 3, 4]);
  });

  it(`drops an enemy after ${SILENT_SNAPSHOTS} snapshots with no word of it`, () => {
    const keeper = new SwarmKeeper();
    keeper.observe(parseEnemies(wire([1, 100, 100], [2, 200, 200])), room);

    for (let snapshot = 1; snapshot < SILENT_SNAPSHOTS; snapshot++) expect(ids(keeper.observe(parseEnemies(wire([2, 200, 200])), room))).toEqual([1, 2]);
    expect(ids(keeper.observe(parseEnemies(wire([2, 200, 200])), room))).toEqual([2]);
  });

  it("carries an enemy that was not told of along its last motion, for a moment only", () => {
    const keeper = new SwarmKeeper();
    keeper.observe(parseEnemies(wire([1, 100, 100])), room);
    keeper.observe(parseEnemies([]), room);
    keeper.observe(parseEnemies(wire([1, 120, 100])), room);

    expect(xs(keeper.observe(parseEnemies([]), room))).toEqual([130]);
    expect(xs(keeper.observe(parseEnemies([]), room))).toEqual([140]);
    expect(xs(keeper.observe(parseEnemies([]), room))).toEqual([140]);
  });

  it("measures the motion the short way round the wrap", () => {
    const keeper = new SwarmKeeper();
    keeper.observe(parseEnemies(wire([1, 2275, 100])), room);
    keeper.observe(parseEnemies(wire([1, 5, 100])), room);

    expect(xs(keeper.observe(parseEnemies([]), room))).toEqual([15]);
  });

  it("says nothing of a swarm before it heard of one, so a normal room has none", () => {
    const keeper = new SwarmKeeper();

    expect(keeper.observe(undefined, room)).toBeUndefined();
    keeper.observe(parseEnemies(wire([1, 100, 100])), room);
    expect(keeper.observe(undefined, room)?.count).toBe(1);
  });

  it("forgets everything when cleared", () => {
    const keeper = new SwarmKeeper();
    keeper.observe(parseEnemies(wire([1, 100, 100])), room);

    keeper.clear();

    expect(keeper.observe(undefined, room)).toBeUndefined();
  });

  it("keeps a swarm bigger than any before", () => {
    const keeper = new SwarmKeeper();
    const many = Array.from({ length: 300 }, (_, index) => [index + 1, index, index] as [number, number, number]);

    expect(keeper.observe(parseEnemies(wire(...many)), room)?.count).toBe(300);
  });
});

describe("parseSnapshot and the swarm", () => {
  const raw = (en?: unknown) => ({ room: { guid: "r", width: 2280, height: 1320 }, snakes: [], shots: [], ...(en === undefined ? {} : { en }) });

  it("reads en into the enemies of the snapshot", () => {
    expect(ids(parseSnapshot(raw(wire([7, 10, 20])))!.enemies)).toEqual([7]);
  });

  it("a snapshot without en has no enemies at all, as before", () => {
    expect(parseSnapshot(raw())).not.toHaveProperty("enemies");
  });

  it("with a keeper, the enemies are all the ones kept", () => {
    const keeper = new SwarmKeeper();
    parseSnapshot(raw(wire([1, 10, 20])), undefined, keeper);

    expect(ids(parseSnapshot(raw(wire([2, 30, 40])), undefined, keeper)!.enemies)).toEqual([1, 2]);
  });
});

describe("blending the swarm", () => {
  it("moves an enemy in both snapshots part of the way, the short way round", () => {
    const blended = blendEnemies(parseEnemies(wire([1, 2270, 100], [2, 50, 50])), parseEnemies(wire([1, 10, 100], [3, 70, 70])), 0.5, room);

    expect(ids(blended)).toEqual([1, 3]);
    expect(xs(blended)).toEqual([0, 70]);
  });

  it("blendSnapshots blends the enemies with the rest", () => {
    const snapshot = (x: number): GameSnapshot => ({
      room: { guid: "r", ...room }, snakes: [], foods: [], shots: [], strikes: [], boss: null, zone: null, enemies: parseEnemies(wire([1, x, 100])),
    });

    expect(xs(blendSnapshots(snapshot(100), snapshot(200), 0.25).enemies)).toEqual([125]);
  });
});
