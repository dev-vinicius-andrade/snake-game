import type { GamePoint, RoomDimensions } from "@/types/game";

/** Where the own snake is and how big the map is, as whole numbers for the HUD. */
export interface HudPlace {
  x: number;
  y: number;
}

/** The head of the own snake in whole world units; null while there is no snake to place. */
export function hudPlace(head: GamePoint | null | undefined): HudPlace | null {
  if (!head || !Number.isFinite(head.x) || !Number.isFinite(head.y)) return null;
  return { x: Math.round(head.x), y: Math.round(head.y) };
}

/** True when the HUD would show the same place: it is only told again when a number changes. */
export function samePlace(a: HudPlace | null, b: HudPlace | null): boolean {
  return a === b || (a !== null && b !== null && a.x === b.x && a.y === b.y);
}

/** The size of the map as the HUD writes it; null while the room is not known. */
export function mapSizeLabel(room: RoomDimensions | null | undefined): string | null {
  if (!room || !(room.width > 0) || !(room.height > 0)) return null;
  return `${Math.round(room.width)} x ${Math.round(room.height)}`;
}
