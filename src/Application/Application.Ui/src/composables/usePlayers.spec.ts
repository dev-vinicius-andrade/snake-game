import { describe, expect, it, vi } from "vitest";
import type { AccountCall, AccountReply } from "./useAccount";
import { parsePlayerDetail, parsePlayersPage, parsePlayerSummary, usePlayers } from "./usePlayers";

const row = { key: "abc123", rank: 2, name: " Lucio ", score: 206, achievements: 5, badge: "game-icons:crown", badgeId: "champion" };

function setup(reply: AccountReply) {
  const request = vi.fn(async (_call: AccountCall) => reply);
  return { request, players: usePlayers({ managerUrl: "https://m.example/api/", http: { request } }) };
}

describe("parsePlayerSummary", () => {
  it("reads a player with its badge", () => {
    expect(parsePlayerSummary(row)).toEqual({ ...row, name: "Lucio" });
  });

  it("leaves the badge out when there is none, and the id of a badge that is not there", () => {
    expect(parsePlayerSummary({ key: "k", rank: 1, name: "A", score: 3, badgeId: "x" })).toEqual({ key: "k", rank: 1, name: "A", score: 3, achievements: 0 });
  });

  it.each([null, {}, { key: "", name: "A", score: 1 }, { key: "k", name: " ", score: 1 }, { key: "k", name: "A" }])("refuses %j", (raw) => {
    expect(parsePlayerSummary(raw)).toBeNull();
  });
});

describe("the level of a player", () => {
  it("is read when the manager tells it, and left out when it does not or it makes no sense", () => {
    expect(parsePlayerSummary({ key: "k", name: "A", score: 1, level: 7 })?.level).toBe(7);
    expect(parsePlayerSummary({ key: "k", name: "A", score: 1 })).not.toHaveProperty("level");
    expect(parsePlayerSummary({ key: "k", name: "A", score: 1, level: 0 })).not.toHaveProperty("level");
  });
});

describe("parsePlayersPage", () => {
  it("reads the page and leaves out a player that makes no sense", () => {
    const page = parsePlayersPage({ total: 40, page: 2, pageSize: 25, players: [row, { name: "no key" }] });

    expect(page).toEqual({ total: 40, page: 2, pageSize: 25, players: [{ ...row, name: "Lucio" }] });
  });

  it.each([null, {}, { total: 3 }, { players: [] }])("refuses %j", (data) => {
    expect(() => parsePlayersPage(data)).toThrow();
  });
});

describe("parsePlayerDetail", () => {
  it("reads the stats and what the player unlocked", () => {
    const detail = parsePlayerDetail({ ...row, since: "2026-11-01T10:00:00Z", stats: { kills: 3, odd: "x" }, unlocked: [{ id: "champion", unlockedAt: "2026-11-02T10:00:00Z" }, {}] });

    expect(detail.stats).toEqual({ kills: 3 });
    expect(detail.unlocked).toEqual([{ id: "champion", unlockedAt: "2026-11-02T10:00:00Z" }]);
    expect(detail.since).toBe("2026-11-01T10:00:00Z");
  });

  it("refuses an answer that is not a player", () => {
    expect(() => parsePlayerDetail({ stats: {} })).toThrow();
  });
});

describe("usePlayers", () => {
  it("asks for a page, with what is looked for", async () => {
    const { request, players } = setup({ status: 200, data: { total: 1, page: 1, pageSize: 25, players: [row] } });

    const page = await players.list(3, " an ");

    expect(request.mock.calls[0][0]).toEqual({ method: "GET", url: "https://m.example/api/players?page=3&pageSize=25&q=an" });
    expect(page.players).toHaveLength(1);
  });

  it("asks for a page without a search when nothing is looked for", async () => {
    const { request, players } = setup({ status: 200, data: { total: 0, page: 1, pageSize: 25, players: [] } });

    await players.list(1);

    expect(request.mock.calls[0][0].url).toBe("https://m.example/api/players?page=1&pageSize=25");
  });

  it("gives null for a player that is not there, and throws when the manager fails", async () => {
    expect(await setup({ status: 404, data: null }).players.find("nobody")).toBeNull();
    await expect(setup({ status: 500, data: null }).players.find("k")).rejects.toThrow();
    await expect(setup({ status: 500, data: null }).players.list(1)).rejects.toThrow();
  });

  it("asks for one player by its key", async () => {
    const { request, players } = setup({ status: 200, data: { ...row, stats: {}, unlocked: [] } });

    const player = await players.find("abc 123");

    expect(request.mock.calls[0][0].url).toBe("https://m.example/api/players/abc%20123");
    expect(player?.name).toBe("Lucio");
  });
});
