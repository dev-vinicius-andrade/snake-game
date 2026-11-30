import type { GamePoint, GameSnapshot } from "@/types/game";
import { wornOf, type CosmeticLookup } from "./cosmetics";
import { shadeColor } from "./segmentColor";

/** How long the burst of a snake that died lasts on screen. Short: it is under the food the snake drops, and must not keep the eye from it. */
export const BURST_MS = 500;
/** The sparks of one burst. Few, so a fight where many die costs nothing to draw. */
export const BURST_SPARKS = 12;
/** How far the sparks fly, in world units. */
export const BURST_REACH = 60;
/** How much darker a spark is when it is about to go out. */
const BURST_FADE = 0.7;

/** The burst of a snake that died: where, in which colours, and its `age` from 0 (just now) to 1 (gone). `turn` tells two bursts apart. */
export interface Burst {
  center: GamePoint;
  colors: string[];
  age: number;
  turn: number;
}

export interface Spark {
  at: GamePoint;
  color: string;
}

/** The sparks of a burst at its age: a ring that grows from where the snake died, some sparks ahead of others, all going dark. */
export function burstSparks(burst: Burst): Spark[] {
  const age = Math.min(1, Math.max(0, burst.age));
  return Array.from({ length: BURST_SPARKS }, (_, index) => {
    const angle = (index / BURST_SPARKS) * Math.PI * 2 + burst.turn;
    const distance = BURST_REACH * age * (0.6 + 0.2 * (index % 3));
    return {
      at: { x: burst.center.x + Math.cos(angle) * distance, y: burst.center.y + Math.sin(angle) * distance },
      color: shadeColor(burst.colors[index % burst.colors.length], 1 - age * BURST_FADE),
    };
  });
}

/** A number from the guid of a snake, so its burst is turned the same way on every screen. */
function turnOf(guid: string): number {
  let sum = 0;
  for (let index = 0; index < guid.length; index++) sum = (sum * 31 + guid.charCodeAt(index)) % 360;
  return (sum * Math.PI) / 180;
}

/**
 * Notices the snakes that die between two snapshots and keeps a burst for each that wears one (docs/COSMETICS.md). A snake that
 * only left the view, or the room, is not in the next snapshot at all and leaves nothing.
 */
export class BurstTracker {
  private alive = new Set<string>();
  private born: Array<{ center: GamePoint; wears: string[]; turn: number; bornMs: number }> = [];

  observe(snapshot: GameSnapshot, nowMs: number) {
    const alive = new Set<string>();
    for (const snake of snapshot.snakes) {
      if (snake.isAlive) alive.add(snake.guid);
      else if (this.alive.has(snake.guid) && snake.wears?.length)
        this.born.push({ center: snake.head, wears: snake.wears, turn: turnOf(snake.guid), bornMs: nowMs });
    }
    this.alive = alive;
  }

  /** The bursts still on screen, for the renderer. One whose cosmetic this client does not know is left out. */
  view(nowMs: number, find: CosmeticLookup | undefined): Burst[] {
    this.born = this.born.filter((burst) => nowMs - burst.bornMs < BURST_MS);
    if (!find || this.born.length === 0) return [];
    return this.born.flatMap((burst) => {
      const worn = wornOf(find, burst, "burst");
      return worn ? [{ center: burst.center, colors: worn.colors, age: (nowMs - burst.bornMs) / BURST_MS, turn: burst.turn }] : [];
    });
  }

  clear() {
    this.alive = new Set();
    this.born = [];
  }
}
