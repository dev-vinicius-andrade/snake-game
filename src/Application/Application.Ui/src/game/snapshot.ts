import type {
  AbilitySnapshot,
  FoodSnapshot,
  GameColor,
  GamePoint,
  BossSnapshot,
  VaultSnapshot,
  BountySnapshot,
  GameSnapshot,
  LeaderboardEntry,
  MazeSnapshot,
  MineSnapshot,
  PowerUpSnapshot,
  RoomDimensions,
  ShotSnapshot,
  SnakeDirection,
  SnakeSnapshot,
  StrikeSnapshot,
  ZoneSnapshot,
  CustomEventSnapshot,
  MinimapGrid,
} from "@/types/game";
import { MAX_CELLS, MAX_CORRIDOR, MIN_CELLS, MIN_CORRIDOR } from "./maze";
import { decodeMinimapGrid } from "./minimap";
import { parseEnemies, type SwarmKeeper } from "./swarm";
import { parseTally, type LifeTally } from "./lifeTally";

type Dictionary = Record<string, unknown>;

const DEFAULT_COLOR: GameColor = { fillColor: "#ffffff", border: "#000000" };
const DIRECTIONS: readonly SnakeDirection[] = ["left", "up", "right", "down", "angular"];

const isDictionary = (value: unknown): value is Dictionary =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isFinite = (value: unknown): value is number => typeof value === "number" && Number.isFinite(value);
const asString = (value: unknown): string | undefined => (typeof value === "string" ? value : undefined);

function parseDirection(raw: unknown): SnakeDirection {
  return DIRECTIONS.find((direction) => direction === raw) ?? "right";
}

const clamp01 = (value: number) => Math.min(1, Math.max(0, value));
const asList = (value: unknown): unknown[] => (Array.isArray(value) ? value : []);

/**
 * The path comes in tenths of a unit as one flat list: x0, y0 of the tail, then the step (dx, dy) from each segment to the next.
 * A pair with something that is not a number is dropped, and the next step goes on from the segment before it.
 */
function parsePath(raw: unknown): GamePoint[] {
  const flat = asList(raw);
  const points: GamePoint[] = [];
  let x = 0;
  let y = 0;
  for (let index = 0; index + 1 < flat.length; index += 2) {
    const dx = flat[index];
    const dy = flat[index + 1];
    if (!isFinite(dx) || !isFinite(dy)) continue;
    x += dx;
    y += dy;
    points.push({ x: x / 10, y: y / 10 });
  }
  return points;
}

/** The server sends one colour; the client keeps the fill and border pair it draws with. */
function parseSingleColor(raw: unknown): GameColor {
  const color = asString(raw);
  return color ? { fillColor: color, border: color } : { ...DEFAULT_COLOR };
}

/** The tier of each perk: one for each, the first when it says nothing or something that is not a tier from 1 to 10. */
function parseTiers(raw: unknown, count: number): number[] {
  const sent = asList(raw);
  return Array.from({ length: count }, (_, index) => {
    const tier = sent[index];
    return isFinite(tier) && Number.isInteger(tier) && tier >= 1 && tier <= 10 ? tier : 1;
  });
}

/** The cooldown perks: one per perk id, with the times that are not a whole number of milliseconds from zero up made safe. */
function parseAbilities(raw: unknown): AbilitySnapshot[] | undefined {
  const abilities = asList(raw)
    .filter(isDictionary)
    .flatMap((entry) =>
      typeof entry.id === "string"
        ? [{ id: entry.id, readyMs: isFinite(entry.r) ? Math.max(0, entry.r) : 0, activeMs: isFinite(entry.a) ? Math.max(0, entry.a) : 0 }]
        : []
    );
  return abilities.length > 0 ? abilities : undefined;
}

/** The power-ups (`pu`): the effect (`e`) and the milliseconds left (`t`). One without an effect, or with no time left, is dropped. */
function parsePowerUps(raw: unknown): PowerUpSnapshot[] | undefined {
  const powerUps = asList(raw)
    .filter(isDictionary)
    .flatMap((entry) => (typeof entry.e === "string" && entry.e !== "" && isFinite(entry.t) && entry.t > 0 ? [{ effect: entry.e, msLeft: entry.t }] : []));
  return powerUps.length > 0 ? powerUps : undefined;
}

/**
 * What the server last said of each snake in what seldom changes (`id`, `name`, `color`, `direction`, `perks`, `pt`, `skin`, `glow`, `wears`), by the guid of
 * the snake. The server sends those when a snake comes into the snapshots and when one changes (`snakeChanges` in `SetView` asks for
 * it); in between a snake comes without them, which shows in that it has no `id`.
 */
export type SnakesHeard = Map<string, Record<string, unknown>>;

/**
 * Where to read what seldom changes of a snake: the snake itself when it says it, which is then kept, else what was kept of it.
 * A snake that comes without and was never heard of is read as it is: drawn with no name and the plain colour until the server says.
 */
function aboutOf(player: Dictionary, heard: SnakesHeard | undefined, seen: Set<string> | undefined): Dictionary {
  const guid = asString(player.guid);
  if (!heard || guid === undefined) return player;
  seen?.add(guid);
  if (typeof player.id === "string") {
    heard.set(guid, player);
    return player;
  }
  return heard.get(guid) ?? player;
}

/** The most ids read of what a snake wears besides its skin and glow: there are few kinds. */
const MAX_WEARS = 8;

/** What else a snake wears, sent as ids separated by commas. Nothing for none, or for something that is not a text. */
function parseWears(raw: unknown): string[] | undefined {
  if (typeof raw !== "string" || raw === "") return undefined;
  const ids = raw.split(",").filter((id) => id !== "").slice(0, MAX_WEARS);
  return ids.length > 0 ? ids : undefined;
}

function parseSnake(player: unknown, heard?: SnakesHeard, seen?: Set<string>): SnakeSnapshot | null {
  if (!isDictionary(player)) return null;
  const about = aboutOf(player, heard, seen);
  const path = parsePath(player.pd);
  if (path.length === 0) return null;
  const perks = asList(about.perks).filter((perk): perk is string => typeof perk === "string");
  return {
    guid: asString(player.guid) ?? "",
    connectionId: asString(about.id) ?? "",
    name: asString(about.name) ?? "",
    head: path[path.length - 1],
    path,
    isAlive: player.dead !== true,
    isBoosting: player.boost === true,
    perks,
    perkTiers: parseTiers(about.pt, perks.length),
    autoFire: player.autoFire === true,
    foodsEaten: isFinite(player.foodsEaten) ? player.foodsEaten : 0,
    score: isFinite(player.score) ? player.score : 0,
    color: parseSingleColor(about.color),
    direction: parseDirection(about.direction),
    widthScale: isFinite(player.w) && player.w > 100 ? player.w / 100 : 1,
    lives: isFinite(player.lives) && player.lives > 0 ? Math.floor(player.lives) : 0,
    protectedMs: isFinite(player.prot) && player.prot > 0 ? player.prot : 0,
    abilities: parseAbilities(player.ab),
    powerUps: parsePowerUps(player.pu),
    skin: asString(about.skin) || undefined,
    glow: asString(about.glow) || undefined,
    wears: parseWears(about.wears),
    deathReport: parseDeathReport(player.dr),
  };
}

/** The collision that killed a snake, sent only to the dying player for itself. */
function parseDeathReport(raw: unknown): import("@/types/game").DeathReportSnapshot | undefined {
  if (!isDictionary(raw)) return undefined;
  const myHead = isDictionary(raw.myHead) && isFinite(raw.myHead.x) && isFinite(raw.myHead.y) ? { x: raw.myHead.x, y: raw.myHead.y } : undefined;
  const theirSeg = isDictionary(raw.theirSeg) && isFinite(raw.theirSeg.x) && isFinite(raw.theirSeg.y) ? { x: raw.theirSeg.x, y: raw.theirSeg.y } : undefined;
  if (!myHead || !theirSeg) return undefined;
  return {
    dir: parseDirection(raw.dir),
    myMass: isFinite(raw.myMass) ? raw.myMass : 0,
    myWidth: isFinite(raw.myWidth) ? raw.myWidth : 1,
    myHead,
    theirMass: isFinite(raw.theirMass) ? raw.theirMass : 0,
    theirWidth: isFinite(raw.theirWidth) ? raw.theirWidth : 1,
    theirSeg,
    headHit: raw.headHit === true || undefined,
  };
}

/** Food has no identity on the wire; the place it lies at is what tells two apart. */
function parseFood(food: unknown): FoodSnapshot | null {
  if (!isDictionary(food) || !isFinite(food.x) || !isFinite(food.y)) return null;
  return {
    guid: `${food.x},${food.y}`,
    kind: food.k === 1 ? "prize" : "normal",
    position: { x: food.x, y: food.y },
    color: parseSingleColor(food.c),
    value: isFinite(food.v) && food.v > 0 ? food.v : 1,
  };
}

function parseShot(shot: unknown): ShotSnapshot | null {
  if (!isDictionary(shot) || !isFinite(shot.x) || !isFinite(shot.y)) return null;
  return {
    guid: asString(shot.guid) ?? `${shot.x},${shot.y}`,
    position: { x: shot.x, y: shot.y },
    size: isFinite(shot.size) ? shot.size : 0,
    ownerGuid: asString(shot.owner),
  };
}

/** A strike warning: where, how far it reaches (`r`), the milliseconds left (`t`) and what it is (`k`: 1 a meteor, else lightning). Like food, the place is its identity. */
function parseStrike(strike: unknown): StrikeSnapshot | null {
  if (!isDictionary(strike) || !isFinite(strike.x) || !isFinite(strike.y) || !isFinite(strike.r) || strike.r <= 0) return null;
  return {
    guid: `${strike.x},${strike.y}`,
    kind: strike.k === 1 ? "meteor" : "lightning",
    position: { x: strike.x, y: strike.y },
    radius: strike.r,
    msLeft: isFinite(strike.t) ? Math.max(0, strike.t) : 0,
    ...(isFinite(strike.e) && Number.isInteger(strike.e) ? { event: strike.e } : {}),
  };
}

/** The boss: where (`x`, `y`), how big (`s`), the percent of it left (`hp`), where its arms point in degrees (`a`) and how many (`n`). */
function parseBoss(boss: unknown): BossSnapshot | null {
  if (!isDictionary(boss) || !isFinite(boss.x) || !isFinite(boss.y) || !isFinite(boss.s) || boss.s <= 0) return null;
  return {
    guid: asString(boss.guid) ?? "",
    position: { x: boss.x, y: boss.y },
    size: boss.s,
    hpRatio: isFinite(boss.hp) ? clamp01(boss.hp / 100) : 1,
    angle: isFinite(boss.a) ? (boss.a * Math.PI) / 180 : 0,
    arms: isFinite(boss.n) && boss.n >= 1 ? Math.floor(boss.n) : 1,
  };
}

/** The vault: where (`x`, `y`), how big (`s`), the percent of it left (`hp`) and the milliseconds until it goes (`t`). */
function parseVault(vault: unknown): VaultSnapshot | null {
  if (!isDictionary(vault) || !isFinite(vault.x) || !isFinite(vault.y) || !isFinite(vault.s) || vault.s <= 0) return null;
  return {
    guid: asString(vault.guid) ?? "",
    position: { x: vault.x, y: vault.y },
    size: vault.s,
    hpRatio: isFinite(vault.hp) ? clamp01(vault.hp / 100) : 1,
    msLeft: isFinite(vault.t) ? Math.max(0, vault.t) : 0,
  };
}

const ZONE_PHASES = ["warning", "closing", "holding"] as const;

/** The safe zone: where (`x`, `y`), how far it reaches now (`r`) and at the end (`f`), the phase (`p`: 0, 1, 2) and the time left in it (`t`). */
function parseZone(zone: unknown): ZoneSnapshot | null {
  if (!isDictionary(zone) || !isFinite(zone.x) || !isFinite(zone.y) || !isFinite(zone.r) || zone.r <= 0) return null;
  return {
    position: { x: zone.x, y: zone.y },
    radius: zone.r,
    finalRadius: isFinite(zone.f) && zone.f > 0 ? zone.f : zone.r,
    phase: ZONE_PHASES[isFinite(zone.p) ? Math.floor(zone.p) : 0] ?? "warning",
    msLeft: isFinite(zone.t) ? Math.max(0, zone.t) : 0,
  };
}

/** A mine: where (`x`, `y`), how far its blast reaches (`r`) and the milliseconds until it is armed (`t`, 0 armed). Like food, the place is its identity. */
function parseMine(mine: unknown): MineSnapshot | null {
  if (!isDictionary(mine) || !isFinite(mine.x) || !isFinite(mine.y) || !isFinite(mine.r) || mine.r <= 0) return null;
  return {
    guid: `${mine.x},${mine.y}`,
    position: { x: mine.x, y: mine.y },
    radius: mine.r,
    msToArm: isFinite(mine.t) ? Math.max(0, mine.t) : 0,
  };
}

/** The bounty: the guid of the wanted snake, the milliseconds left (`t`) and the reward mass (`m`). */
function parseBounty(bounty: unknown): BountySnapshot | null {
  if (!isDictionary(bounty)) return null;
  const guid = asString(bounty.guid);
  if (!guid) return null;
  return {
    guid,
    msLeft: isFinite(bounty.t) ? Math.max(0, bounty.t) : 0,
    rewardMass: isFinite(bounty.m) ? Math.max(0, bounty.m) : 0,
  };
}

/**
 * The maze: the corner (`x`, `y`), the cells (`c` across, `r` down), the blocks across a corridor (`k`), the twistiness (`v`), the seed
 * (`s`), the size of a block (`u`) and the milliseconds left (`t`). Null when it cannot be built: the numbers must be ones the generator accepts.
 */
function parseMaze(maze: unknown): MazeSnapshot | null {
  if (!isDictionary(maze) || !isFinite(maze.x) || !isFinite(maze.y) || !isFinite(maze.s) || !isFinite(maze.u) || maze.u <= 0) return null;
  const whole = (value: unknown, min: number, max: number): value is number => isFinite(value) && Number.isInteger(value) && value >= min && value <= max;
  if (!whole(maze.c, MIN_CELLS, MAX_CELLS) || !whole(maze.r, MIN_CELLS, MAX_CELLS)) return null;
  if (!whole(maze.k, MIN_CORRIDOR, MAX_CORRIDOR) || !whole(maze.v, 0, 100) || !whole(maze.s, 0, 4294967295)) return null;
  return {
    position: { x: maze.x, y: maze.y },
    columns: maze.c,
    rows: maze.r,
    corridor: maze.k,
    twistiness: maze.v,
    seed: maze.s,
    unit: maze.u,
    msLeft: isFinite(maze.t) ? Math.max(0, maze.t) : 0,
  };
}

/** The milliseconds left of an event that is only a countdown (a fruit shower, a sugar rush); 0 when there is none. */
const msLeftOf = (value: unknown): number => (isFinite(value) && value > 0 ? value : 0);

export function parseRoomSize(raw: unknown): RoomDimensions | null {
  if (!isDictionary(raw) || !isFinite(raw.width) || !isFinite(raw.height)) return null;
  return raw.width > 0 && raw.height > 0 ? { width: raw.width, height: raw.height } : null;
}

/** Turns the foods of a snapshot, or of the `FoodsUpdated` event that carries them on their own, into the client model. */
export function parseFoods(raw: unknown): FoodSnapshot[] {
  return asList(raw).map(parseFood).filter((f): f is FoodSnapshot => f !== null);
}

/**
 * The foods after a message of changes: without the ones that went (`del`: x, y of each, one after the other) and with the ones that
 * appeared (`add`) at the end. A food is known by its place, so one is taken away for each time its place is told.
 */
export function applyFoodChanges(foods: FoodSnapshot[], changes: { add?: unknown; del?: unknown }): FoodSnapshot[] {
  const gone = new Map<string, number>();
  const places = asList(changes.del);
  for (let i = 0; i + 1 < places.length; i += 2) {
    const place = `${places[i]},${places[i + 1]}`;
    gone.set(place, (gone.get(place) ?? 0) + 1);
  }
  const kept = foods.filter((food) => {
    const left = gone.get(food.guid);
    if (!left) return true;
    gone.set(food.guid, left - 1);
    return false;
  });
  kept.push(...parseFoods(changes.add));
  return kept;
}

/** The snakes of a snapshot. With `heard`: read with what was kept of each, and the snakes that are not in it are forgotten, as the server forgets them. */
function parseSnakes(raw: unknown, heard?: SnakesHeard): SnakeSnapshot[] {
  const seen = heard ? new Set<string>() : undefined;
  const snakes: SnakeSnapshot[] = [];
  for (const entry of asList(raw)) {
    const snake = parseSnake(entry, heard, seen);
    if (snake) snakes.push(snake);
  }
  if (heard && seen && heard.size > seen.size) {
    for (const guid of heard.keys()) if (!seen.has(guid)) heard.delete(guid);
  }
  return snakes;
}

/**
 * Turns the `Snapshot` payload into the client model. Returns null when it is not a usable snapshot.
 * `heard` is what the connection keeps of the snakes between snapshots (see `SnakesHeard`); it is read and brought up to date.
 */
export function parseSnapshot(raw: unknown, heard?: SnakesHeard, swarm?: SwarmKeeper): GameSnapshot | null {
  if (!isDictionary(raw)) return null;
  const size = parseRoomSize(raw.room);
  if (!size) return null;

  const room = raw.room as Dictionary;
  const enemies = swarm ? swarm.observe(parseEnemies(raw.en), size) : parseEnemies(raw.en);
  return {
    ...(enemies ? { enemies } : {}),
    room: { guid: asString(room.guid) ?? null, ...size },
    snakes: parseSnakes(raw.snakes, heard),
    foods: parseFoods(raw.foods),
    shots: asList(raw.shots).map(parseShot).filter((s): s is ShotSnapshot => s !== null),
    strikes: asList(raw.strikes).map(parseStrike).filter((s): s is StrikeSnapshot => s !== null),
    boss: parseBoss(raw.boss),
    zone: parseZone(raw.zone),
    mines: asList(raw.mines).map(parseMine).filter((m): m is MineSnapshot => m !== null),
    bounty: parseBounty(raw.bounty),
    showerMsLeft: msLeftOf(raw.shower),
    rushMsLeft: msLeftOf(raw.rush),
    maze: parseMaze(raw.maze),
    vault: parseVault(raw.vault),
    serverMs: isFinite(raw.t) ? raw.t : undefined,
    ...customEventsOf(raw.ev),
    ...tallyOf(raw.me),
    ...minimapOf(raw.mm),
  };
}

/** Turns the `ScoreUpdated` payload into leaderboard rows, keeping the server order. */
export function parseLeaderboard(raw: unknown): LeaderboardEntry[] {
  if (!Array.isArray(raw)) return [];
  return raw
    .filter((entry): entry is Dictionary => isDictionary(entry))
    .filter((entry) => typeof entry.nickname === "string" && isFinite(entry.currentScore))
    .map((entry) => ({
      nickname: entry.nickname as string,
      currentScore: entry.currentScore as number,
      ...(typeof entry.badge === "string" && entry.badge !== "" ? { badge: entry.badge } : {}),
      ...(typeof entry.badgeId === "string" && entry.badgeId !== "" ? { badgeId: entry.badgeId } : {}),
      ...(isFinite(entry.rank) && entry.rank >= 1 ? { rank: Math.floor(entry.rank) } : {}),
      ...(entry.me === true ? { me: true } : {}),
    }));
}

/** The most custom events read from one snapshot: the server runs at most two at once. */
const MAX_CUSTOM_EVENTS = 4;

/** A custom event going on (`ev`): the instance (`i`), the phase (`p`: 0 warning, 1 on), the milliseconds left in it (`t`) and the area (`a`), if any. */
export function parseCustomEvent(entry: unknown): CustomEventSnapshot | null {
  if (!isDictionary(entry) || !isFinite(entry.i) || !Number.isInteger(entry.i)) return null;
  const area = entry.a;
  const hasArea = isDictionary(area) && isFinite(area.x) && isFinite(area.y) && isFinite(area.r) && area.r > 0;
  return {
    id: entry.i,
    phase: entry.p === 1 ? "on" : "warning",
    msLeft: isFinite(entry.t) ? Math.max(0, entry.t) : 0,
    ...(hasArea ? { area: { position: { x: area.x as number, y: area.y as number }, radius: area.r as number } } : {}),
  };
}

/** `me` of a snapshot, only when the own life has done something: a snapshot without one keeps no key for it. */
function tallyOf(raw: unknown): { me?: LifeTally } {
  const me = parseTally(raw);
  return me ? { me } : {};
}

/** `ev` of a snapshot, only when there is one: a snapshot without custom events keeps no key for them. */
function customEventsOf(raw: unknown): { ev?: CustomEventSnapshot[] } {
  if (!Array.isArray(raw)) return {};
  const events = raw
    .map(parseCustomEvent)
    .filter((event): event is CustomEventSnapshot => event !== null)
    .slice(0, MAX_CUSTOM_EVENTS);
  return events.length > 0 ? { ev: events } : {};
}

/** `mm` of a snapshot, only when it has one the client can read: most snapshots do not carry it, and one without keeps no key for it. */
function minimapOf(raw: unknown): { minimap?: MinimapGrid } {
  const grid = decodeMinimapGrid(raw);
  return grid ? { minimap: grid } : {};
}
