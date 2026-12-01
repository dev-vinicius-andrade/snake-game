import { beforeEach, describe, expect, it, vi } from "vitest";
import { goldRushExample } from "@/game/customEventForm";
import { ADMIN_KEY_STORAGE_KEY } from "./useAdminRooms";
import { isCheck, outcomeOf, useAdminCustomEvents, type CustomEventsHttp } from "./useAdminCustomEvents";

const BASE = "http://manager.test/admin/custom-events";

const failure = (status: number, data?: unknown) => Object.assign(new Error("failed"), { status, data });

const listReply = {
  events: [{ event: { ...goldRushExample(), status: "Trial" }, cost: { objects: 1, snapshotBytes: 105, danger: 12 } }, { event: "broken" }],
  isOwner: false,
  options: { sounds: ["shower", "rush"], effects: [{ effect: "Armor", maxAmount: 1, isShare: true, isSwitch: false }], limits: { maxEffects: 6 } },
};

let http: { get: ReturnType<typeof vi.fn>; put: ReturnType<typeof vi.fn>; post: ReturnType<typeof vi.fn>; delete: ReturnType<typeof vi.fn> };
let stored: Record<string, string>;

function make() {
  const storage = {
    getItem: (key: string) => stored[key] ?? null,
    setItem: (key: string, value: string) => void (stored[key] = value),
    removeItem: (key: string) => void delete stored[key],
  };
  return useAdminCustomEvents({ managerUrl: "http://manager.test/", http: http as unknown as CustomEventsHttp, storage });
}

beforeEach(() => {
  stored = { [ADMIN_KEY_STORAGE_KEY]: "secret" };
  http = {
    get: vi.fn(async () => structuredClone(listReply)),
    put: vi.fn(async (_url: string, _key: string, body: unknown) => body),
    post: vi.fn(async () => ({ problems: [], cost: { objects: 1, snapshotBytes: 105, danger: 12 } })),
    delete: vi.fn(async () => undefined),
  };
});

describe("useAdminCustomEvents", () => {
  it("loads the recipes with their cost, whether this is the owner, and the options, skipping what is not a recipe", async () => {
    const events = make();
    await events.load();

    expect(http.get).toHaveBeenCalledWith(BASE, "secret");
    expect(events.status.value).toBe("ready");
    expect(events.entries.value.map((entry) => [entry.event.id, entry.event.status, entry.cost.danger])).toEqual([["gold-rush", "Trial", 12]]);
    expect(events.isOwner.value).toBe(false);
    expect(events.options.value.sounds).toEqual(["shower", "rush"]);
    expect(events.options.value.effects[0].effect).toBe("Armor");
  });

  it("does nothing without a key, and signs out when the key is refused", async () => {
    stored = {};
    const none = make();
    await none.load();
    expect(http.get).not.toHaveBeenCalled();

    stored = { [ADMIN_KEY_STORAGE_KEY]: "secret" };
    http.get.mockRejectedValue(failure(401));
    const events = make();
    await events.load();
    expect(events.status.value).toBe("signedOut");
  });

  it("checks a recipe without saving it, and gives the problems and the cost", async () => {
    http.post.mockResolvedValue({ problems: ["Event 'gold-rush': the English name is missing."], cost: { objects: 0, snapshotBytes: 60, danger: 0 } });
    const events = make();
    const result = await events.check({ ...goldRushExample(), nameEn: "" });

    expect(http.post).toHaveBeenCalledWith(`${BASE}/check`, "secret", expect.objectContaining({ id: "gold-rush" }));
    expect(isCheck(result)).toBe(true);
    if (isCheck(result)) {
      expect(result.problems).toEqual(["Event 'gold-rush': the English name is missing."]);
      expect(result.cost?.snapshotBytes).toBe(60);
    }
    expect(http.put).not.toHaveBeenCalled();
  });

  it("saves to the recipe's id and loads the list again", async () => {
    const events = make();
    const result = await events.save(goldRushExample());

    expect(result.outcome).toBe("done");
    expect(http.put).toHaveBeenCalledWith(`${BASE}/gold-rush`, "secret", expect.objectContaining({ id: "gold-rush", nameEn: "Gold rush" }));
    expect(http.get).toHaveBeenCalledTimes(1);
  });

  it("gives the server's problems when it refuses a recipe", async () => {
    http.put.mockRejectedValue(failure(400, { error: "a b", problems: ["Event 'x': it needs at least one effect."] }));
    const result = await make().save(goldRushExample());

    expect(result).toEqual({ outcome: "invalid", problems: ["Event 'x': it needs at least one effect."] });
  });

  it("tells the owner rule apart from a refused credential", async () => {
    http.put.mockRejectedValue(failure(403, { error: "ownerOnly", message: "Only the owner" }));
    const events = make();
    expect((await events.save(goldRushExample())).outcome).toBe("ownerOnly");
    expect(events.status.value).not.toBe("signedOut");

    http.put.mockRejectedValue(failure(403));
    expect((await events.save(goldRushExample())).outcome).toBe("signedOut");
    expect(events.status.value).toBe("signedOut");
  });

  it("changes the status and removes a recipe, noting a failure", async () => {
    const events = make();
    expect((await events.setStatus("gold-rush", "Off")).outcome).toBe("done");
    expect(http.put).toHaveBeenCalledWith(`${BASE}/gold-rush/status`, "secret", { status: "Off" });

    http.put.mockRejectedValue(failure(403, { error: "ownerOnly" }));
    expect((await events.setStatus("gold-rush", "Live")).outcome).toBe("ownerOnly");
    expect(events.error.value).toBe("ownerOnly");

    expect((await events.remove("gold-rush")).outcome).toBe("done");
    expect(http.delete).toHaveBeenCalledWith(`${BASE}/gold-rush`, "secret");
    expect(events.error.value).toBeNull();
  });

  it("starts an event now in a room, and says why it could not", async () => {
    const events = make();
    expect((await events.startNow("gold-rush", "room-1")).outcome).toBe("done");
    expect(http.post).toHaveBeenCalledWith(`${BASE}/gold-rush/start/room-1`, "secret");

    http.post.mockRejectedValue(failure(409, { error: "notNow" }));
    expect((await events.startNow("gold-rush", "room-1")).outcome).toBe("notNow");
    http.post.mockRejectedValue(failure(404));
    expect((await events.startNow("gold-rush", "room-1")).outcome).toBe("notFound");
    http.post.mockRejectedValue(failure(502));
    expect((await events.startNow("gold-rush", "room-1")).outcome).toBe("serverUnreachable");
  });
});

describe("outcomeOf", () => {
  it("reads a 400 without a list of problems as its error, and anything unknown as unavailable", () => {
    expect(outcomeOf(failure(400, { error: "That is not a custom event." }))).toEqual({ outcome: "invalid", problems: ["That is not a custom event."] });
    expect(outcomeOf(new Error("network")).outcome).toBe("unavailable");
  });
});
