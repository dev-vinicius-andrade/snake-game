/**
 * Client side model of what the game server sends. The wire shape is pinned by
 * SnapshotContractTests on the server; `game/snapshot.ts` turns the wire shape into these types.
 */
import type { LifeTally } from "@/game/lifeTally";

export type ControlDirection = "left" | "up" | "right" | "down";
export type SnakeDirection = ControlDirection | "angular";

export interface GamePoint {
  x: number;
  y: number;
}

export interface GameColor {
  fillColor: string;
  border: string;
}

export interface SnakeSnapshot {
  guid: string;
  /** SignalR connection id of the owner; used to find the own snake. */
  connectionId: string;
  name: string;
  /** Last element of `path`. */
  head: GamePoint;
  /** One point per body segment, ordered tail to head. */
  path: GamePoint[];
  isAlive: boolean;
  isBoosting: boolean;
  /** Ids of the perks the snake has earned, in the order it earned them. */
  perks: string[];
  /** The tier of each of `perks`, 1 for the first, in the same order. */
  perkTiers: number[];
  /** True with the auto fire perk: holding the shoot control keeps shooting. */
  autoFire: boolean;
  /** Foods eaten in this life; perks are earned from it. */
  foodsEaten: number;
  score: number;
  color: GameColor;
  direction: SnakeDirection;
  /** How many times wider than a new snake the head and body are. Left out: 1. */
  widthScale?: number;
  /** Extra lives the snake can still be saved with. Left out: none. */
  lives?: number;
  /** Milliseconds left of the protection after an extra life or a shield burst, when the snapshot was sent. Left out or 0: none. */
  protectedMs?: number;
  /** The cooldown perks of the snake. Left out: none. */
  abilities?: AbilitySnapshot[];
  /** The power-ups a reward gave the snake, with the time each has left. Left out: none (and from a server that sends none). */
  powerUps?: PowerUpSnapshot[];
  /** The id of the skin the snake wears (docs/COSMETICS.md). Left out: none, drawn in its plain colour. */
  skin?: string;
  /** The id of the glow around the snake. Left out: none. */
  glow?: string;
  /** The ids of what else the snake wears that is drawn: eyes, a trail, a burst. Left out: none. */
  wears?: string[];
  /** What killed this snake by collision, only in the snapshot the dying player receives for itself. Left out: alive or died another way. */
  deathReport?: DeathReportSnapshot;
}

/** A snapshot of the collision that killed a snake: direction, mass, width and positions of both snakes at the moment of impact. */
export interface DeathReportSnapshot {
  /** The direction the victim's head was facing when it died. */
  dir: SnakeDirection;
  /** Mass (score) of the victim at the moment of death. */
  myMass: number;
  /** Width scale of the victim at the moment of death (1.0 = new snake). */
  myWidth: number;
  /** World position of the victim's head at the moment of death. */
  myHead: GamePoint;
  /** Mass (score) of the snake whose body (or head) was hit. */
  theirMass: number;
  /** Width scale of the snake whose body (or head) was hit. */
  theirWidth: number;
  /** World position of the segment that was hit. */
  theirSeg: GamePoint;
  /** Whether the segment hit was the other snake's head. */
  headHit?: boolean;
}

/** A cooldown perk of a snake: the perk id, the milliseconds until it can be used again (0: ready) and until its effect ends (0: off). */
export interface AbilitySnapshot {
  id: string;
  readyMs: number;
  activeMs: number;
}

/** A power-up of a snake: its effect, as the server names it, and the milliseconds until it wears off, when the snapshot was sent. */
export interface PowerUpSnapshot {
  effect: string;
  msLeft: number;
}

export type FoodKind = "normal" | "prize";

export interface FoodSnapshot {
  guid: string;
  /** The prize is rare and valuable; snakes fight over it. */
  kind: FoodKind;
  position: GamePoint;
  color: GameColor;
  value: number;
}

export interface ShotSnapshot {
  guid: string;
  position: GamePoint;
  size: number;
  ownerGuid?: string;
}

/** What is coming down on a spot of the map. */
export type StrikeKind = "lightning" | "meteor";

/** A spot lightning or a meteor is about to strike. `msLeft` is the time left when the snapshot was sent. */
export interface StrikeSnapshot {
  guid: string;
  kind: StrikeKind;
  position: GamePoint;
  /** World units around the spot that the strike reaches. */
  radius: number;
  msLeft: number;
  /** The custom event this strike belongs to (`e`), drawn in its colour. Left out for a built-in strike. */
  event?: number;
}

/** A boss standing in the room: snakes shoot it down for a reward, and it fires back. Its shots have `guid` as their owner. */
export interface BossSnapshot {
  guid: string;
  /** The middle of it, in world units. */
  position: GamePoint;
  /** Side of its square, in world units. */
  size: number;
  /** Hit points left, 0..1. */
  hpRatio: number;
  /** Where the first arm points, in radians: 0 is right, positive turns clockwise on screen. */
  angle: number;
  /** Arms, evenly spread. */
  arms: number;
}

/** A vault standing in the open: snakes shoot it open. The damage notices of shots on it have `guid` as their target. */
export interface VaultSnapshot {
  guid: string;
  /** The middle of it, in world units. */
  position: GamePoint;
  /** Side of its square, in world units. */
  size: number;
  /** Hit points left, 0..1. */
  hpRatio: number;
  /** Milliseconds until it goes if nobody opens it. */
  msLeft: number;
}

export type ZonePhase = "warning" | "closing" | "holding";

/** The safe zone: a circle snakes had better be in. It first only shows where it will end up, then closes in on it. */
export interface ZoneSnapshot {
  /** The middle of it, in world units. */
  position: GamePoint;
  /** How far from the middle it reaches now. While it only warns it covers the whole room. */
  radius: number;
  /** How far it will reach when it has closed. */
  finalRadius: number;
  phase: ZonePhase;
  /** Milliseconds left in the phase when the snapshot was sent. */
  msLeft: number;
}

/** A mine lying in the room until a snake touches it. Like food, the place is its identity. */
export interface MineSnapshot {
  guid: string;
  /** The middle of it, in world units. */
  position: GamePoint;
  /** World units its blast reaches. */
  radius: number;
  /** Milliseconds until it is armed when the snapshot was sent; 0 is armed. */
  msToArm: number;
}

/** A price on the head of one snake, that every player sees. */
export interface BountySnapshot {
  /** The guid of the wanted snake. */
  guid: string;
  /** Milliseconds left when the snapshot was sent. */
  msLeft: number;
  /** Mass the snake that kills it gets. */
  rewardMass: number;
}

/**
 * A maze standing in the room. The walls are not sent: they are built from the seed and the numbers here (see `game/maze.ts`), the
 * same way the server builds them. The prize is one of the foods.
 */
export interface MazeSnapshot {
  /** The top left corner of the maze, in world units. */
  position: GamePoint;
  columns: number;
  rows: number;
  /** Blocks across a corridor. */
  corridor: number;
  /** 0 to 100, how twisty the corridors are. */
  twistiness: number;
  seed: number;
  /** World units a block measures on a side (one head size). */
  unit: number;
  /** Milliseconds left when the snapshot was sent. */
  msLeft: number;
}

/** `lost` is not a shot: the own snake lost mass to lightning, a meteor or the zone, at its head. `saved`: an extra life saved the snake; `damage` is the lives it has left. */
/** `broke` is only sent by a server from before a snake's mass was its life, when a segment broke off. */
export type DamageKind = "hit" | "broke" | "kill" | "lost" | "saved";

/** A shot did damage: sent to the shooter and to the snake that was hit. */
export interface DamageEvent {
  shooterGuid: string;
  targetGuid: string;
  /** World position of the part that was hit, body or head. */
  x: number;
  y: number;
  /** The mass the hit took, a snake's mass being its life; for a kill, all it had (a server from before sent 0). */
  damage: number;
  kind: DamageKind;
}

/** A damage event on its way up the screen. `bornMs` is the clock reading (performance.now) when it arrived. */
export interface FloatingDamage extends DamageEvent {
  bornMs: number;
}

export interface RoomDimensions {
  width: number;
  height: number;
}

export interface RoomSnapshot extends RoomDimensions {
  guid: string | null;
}

export interface GameSnapshot {
  room: RoomSnapshot;
  snakes: SnakeSnapshot[];
  foods: FoodSnapshot[];
  shots: ShotSnapshot[];
  /** Lightning warnings. Empty when the server sends none. */
  strikes: StrikeSnapshot[];
  /** The boss in the room, or null. */
  boss: BossSnapshot | null;
  /** The safe zone of the room, or null. */
  zone: ZoneSnapshot | null;
  /** Mines lying in the room. Left out or empty: none. */
  mines?: MineSnapshot[];
  /** The bounty on a snake's head. Left out or null: none. */
  bounty?: BountySnapshot | null;
  /** Milliseconds left of a fruit shower, when fruit falls all over the room. Left out or 0: none. */
  showerMsLeft?: number;
  /** Milliseconds left of a sugar rush, when boosting costs no mass. Left out or 0: none. */
  rushMsLeft?: number;
  /** The maze standing in the room. Left out or null: none. */
  maze?: MazeSnapshot | null;
  /** The vault standing in the room. Left out or null: none, as from a server that does not know it. */
  vault?: VaultSnapshot | null;
  /** The game time of the room this snapshot is of, in milliseconds. Left out by a server that does not say. */
  serverMs?: number;
  /**
   * The enemies of a survival room (docs/SURVIVAL_MODE.md) near the screen, in the order of their ids. Left out in any other room. Once
   * read with a `SwarmKeeper`, every enemy kept, not only those this snapshot told of.
   */
  enemies?: EnemyList;
  /** The custom events going on (`ev`, docs/CUSTOM_EVENTS.md). Left out: none, as from a server that does not know them. */
  ev?: CustomEventSnapshot[];
  /** What the own snake has done in its life (`me`, docs/GAME_DESIGN.md). Left out while nothing, and from a server that does not know it. */
  me?: LifeTally;
  /** Where the heads of all the snakes of the room are (`mm`), for the minimap. Only in about every fifteenth snapshot; left out in the others. */
  minimap?: MinimapGrid;
}

/**
 * The heads of the snakes of a room on a grid laid over it: `columns` cells across, square, so a cell is the room's width over
 * `columns`. `cells` is one number per head, `row * columns + column`, from the lowest up. A dot says "about there", no more.
 */
export interface MinimapGrid {
  columns: number;
  cells: number[];
}

/**
 * Enemies as plain arrays, one entry each and `count` of them, in the order of their ids: no object per enemy, since a swarm is
 * hundreds and is read 30 times a second. `looks` packs the kind, the health, the heading and a hit (see `game/swarm.ts`).
 */
export interface EnemyList {
  count: number;
  ids: Int32Array;
  /** The middle of each, in world units. */
  xs: Float32Array;
  ys: Float32Array;
  looks: Int32Array;
}

/** A custom event going on, as each snapshot tells it; how it looks came once, in `EventBegin`. */
export interface CustomEventSnapshot {
  /** The instance (`i`), the same as in `EventBegin` and `EventEnd`. */
  id: number;
  /** `warning`: shown, nothing happens yet; `on`: it happens. */
  phase: "warning" | "on";
  /** Milliseconds left in the phase when the snapshot was sent. */
  msLeft: number;
  /** Where it happens; left out, the whole map. */
  area?: { position: GamePoint; radius: number };
}

export interface LeaderboardEntry {
  nickname: string;
  currentScore: number;
  /** The icon of the badge of the snake (an achievement of its account); left out without one. */
  badge?: string;
  /** The id of the achievement the badge is, which its name is looked up by. */
  badgeId?: string;
  /** The place of the snake in the room, 1 for the biggest. Left out by a server that does not say. */
  rank?: number;
  /** True on the row of the player the ranking was sent to. */
  me?: boolean;
}

/** What the manager api tells the browser once a game server accepted the player. */
export interface JoinAssignment {
  /** Full hub url of the game server, already ending in the hub path. */
  gameServerUrl: string;
  roomId: string;
  nickname: string;
}

export type GameConnectionStatus = "idle" | "connecting" | "connected" | "reconnecting" | "closed" | "error";
