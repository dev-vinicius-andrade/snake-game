import { beforeEach, describe, expect, it, vi } from "vitest";
import { ACCOUNT_CREDENTIAL } from "./adminAuth";
import { useAdminMcp, type McpHttp } from "./useAdminMcp";
import { ADMIN_KEY_STORAGE_KEY } from "./useAdminRooms";

class MemoryStorage {
  values = new Map<string, string>();
  getItem = (key: string) => this.values.get(key) ?? null;
  setItem = (key: string, value: string) => void this.values.set(key, value);
  removeItem = (key: string) => void this.values.delete(key);
}

const entry = (id: number) => ({ id, at: "2026-12-01T12:00:00+00:00", keyLevel: "admin", keyLabel: "admin-1", tool: "change_zone", summary: `change ${id}`, outcome: "applied" });

const answer = (items: ReturnType<typeof entry>[], total: number, skip = 0) => ({
  status: { on: true, keys: { read: 1, admin: 1 }, notes: [] },
  address: "/api/mcp",
  tools: [{ name: "rooms", description: "rooms", kind: "read", level: "read", twoCalls: false, inputs: [] }],
  guarantees: ["Every change takes two calls."],
  history: { stored: true, total, skip, take: 25, items, note: null },
});

const failure = (status: number) => Object.assign(new Error(`HTTP ${status}`), { status });

let http: { get: ReturnType<typeof vi.fn> };
let storage: MemoryStorage;

const create = (key: string | null = "secret") => {
  if (key) storage.setItem(ADMIN_KEY_STORAGE_KEY, key);
  return useAdminMcp({ managerUrl: "http://manager.test/", http: http as unknown as McpHttp, storage });
};

beforeEach(() => {
  http = { get: vi.fn(async () => answer([entry(3), entry(2), entry(1)], 3)) };
  storage = new MemoryStorage();
});

describe("useAdminMcp", () => {
  it("reads the status, the tools, the guarantees and the newest changes with one call", async () => {
    const mcp = create();

    await mcp.load();

    expect(http.get).toHaveBeenCalledWith("http://manager.test/admin/mcp?skip=0&take=25", "secret");
    expect(mcp.status.value).toBe("ready");
    expect(mcp.data.value?.status.on).toBe(true);
    expect(mcp.data.value?.tools.map((tool) => tool.name)).toEqual(["rooms"]);
    expect(mcp.data.value?.history.items.map((item) => item.summary)).toEqual(["change 3", "change 2", "change 1"]);
  });

  it("does nothing without a way into the admin api, and asks with the signed in account too", async () => {
    await create(null).load();
    expect(http.get).not.toHaveBeenCalled();

    await create(ACCOUNT_CREDENTIAL).load();
    expect(http.get).toHaveBeenCalledWith("http://manager.test/admin/mcp?skip=0&take=25", ACCOUNT_CREDENTIAL);
  });

  it("loads the next page after the ones shown, from where they end", async () => {
    http.get.mockResolvedValueOnce(answer([entry(4), entry(3)], 4)).mockResolvedValueOnce(answer([entry(2), entry(1)], 4, 2));
    const mcp = create();
    await mcp.load();

    await mcp.loadMore();

    expect(http.get).toHaveBeenLastCalledWith("http://manager.test/admin/mcp?skip=2&take=25", "secret");
    expect(mcp.data.value?.history.items.map((item) => item.id)).toEqual([4, 3, 2, 1]);
    expect(mcp.loadingMore.value).toBe(false);
  });

  it("signs out when the manager refuses the credential, and says it could not be reached otherwise", async () => {
    http.get.mockRejectedValueOnce(failure(401));
    const refused = create();
    await refused.load();
    expect(refused.status.value).toBe("signedOut");
    expect(refused.error.value).toBe("invalidKey");

    http.get.mockRejectedValueOnce(failure(500));
    const down = create();
    await down.load();
    expect(down.status.value).toBe("error");
    expect(down.error.value).toBe("unavailable");
  });

  it("does not take an answer that is not the endpoint's for one", async () => {
    http.get.mockResolvedValueOnce({ hello: "world" });
    const mcp = create();

    await mcp.load();

    expect(mcp.status.value).toBe("error");
    expect(mcp.error.value).toBe("unexpected");
    expect(mcp.data.value).toBeNull();
  });
});
