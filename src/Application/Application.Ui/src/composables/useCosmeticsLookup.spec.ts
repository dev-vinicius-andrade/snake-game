import { beforeEach, describe, expect, it, vi } from "vitest";
import { shopShelves } from "@/game/shop";
import { parseCosmetics } from "@/render/cosmetics";
import type { AccountCall, AccountReply } from "./useAccount";
import { ADMIN_KEY_STORAGE_KEY } from "./useAdminRooms";
import { useAdminCosmetics, type CosmeticsHttp } from "./useAdminCosmetics";
import { clearCosmeticsCache, cosmeticName, useCosmetics } from "./useCosmetics";

const HOUR = 3_600_000;
const onSale = [
  { id: "skin-crimson", kind: "skin", price: 100, colors: ["#e5383b"], step: 1, names: {} },
  { id: "drop-1", kind: "glow", price: 400, colors: ["#ffffff"], step: 1, names: { en: "Frost Aura", pt: "Aura de Gelo" }, until: "2026-12-03T00:00:00+00:00" },
  { id: "unique-1", kind: "trail", price: 2400, colors: ["#ffffff"], step: 1, names: { en: "Ember Trail" }, until: "2026-12-03T00:00:00+00:00", unique: true, soldOut: true },
];
const gone = { id: "drop-old", kind: "skin", price: 300, colors: ["#00ff00"], step: 1, names: { en: "Toxic Scales" }, until: "2026-11-20T00:00:00+00:00" };
const NOW = Date.parse("2026-12-01T09:00:00Z");

function setup(lookedUp: unknown[] = [gone]) {
  const request = vi.fn(async (call: AccountCall): Promise<AccountReply> => {
    if (call.url.includes("?ids=")) return { status: 200, data: lookedUp };
    return { status: 200, data: onSale };
  });
  return { shop: useCosmetics({ managerUrl: "http://manager.test/", http: { request } }), request };
}

const asked = (request: ReturnType<typeof vi.fn>) => request.mock.calls.map(([call]) => (call as AccountCall).url);
const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

beforeEach(() => clearCosmeticsCache());

describe("parseCosmetics with what is made for a day", () => {
  it("reads when a cosmetic leaves the shop, that it has one copy and that the copy is gone, and leaves them out otherwise", () => {
    const [plain, drop, unique] = parseCosmetics(onSale);

    expect([plain.until, plain.unique, plain.soldOut]).toEqual([undefined, undefined, undefined]);
    expect(drop.until).toBe(Date.parse("2026-12-03T00:00:00Z"));
    expect([unique.unique, unique.soldOut]).toEqual([true, true]);
    const odd = parseCosmetics([{ ...onSale[0], until: "soon", unique: "yes" }])[0];
    expect([odd.until, odd.unique]).toEqual([undefined, undefined]);
  });

  it("names one an administrator or the manager named in English only by that name in any language", () => {
    expect(cosmeticName(parseCosmetics(onSale)[2], "pt")).toBe("Ember Trail");
    expect(cosmeticName(parseCosmetics(onSale)[1], "pt")).toBe("Aura de Gelo");
  });
});

describe("shopShelves with what is made for a day", () => {
  const cosmetics = parseCosmetics([...onSale, gone]);

  it("puts what is in the shop for a while on a shelf of its own, first, with the hours it has left", () => {
    const shelves = shopShelves(cosmetics, null, NOW);

    expect(shelves.map((shelf) => [shelf.kind, shelf.entries.map((entry) => entry.cosmetic.id)])).toEqual([
      ["drops", ["drop-1", "unique-1"]],
      ["skin", ["skin-crimson"]],
    ]);
    expect(shelves[0].entries.map((entry) => entry.hoursLeft)).toEqual([39, 39]);
    expect(shelves[1].entries[0].hoursLeft).toBeUndefined();
  });

  it("says one hour for less than an hour left", () => {
    const [drops] = shopShelves(cosmetics, null, Date.parse("2026-12-02T23:50:00Z"));

    expect(drops.entries[0].hoursLeft).toBe(1);
  });

  it("shows something whose time is over only to who owns it, with the others of its kind", () => {
    const after = NOW + 72 * HOUR;

    expect(shopShelves(cosmetics, null, after).map((shelf) => shelf.kind)).toEqual(["skin"]);
    expect(shopShelves(cosmetics, { owned: ["drop-old", "drop-1"], equipped: { glow: "drop-1" } }, after).map((shelf) => [shelf.kind, shelf.entries.map((entry) => [entry.cosmetic.id, entry.owned, entry.equipped])])).toEqual([
      ["skin", [["skin-crimson", false, false], ["drop-old", true, false]]],
      ["glow", [["drop-1", true, true]]],
    ]);
  });
});

describe("useCosmetics looking up what left the shop", () => {
  it("asks for the ids it does not know, once, and then finds them", async () => {
    const { shop, request } = setup();
    await shop.load();

    await shop.ensure(["drop-old", "skin-crimson", "drop-old", ""]);
    await shop.ensure(["drop-old"]);

    expect(asked(request)).toEqual(["http://manager.test/cosmetics", "http://manager.test/cosmetics?ids=drop-old"]);
    expect(shop.lookup("drop-old", "skin")?.colors).toEqual(["#00ff00"]);
    expect(shop.others.value.map((cosmetic) => cosmetic.id)).toEqual(["drop-old"]);
    expect(shop.cosmetics.value.map((cosmetic) => cosmetic.id)).toEqual(["skin-crimson", "drop-1", "unique-1"]);
  });

  it("asks for what the renderer did not find, the ids of one moment together, and never again for one nobody knows", async () => {
    const { shop, request } = setup([gone]);
    await shop.load();

    expect(shop.lookup("drop-old", "skin")).toBeUndefined();
    expect(shop.lookup("no-such", "glow")).toBeUndefined();
    expect(shop.lookup("drop-old", "skin")).toBeUndefined();
    await settle();
    shop.lookup("no-such", "glow");
    shop.lookup("skin-crimson", "glow");
    await settle();

    expect(asked(request)).toEqual(["http://manager.test/cosmetics", "http://manager.test/cosmetics?ids=drop-old,no-such"]);
    expect(shop.lookup("drop-old", "skin")?.id).toBe("drop-old");
  });

  it("asks for nothing before the shop is loaded, and draws plain what could not be asked for", async () => {
    const { shop, request } = setup();

    shop.lookup("drop-old", "skin");
    await settle();
    expect(request).not.toHaveBeenCalled();

    await shop.load();
    request.mockRejectedValueOnce(new Error("offline"));
    await shop.ensure(["drop-old"]);

    expect(shop.lookup("drop-old", "skin")).toBeUndefined();
  });
});

describe("useAdminCosmetics samples", () => {
  class MemoryStorage {
    values = new Map<string, string>([[ADMIN_KEY_STORAGE_KEY, "secret"]]);
    getItem = (key: string) => this.values.get(key) ?? null;
    setItem = (key: string, value: string) => void this.values.set(key, value);
    removeItem = (key: string) => void this.values.delete(key);
  }

  it("loads what the manager makes by itself and what it would make in the days to come", async () => {
    const sample = { id: "drop-20261201-1", kind: "skin", price: 300, colors: ["#ffffff"], step: 1, enabled: true, names: { en: "Bone Coat" }, unique: false };
    const get = vi.fn(async (url: string) =>
      url.includes("/samples")
        ? { days: [{ day: "2026-12-01", cosmetics: [sample] }, "nonsense"] }
        : { cosmetics: [], kinds: ["skin"], writable: true, drops: { enabled: false, perDay: 3, hours: 48, unique: true } }
    );
    const admin = useAdminCosmetics({ managerUrl: "http://manager.test/", http: { get, put: vi.fn(), delete: vi.fn() } as unknown as CosmeticsHttp, storage: new MemoryStorage() });

    await admin.load();
    await admin.loadSamples(3);

    expect(admin.drops.value).toEqual({ enabled: false, perDay: 3, hours: 48, unique: true });
    expect(get).toHaveBeenLastCalledWith("http://manager.test/admin/cosmetics/samples?days=3", "secret");
    expect(admin.samples.value).toEqual([{ day: "2026-12-01", cosmetics: [sample] }]);
  });
});
