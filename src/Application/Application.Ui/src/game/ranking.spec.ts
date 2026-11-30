import { describe, expect, it } from "vitest";
import { rankingRows } from "./ranking";

describe("rankingRows", () => {
  it("gives each row the place the server says and marks the player's own row", () => {
    const rows = rankingRows(
      [
        { nickname: "ana", currentScore: 90, rank: 1 },
        { nickname: "me", currentScore: 40, rank: 2, me: true },
      ],
      "me"
    );

    expect(rows.map((row) => [row.place, row.own, row.apart])).toEqual([
      [1, false, false],
      [2, true, false],
    ]);
  });

  it("says that the player's own row stands apart when it is below the biggest snakes", () => {
    const rows = rankingRows(
      [
        { nickname: "ana", currentScore: 90, rank: 1 },
        { nickname: "bia", currentScore: 80, rank: 2 },
        { nickname: "me", currentScore: 3, rank: 18, me: true },
      ],
      "me"
    );

    expect(rows[2]).toMatchObject({ place: 18, own: true, apart: true });
    expect(rows[1].apart).toBe(false);
  });

  it("counts the places itself for a server that says none, and finds the player by name", () => {
    const rows = rankingRows(
      [
        { nickname: "ana", currentScore: 90 },
        { nickname: "me", currentScore: 40 },
      ],
      "me"
    );

    expect(rows.map((row) => [row.place, row.own])).toEqual([
      [1, false],
      [2, true],
    ]);
  });

  it("marks one row only when two snakes have the player's name", () => {
    const rows = rankingRows(
      [
        { nickname: "me", currentScore: 90 },
        { nickname: "me", currentScore: 40 },
      ],
      "me"
    );

    expect(rows.filter((row) => row.own)).toHaveLength(1);
  });

  it("trusts the mark of the server over the name", () => {
    const rows = rankingRows(
      [
        { nickname: "me", currentScore: 90, rank: 1 },
        { nickname: "me", currentScore: 40, rank: 2, me: true },
      ],
      "me"
    );

    expect(rows.map((row) => row.own)).toEqual([false, true]);
  });

  it("has no rows for an empty ranking", () => {
    expect(rankingRows([], "me")).toEqual([]);
  });
});
