import { beforeEach, describe, expect, it, vi } from "vitest";
import { parseColorList, useAdminCosmetics, type AdminCosmetic, type CosmeticsHttp, type CosmeticsPayload } from "./useAdminCosmetics";
import { ADMIN_KEY_STORAGE_KEY } from "./useAdminRooms";

class MemoryStorage {
  values = new Map<string, string>();
  getItem = (key: string) => this.values.get(key) ?? null;
  setItem = (key: string, value: string) => void this.values.set(key, value);
  removeItem = (key: string) => void this.values.delete(key);
}

const crimson: AdminCosmetic = { id: "skin-crimson", kind: "skin", price: 100, colors: ["#e5383b"], step: 1, enabled: true, names: {} };
const payload: CosmeticsPayload = {
  cosmetics: [crimson, { id: "glow-old", kind: "glow", price: 5, colors: ["#ffffff"], step: 1, enabled: false, names: { en: "Old light" } }],
  kinds: ["skin", "glow", "background"],
  writable: true,
};

const failure = (status: number, serverMessage?: string) => Object.assign(new Error(`HTTP ${status}`), { status, serverMessage });

let http: { get: ReturnType<typeof vi.fn>; put: ReturnType<typeof vi.fn>; delete: ReturnType<typeof vi.fn> };
let storage: MemoryStorage;

const create = (key: string | null = "secret") => {
  if (key) storage.setItem(ADMIN_KEY_STORAGE_KEY, key);
  return useAdminCosmetics({ managerUrl: "http://manager.test/", http: http as unknown as CosmeticsHttp, storage });
};

beforeEach(() => {
  http = { get: vi.fn(async () => payload), put: vi.fn(async () => undefined), delete: vi.fn(async () => undefined) };
  storage = new MemoryStorage();
});

describe("parseColorList", () => {
  it("splits what was typed on commas and spaces, lowers it, and adds the hash left out", () => {
    expect(parseColorList(" #FF0000, 00ff00  #0000ff;abcdef ")).toEqual(["#ff0000", "#00ff00", "#0000ff", "#abcdef"]);
    expect(parseColorList("  ")).toEqual([]);
  });
});

describe("useAdminCosmetics", () => {
  it("loads every cosmetic, the kinds, and whether they can be changed", async () => {
    const admin = create();

    await admin.load();

    expect(http.get).toHaveBeenCalledWith("http://manager.test/admin/cosmetics", "secret");
    expect(admin.status.value).toBe("ready");
    expect(admin.entries.value.map((entry) => entry.id)).toEqual(["skin-crimson", "glow-old"]);
    expect(admin.kinds.value).toEqual(["skin", "glow", "background"]);
    expect(admin.writable.value).toBe(true);
  });

  it("asks nothing without a key", async () => {
    const admin = create(null);

    await admin.load();

    expect(http.get).not.toHaveBeenCalled();
    expect(admin.status.value).toBe("idle");
  });

  it("is signed out when the key is refused, and says error when the manager cannot answer", async () => {
    http.get.mockRejectedValueOnce(failure(401));
    const refused = create();
    await refused.load();
    expect([refused.status.value, refused.error.value]).toEqual(["signedOut", "invalidKey"]);

    http.get.mockRejectedValueOnce(failure(500));
    const broken = create();
    await broken.load();
    expect([broken.status.value, broken.error.value]).toEqual(["error", "unavailable"]);
  });

  it("saves a cosmetic without the names left empty, and reads the list again", async () => {
    const admin = create();

    const saved = await admin.save({ ...crimson, price: 150, names: { en: " Red ", pt: "  " } });

    expect(saved).toBe(true);
    expect(http.put).toHaveBeenCalledWith("http://manager.test/admin/cosmetics/skin-crimson", "secret", {
      kind: "skin",
      price: 150,
      colors: ["#e5383b"],
      step: 1,
      enabled: true,
      names: { en: "Red" },
      style: null,
      unlockedBy: null,
    });
    expect(http.get).toHaveBeenCalledTimes(1);
  });

  it("saves the style and the achievement that gives a cosmetic, and loads the styles of each kind", async () => {
    http.get.mockResolvedValue({ ...payload, styles: { skin: ["flow", "gradient"] } });
    const admin = create();

    await admin.load();
    await admin.save({ ...crimson, style: "flow", unlockedBy: " slayer " });

    expect(admin.styles.value).toEqual({ skin: ["flow", "gradient"] });
    expect(http.put.mock.calls[0][2]).toMatchObject({ style: "flow", unlockedBy: "slayer" });
  });

  it("has no styles when an older manager says none", async () => {
    const admin = create();

    await admin.load();

    expect(admin.styles.value).toEqual({});
  });

  it("says what the server refused in a save, and does not read the list again", async () => {
    http.put.mockRejectedValueOnce(failure(400, "invalidColors"));
    const admin = create();

    expect(await admin.save(crimson)).toBe(false);

    expect(admin.error.value).toBe("invalidColors");
    expect(http.get).not.toHaveBeenCalled();
  });

  it("removes a cosmetic, and says when somebody owns it", async () => {
    const admin = create();
    expect(await admin.remove("glow-old")).toBe(true);
    expect(http.delete).toHaveBeenCalledWith("http://manager.test/admin/cosmetics/glow-old", "secret");

    http.delete.mockRejectedValueOnce(failure(409, "inUse"));
    expect(await admin.remove("skin-crimson")).toBe(false);
    expect(admin.error.value).toBe("inUse");
  });
});
