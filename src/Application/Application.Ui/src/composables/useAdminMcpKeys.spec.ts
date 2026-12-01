import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ACCOUNT_CREDENTIAL } from "./adminAuth";
import { useAdminMcpKeys, type McpKeysHttp } from "./useAdminMcpKeys";
import { ADMIN_KEY_STORAGE_KEY } from "./useAdminRooms";

class MemoryStorage {
  values = new Map<string, string>();
  getItem = (key: string) => this.values.get(key) ?? null;
  setItem = (key: string, value: string) => void this.values.set(key, value);
  removeItem = (key: string) => void this.values.delete(key);
}

// A made-up key for these tests only.
const NEW_KEY = "snk_admin_testOnlyNotARealKey0123456789abcdefghijk";

const listAnswer = (canManage = true) => ({
  canManage,
  available: true,
  note: null,
  limits: { maxActive: 20, maxLabel: 32, expiries: ["never", "30d", "90d", "1y"] },
  keys: [
    { id: null, label: "admin-1", level: "admin", source: "settings", state: "active" },
    { id: "k1", label: "Laptop", level: "admin", source: "page", prefix: "snk_admin_testOn", state: "active" },
  ],
});

const failure = (status: number, code?: string) => Object.assign(new Error(`HTTP ${status}`), { status, code });

let http: { get: ReturnType<typeof vi.fn>; post: ReturnType<typeof vi.fn>; delete: ReturnType<typeof vi.fn> };
let storage: MemoryStorage;

const create = (credential: string | null = "secret") => {
  if (credential) storage.setItem(ADMIN_KEY_STORAGE_KEY, credential);
  return useAdminMcpKeys({ managerUrl: "http://manager.test/", http: http as unknown as McpKeysHttp, storage });
};

beforeEach(() => {
  http = {
    get: vi.fn(async () => listAnswer()),
    post: vi.fn(async () => ({ key: NEW_KEY, entry: { id: "k2", label: "Desk", level: "admin", source: "page", prefix: "snk_admin_testOn", state: "active" } })),
    delete: vi.fn(async () => undefined),
  };
  storage = new MemoryStorage();
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe("useAdminMcpKeys", () => {
  it("reads the list with the admin credential, the signed in account too", async () => {
    const keys = create();
    await keys.load();

    expect(http.get).toHaveBeenCalledWith("http://manager.test/admin/mcp/keys", "secret");
    expect(keys.status.value).toBe("ready");
    expect(keys.list.value?.keys.map((entry) => entry.label)).toEqual(["admin-1", "Laptop"]);

    await create(ACCOUNT_CREDENTIAL).load();
    expect(http.get).toHaveBeenLastCalledWith("http://manager.test/admin/mcp/keys", ACCOUNT_CREDENTIAL);
  });

  it("does nothing without a way into the admin api", async () => {
    const keys = create(null);

    await keys.load();
    expect(await keys.create({ label: "x", level: "read", expiry: "never" })).toBe(false);

    expect(http.get).not.toHaveBeenCalled();
    expect(http.post).not.toHaveBeenCalled();
  });

  it("makes a key, holds it to show once, reads the list again, and forgets it", async () => {
    const keys = create();

    const made = await keys.create({ label: "Desk", level: "admin", expiry: "90d" });

    expect(made).toBe(true);
    expect(http.post).toHaveBeenCalledWith("http://manager.test/admin/mcp/keys", { label: "Desk", level: "admin", expiry: "90d" }, "secret");
    expect(keys.revealed.value?.key).toBe(NEW_KEY);
    expect(http.get).toHaveBeenCalledTimes(1);
    keys.forget();
    expect(keys.revealed.value).toBeNull();
  });

  it("never writes the new key to storage, the URL or the console", async () => {
    const log = vi.spyOn(console, "log");
    const warn = vi.spyOn(console, "warn");
    const error = vi.spyOn(console, "error");
    const keys = create();
    const before = typeof window === "undefined" ? "" : window.location.href;

    await keys.create({ label: "Desk", level: "admin", expiry: "never" });

    expect([...storage.values.values()]).not.toContain(NEW_KEY);
    expect([...storage.values.values()].join()).not.toContain("snk_");
    for (const spy of [log, warn, error]) expect(JSON.stringify(spy.mock.calls)).not.toContain(NEW_KEY);
    if (typeof window !== "undefined") expect(window.location.href).toBe(before);
  });

  it("does not sign out when making a key is refused as owner only, and says why", async () => {
    http.post.mockRejectedValueOnce(failure(403, "ownerOnly"));
    const keys = create(ACCOUNT_CREDENTIAL);
    await keys.load();

    expect(await keys.create({ label: "Mine", level: "admin", expiry: "never" })).toBe(false);

    expect(keys.status.value).toBe("ready");
    expect(keys.error.value).toBe("ownerOnly");
    expect(keys.revealed.value).toBeNull();
  });

  it("says why a key was refused, in the manager's code", async () => {
    http.post.mockRejectedValueOnce(failure(409, "tooManyKeys")).mockRejectedValueOnce(failure(409, "labelTaken")).mockRejectedValueOnce(failure(409, "whatever"));
    const keys = create();

    await keys.create({ label: "A", level: "read", expiry: "never" });
    expect(keys.error.value).toBe("tooManyKeys");
    await keys.create({ label: "A", level: "read", expiry: "never" });
    expect(keys.error.value).toBe("labelTaken");
    await keys.create({ label: "A", level: "read", expiry: "never" });
    expect(keys.error.value).toBe("unavailable");
  });

  it("signs out when the credential is refused, on the list (401 or 403) and on a write (401)", async () => {
    http.get.mockRejectedValueOnce(failure(403));
    const refused = create();
    await refused.load();
    expect(refused.status.value).toBe("signedOut");
    expect(refused.error.value).toBe("invalidKey");

    http.post.mockRejectedValueOnce(failure(401));
    const expired = create();
    await expired.create({ label: "A", level: "read", expiry: "never" });
    expect(expired.status.value).toBe("signedOut");
  });

  it("revokes a key and reads the list again", async () => {
    const keys = create();

    expect(await keys.revoke("k1")).toBe(true);

    expect(http.delete).toHaveBeenCalledWith("http://manager.test/admin/mcp/keys/k1", "secret");
    expect(http.get).toHaveBeenCalledTimes(1);
  });

  it("says when a revoke is refused", async () => {
    http.delete.mockRejectedValueOnce(failure(409, "alreadyRevoked"));
    const keys = create();

    expect(await keys.revoke("k1")).toBe(false);

    expect(keys.error.value).toBe("alreadyRevoked");
  });

  it("does not take an answer that is not the endpoint's", async () => {
    http.get.mockResolvedValueOnce({ hello: "world" });
    http.post.mockResolvedValueOnce({ hello: "world" });
    const keys = create();

    await keys.load();
    expect(keys.status.value).toBe("error");
    expect(await keys.create({ label: "A", level: "read", expiry: "never" })).toBe(false);
    expect(keys.revealed.value).toBeNull();
  });
});
