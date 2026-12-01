import type { EnemyList, RoomDimensions } from "@/types/game";

/**
 * The swarm of a survival room (docs/SURVIVAL_MODE.md, section 6). The server sends the enemies near the screen as one flat list `en`,
 * four whole numbers each: the id less the one before, x and y of the middle, and one number for the look (kind, health, heading, hit).
 * Not every enemy is in every snapshot (half of those on the screen go in each, those in the margin every fourth), and none is ever said
 * to be gone: a client keeps an enemy until it has gone unmentioned for {@link SILENT_SNAPSHOTS} snapshots.
 */

/** Snapshots without word of an enemy after which it is dropped: about 167 ms at 30 a second. */
export const SILENT_SNAPSHOTS = 5;

/** An enemy not heard of is carried on along its last motion for at most this many snapshots, then waits where it got to. */
const MAX_GUESSED_SNAPSHOTS = 2;

/** The kinds of enemy, by the number the server packs into the look. */
export const ENEMY_KINDS = ["mite"] as const;
export type EnemyKind = (typeof ENEMY_KINDS)[number] | "unknown";

export const enemyKind = (look: number): EnemyKind => ENEMY_KINDS[look & 7] ?? "unknown";
/** Hit points left, 0..1. */
export const enemyHealth = (look: number): number => ((look >> 3) & 15) / 15;
/** The heading in radians: 0 is right, turning clockwise on the screen. */
export const enemyHeading = (look: number): number => (((look >> 7) & 15) * Math.PI) / 8;
export const enemyWasHit = (look: number): boolean => ((look >> 11) & 1) === 1;

export function emptyEnemies(capacity = 0): EnemyList {
  return { count: 0, ids: new Int32Array(capacity), xs: new Float32Array(capacity), ys: new Float32Array(capacity), looks: new Int32Array(capacity) };
}

const isWhole = (value: unknown): value is number => typeof value === "number" && Number.isFinite(value);

/**
 * Reads `en`. Undefined when it is not there (any room but a survival one, or a server from before), so a snapshot without it says
 * nothing of the swarm. An entry with something that is not a number is skipped; ids that do not go up are dropped.
 */
export function parseEnemies(raw: unknown): EnemyList | undefined {
  if (!Array.isArray(raw)) return undefined;
  const list = emptyEnemies(Math.floor(raw.length / 4));
  let id = 0;
  let last = 0;
  for (let index = 0; index + 3 < raw.length; index += 4) {
    const delta: unknown = raw[index];
    const x: unknown = raw[index + 1];
    const y: unknown = raw[index + 2];
    const look: unknown = raw[index + 3];
    if (!isWhole(delta) || !isWhole(x) || !isWhole(y) || !isWhole(look)) continue;
    id += delta;
    if (id <= last) continue;
    last = id;
    const at = list.count++;
    list.ids[at] = id;
    list.xs[at] = x;
    list.ys[at] = y;
    list.looks[at] = look;
  }
  return list;
}

const shortest = (delta: number, size: number) => (delta > size / 2 ? delta - size : delta < -size / 2 ? delta + size : delta);
const wrap = (value: number, size: number) => ((value % size) + size) % size;

/**
 * What a connection keeps of the swarm between snapshots: every enemy it was told of lately, where it was last heard and how it was
 * moving. {@link SwarmKeeper.observe} takes the enemies of a snapshot and gives back all the ones kept, in the order of their ids,
 * those not in the snapshot carried on along their motion for a moment, so half of them moving at each snapshot does not look like a
 * stutter. The arrays grow with the swarm and are kept: an observation makes no object per enemy.
 */
export class SwarmKeeper {
  private snapshotIndex = 0;
  private heardAny = false;
  private kept = new Keep(0);
  private spare = new Keep(0);

  /** Takes the enemies of the next snapshot (undefined: it says nothing of them) and gives back the ones kept, or undefined before any. */
  observe(heard: EnemyList | undefined, room: RoomDimensions): EnemyList | undefined {
    this.snapshotIndex++;
    if (heard) this.heardAny = true;
    if (!this.heardAny) return undefined;
    this.merge(heard ?? emptyEnemies(), room);
    return this.shown(room);
  }

  clear() {
    this.snapshotIndex = 0;
    this.heardAny = false;
    this.kept = new Keep(0);
    this.spare = new Keep(0);
  }

  /** Walks the kept enemies and the heard ones together, both in the order of their ids, into the other set of arrays. */
  private merge(heard: EnemyList, room: RoomDimensions) {
    const from = this.kept;
    const into = this.spare.ensure(from.count + heard.count);
    into.count = 0;
    let old = 0;
    let fresh = 0;
    while (old < from.count || fresh < heard.count) {
      const oldId = old < from.count ? from.ids[old] : Number.MAX_SAFE_INTEGER;
      const freshId = fresh < heard.count ? heard.ids[fresh] : Number.MAX_SAFE_INTEGER;
      if (freshId < oldId) into.addNew(heard, fresh++, this.snapshotIndex);
      else if (oldId < freshId) {
        if (this.snapshotIndex - from.heardAt[old] < SILENT_SNAPSHOTS) into.copy(from, old);
        old++;
      } else into.addHeard(from, old++, heard, fresh++, this.snapshotIndex, room);
    }
    this.spare = from;
    this.kept = into;
  }

  private shown(room: RoomDimensions): EnemyList {
    const kept = this.kept;
    const list = emptyEnemies(kept.count);
    list.count = kept.count;
    for (let index = 0; index < kept.count; index++) {
      const guessed = Math.min(MAX_GUESSED_SNAPSHOTS, this.snapshotIndex - kept.heardAt[index]);
      list.ids[index] = kept.ids[index];
      list.xs[index] = wrap(kept.xs[index] + kept.vxs[index] * guessed, room.width);
      list.ys[index] = wrap(kept.ys[index] + kept.vys[index] * guessed, room.height);
      list.looks[index] = kept.looks[index];
    }
    return list;
  }
}

/** The arrays of the kept enemies: where each was last heard, its motion a snapshot, and when it was heard. */
class Keep {
  count = 0;
  ids: Int32Array;
  xs: Float32Array;
  ys: Float32Array;
  vxs: Float32Array;
  vys: Float32Array;
  looks: Int32Array;
  heardAt: Int32Array;

  constructor(capacity: number) {
    this.ids = new Int32Array(capacity);
    this.xs = new Float32Array(capacity);
    this.ys = new Float32Array(capacity);
    this.vxs = new Float32Array(capacity);
    this.vys = new Float32Array(capacity);
    this.looks = new Int32Array(capacity);
    this.heardAt = new Int32Array(capacity);
  }

  ensure(capacity: number): Keep {
    return this.ids.length >= capacity ? this : new Keep(Math.max(capacity, this.ids.length * 2, 16));
  }

  private put(id: number, x: number, y: number, vx: number, vy: number, look: number, heardAt: number) {
    const at = this.count++;
    this.ids[at] = id;
    this.xs[at] = x;
    this.ys[at] = y;
    this.vxs[at] = vx;
    this.vys[at] = vy;
    this.looks[at] = look;
    this.heardAt[at] = heardAt;
  }

  addNew(heard: EnemyList, index: number, now: number) {
    this.put(heard.ids[index], heard.xs[index], heard.ys[index], 0, 0, heard.looks[index], now);
  }

  copy(from: Keep, index: number) {
    this.put(from.ids[index], from.xs[index], from.ys[index], from.vxs[index], from.vys[index], from.looks[index], from.heardAt[index]);
  }

  /** Heard again: its motion a snapshot is the way it went since it was last heard, the short way round the wrap. */
  addHeard(from: Keep, old: number, heard: EnemyList, fresh: number, now: number, room: RoomDimensions) {
    const gap = Math.max(1, now - from.heardAt[old]);
    const vx = shortest(heard.xs[fresh] - from.xs[old], room.width) / gap;
    const vy = shortest(heard.ys[fresh] - from.ys[old], room.height) / gap;
    this.put(heard.ids[fresh], heard.xs[fresh], heard.ys[fresh], vx, vy, heard.looks[fresh], now);
  }
}

/**
 * The swarm part of the way (0..1) from one snapshot to the next: an enemy in both is moved, the short way round the wrap; one only in
 * the newer is where it is. Both lists are in the order of their ids, so it is one walk through them, with no map.
 */
export function blendEnemies(from: EnemyList | undefined, to: EnemyList | undefined, t: number, room: RoomDimensions): EnemyList | undefined {
  if (!to || !from || from.count === 0) return to;
  const list = emptyEnemies(to.count);
  list.count = to.count;
  let old = 0;
  for (let index = 0; index < to.count; index++) {
    const id = to.ids[index];
    while (old < from.count && from.ids[old] < id) old++;
    list.ids[index] = id;
    list.looks[index] = to.looks[index];
    if (old < from.count && from.ids[old] === id) {
      list.xs[index] = wrap(from.xs[old] + shortest(to.xs[index] - from.xs[old], room.width) * t, room.width);
      list.ys[index] = wrap(from.ys[old] + shortest(to.ys[index] - from.ys[old], room.height) * t, room.height);
    } else {
      list.xs[index] = to.xs[index];
      list.ys[index] = to.ys[index];
    }
  }
  return list;
}
