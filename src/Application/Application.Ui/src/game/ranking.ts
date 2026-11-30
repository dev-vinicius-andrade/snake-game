import type { LeaderboardEntry } from "@/types/game";

/** A row of the ranking of the room as the HUD shows it. */
export interface RankingRow extends LeaderboardEntry {
  /** The place of the snake in the room, 1 for the biggest. */
  place: number;
  /** The row of the player looking at it. */
  own: boolean;
  /** The row does not follow the one above it: the player's own row, shown below the biggest snakes. */
  apart: boolean;
}

/**
 * The rows of the ranking with what the HUD needs: the place of each (the one the server says, or its position in the list for a
 * server that says none), which row is the player's own (the one the server marks, or failing that the first with the player's name),
 * and whether a row stands apart from the one above.
 */
export function rankingRows(leaderboard: readonly LeaderboardEntry[], nickname: string): RankingRow[] {
  const marked = leaderboard.some((entry) => entry.me === true);
  const byName = marked ? -1 : leaderboard.findIndex((entry) => entry.nickname === nickname);
  let above = 0;
  return leaderboard.map((entry, index) => {
    const place = entry.rank ?? index + 1;
    const row = { ...entry, place, own: marked ? entry.me === true : index === byName, apart: index > 0 && place > above + 1 };
    above = place;
    return row;
  });
}
