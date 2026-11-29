import { describe, expect, it, vi } from "vitest";
import type { AccountCall, AccountReply } from "./useAccount";
import { parseRoomsSummary, ROOMS_SUMMARY_INTERVAL_MS, useRoomsSummary } from "./useRoomsSummary";

const body = {
  rooms: 3,
  players: 9,
  list: [
    { name: "Arena", players: 7, maxPlayers: 20 },
    { name: null, players: 2, maxPlayers: 20 },
  ],
};

function setup(reply: AccountReply | Error = { status: 200, data: body }) {
  const request = vi.fn(async (_call: AccountCall): Promise<AccountReply> => {
    if (reply instanceof Error) throw reply;
    return reply;
  });
  const rooms = useRoomsSummary({ managerUrl: "http://manager.test/", http: { request } });
  return { rooms, request };
}

describe("parseRoomsSummary", () => {
  it("reads the totals and the rooms", () => {
    expect(parseRoomsSummary(body)).toEqual({
      rooms: 3,
      players: 9,
      list: [
        { name: "Arena", players: 7, maxPlayers: 20 },
        { name: null, players: 2, maxPlayers: 20 },
      ],
    });
  });

  it("takes an answer without a list as no rooms to list", () => {
    expect(parseRoomsSummary({ rooms: 1, players: 2 })).toEqual({ rooms: 1, players: 2, list: [] });
  });

  it("keeps only what the lobby shows of a room, so nothing in it can join one", () => {
    const [room] = parseRoomsSummary({ rooms: 1, players: 1, list: [{ id: "r1", code: "QWERTY", server: "http://a", name: "Arena", players: 1, maxPlayers: 4 }] }).list;

    expect(Object.keys(room).sort()).toEqual(["maxPlayers", "name", "players"]);
  });

  it("gives a blank name as no name, and trims one", () => {
    const { list } = parseRoomsSummary({ rooms: 2, players: 0, list: [{ name: "  ", players: 0, maxPlayers: 4 }, { name: " Arena ", players: 0, maxPlayers: 4 }] });

    expect(list.map((room) => room.name)).toEqual([null, "Arena"]);
  });

  it("leaves out a room without a player count, and takes a missing size as unknown", () => {
    const { list } = parseRoomsSummary({ rooms: 2, players: 1, list: [{ name: "Broken" }, "nonsense", { name: "Arena", players: 1 }] });

    expect(list).toEqual([{ name: "Arena", players: 1, maxPlayers: 0 }]);
  });

  it.each([null, "text", {}, { rooms: "3", players: 1 }, { rooms: 1 }, { rooms: -1, players: 0 }, { rooms: 1, players: Number.NaN }])(
    "refuses %j",
    (data) => {
      expect(() => parseRoomsSummary(data)).toThrow();
    }
  );
});

describe("useRoomsSummary", () => {
  it("asks the manager for the summary, without a token", async () => {
    const { rooms, request } = setup();

    await rooms.load();

    expect(request).toHaveBeenCalledWith({ method: "GET", url: "http://manager.test/rooms/summary" });
    expect(rooms.status.value).toBe("ready");
    expect(rooms.summary.value?.rooms).toBe(3);
    expect(rooms.summary.value?.players).toBe(9);
    expect(rooms.summary.value?.list).toHaveLength(2);
  });

  it("is loading until the answer comes", () => {
    const { rooms } = setup();

    expect(rooms.status.value).toBe("loading");
    expect(rooms.summary.value).toBeNull();
  });

  it("is ready with no rooms when none is open", async () => {
    const { rooms } = setup({ status: 200, data: { rooms: 0, players: 0, list: [] } });

    await rooms.load();

    expect(rooms.status.value).toBe("ready");
    expect(rooms.summary.value).toEqual({ rooms: 0, players: 0, list: [] });
  });

  it.each([
    ["the manager answers an error", { status: 500 } as AccountReply],
    ["the answer is not a summary", { status: 200, data: "<html>" } as AccountReply],
    ["nothing comes back", new Error("Network Error")],
  ])("is an error when %s", async (_name, reply) => {
    const { rooms } = setup(reply);

    await rooms.load();

    expect(rooms.status.value).toBe("error");
    expect(rooms.summary.value).toBeNull();
  });

  it("asks again every ten seconds while started", async () => {
    vi.useFakeTimers();
    try {
      const request = vi.fn(async (): Promise<AccountReply> => ({ status: 200, data: body }));
      const rooms = useRoomsSummary({ managerUrl: "http://manager.test", http: { request }, isHidden: () => false });

      rooms.start();
      await vi.advanceTimersByTimeAsync(ROOMS_SUMMARY_INTERVAL_MS * 2);
      rooms.stop();
      await vi.advanceTimersByTimeAsync(ROOMS_SUMMARY_INTERVAL_MS * 2);

      expect(ROOMS_SUMMARY_INTERVAL_MS).toBe(10_000);
      expect(request).toHaveBeenCalledTimes(3);
    } finally {
      vi.useRealTimers();
    }
  });
});
