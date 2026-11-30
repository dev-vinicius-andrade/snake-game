import { describe, expect, it, vi } from "vitest";
import type { AccountCall, AccountReply } from "./useAccount";
import { LEADERBOARD_INTERVAL_MS, parseLeaderboard, parseLeaderboards, useLeaderboard } from "./useLeaderboard";

const body = {
  entries: [
    { rank: 1, name: "Bia", score: 900 },
    { rank: 2, name: "Ana", score: 120 },
  ],
};

function setup(reply: AccountReply | Error = { status: 200, data: body }) {
  const request = vi.fn(async (_call: AccountCall): Promise<AccountReply> => {
    if (reply instanceof Error) throw reply;
    return reply;
  });
  const leaderboard = useLeaderboard({ managerUrl: "http://manager.test/", http: { request } });
  return { leaderboard, request };
}

describe("parseLeaderboard", () => {
  it("reads rank, name and score in the order given", () => {
    expect(parseLeaderboard(body)).toEqual([
      { rank: 1, name: "Bia", score: 900 },
      { rank: 2, name: "Ana", score: 120 },
    ]);
  });

  it("keeps a shared rank as the manager gave it", () => {
    const entries = parseLeaderboard({ entries: [{ rank: 1, name: "A", score: 5 }, { rank: 1, name: "B", score: 5 }, { rank: 3, name: "C", score: 1 }] });

    expect(entries.map((entry) => entry.rank)).toEqual([1, 1, 3]);
  });

  it("gives an entry without a rank its place in the list", () => {
    expect(parseLeaderboard({ entries: [{ name: "A", score: 5 }, { name: "B", score: 4, rank: 0 }] }).map((entry) => entry.rank)).toEqual([1, 2]);
  });

  it("leaves out an entry without a name or a score", () => {
    const entries = parseLeaderboard({ entries: [{ rank: 1, name: " ", score: 9 }, { rank: 2, name: "Ana" }, null, { rank: 3, name: " Caio ", score: 4 }] });

    expect(entries).toEqual([{ rank: 3, name: "Caio", score: 4 }]);
  });

  it("is empty when nobody scored", () => {
    expect(parseLeaderboard({ entries: [] })).toEqual([]);
  });

  it("reads the ranking of today next to the one of all time", () => {
    const boards = parseLeaderboards({ entries: [{ rank: 1, name: "A", score: 9 }], today: [{ rank: 1, name: " B ", score: 4 }, { name: "" }] });

    expect(boards).toEqual({ allTime: [{ rank: 1, name: "A", score: 9 }], today: [{ rank: 1, name: "B", score: 4 }] });
  });

  it("reads the level of an account, and leaves it out for a snake without one", () => {
    const entries = parseLeaderboard({ entries: [{ rank: 1, name: "A", score: 9, level: 12 }, { rank: 2, name: "B", score: 4 }, { rank: 3, name: "C", score: 2, level: "3" }] });

    expect(entries).toEqual([{ rank: 1, name: "A", score: 9, level: 12 }, { rank: 2, name: "B", score: 4 }, { rank: 3, name: "C", score: 2 }]);
  });

  it("keeps the badge of an entry that has one", () => {
    const entries = parseLeaderboard({ entries: [{ rank: 1, name: "A", score: 9, badge: " game-icons:crown ", badgeId: "champion" }, { rank: 2, name: "B", score: 4, badge: "", badgeId: "x" }] });

    expect(entries).toEqual([{ rank: 1, name: "A", score: 9, badge: "game-icons:crown", badgeId: "champion" }, { rank: 2, name: "B", score: 4 }]);
  });

  it("keeps the key of the player of an entry, which a guest has none of", () => {
    const entries = parseLeaderboard({ entries: [{ rank: 1, name: "A", score: 9, player: " abc123 " }, { rank: 2, name: "B", score: 4, player: "" }] });

    expect(entries).toEqual([{ rank: 1, name: "A", score: 9, player: "abc123" }, { rank: 2, name: "B", score: 4 }]);
  });

  it("has nobody today when the manager does not tell of today", () => {
    expect(parseLeaderboards({ entries: [] })).toEqual({ allTime: [], today: [] });
  });

  it.each([null, "text", {}, { entries: "none" }])("refuses %j", (data) => {
    expect(() => parseLeaderboard(data)).toThrow();
  });
});

describe("useLeaderboard", () => {
  it("asks the manager for the leaderboard, without a token", async () => {
    const { leaderboard, request } = setup();

    await leaderboard.load();

    expect(request).toHaveBeenCalledWith({ method: "GET", url: "http://manager.test/leaderboard" });
    expect(leaderboard.status.value).toBe("ready");
    expect(leaderboard.entries.value).toEqual(body.entries);
  });

  it("is loading until the answer comes", () => {
    const { leaderboard } = setup();

    expect(leaderboard.status.value).toBe("loading");
    expect(leaderboard.entries.value).toBeNull();
  });

  it("is ready and empty when nobody scored", async () => {
    const { leaderboard } = setup({ status: 200, data: { entries: [] } });

    await leaderboard.load();

    expect(leaderboard.status.value).toBe("ready");
    expect(leaderboard.entries.value).toEqual([]);
  });

  it.each([
    ["the manager answers an error", { status: 503 } as AccountReply],
    ["the answer is not a leaderboard", { status: 200, data: {} } as AccountReply],
    ["nothing comes back", new Error("Network Error")],
  ])("is an error when %s", async (_name, reply) => {
    const { leaderboard } = setup(reply);

    await leaderboard.load();

    expect(leaderboard.status.value).toBe("error");
    expect(leaderboard.entries.value).toBeNull();
  });

  it("asks again every minute while started", async () => {
    vi.useFakeTimers();
    try {
      const request = vi.fn(async (): Promise<AccountReply> => ({ status: 200, data: body }));
      const leaderboard = useLeaderboard({ managerUrl: "http://manager.test", http: { request }, isHidden: () => false });

      leaderboard.start();
      await vi.advanceTimersByTimeAsync(LEADERBOARD_INTERVAL_MS);
      leaderboard.stop();
      await vi.advanceTimersByTimeAsync(LEADERBOARD_INTERVAL_MS * 3);

      expect(LEADERBOARD_INTERVAL_MS).toBe(60_000);
      expect(request).toHaveBeenCalledTimes(2);
    } finally {
      vi.useRealTimers();
    }
  });
});
