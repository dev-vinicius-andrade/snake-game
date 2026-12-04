import { beforeEach, describe, expect, it, vi } from "vitest";
import type { AccountCall, AccountReply } from "./useAccount";
import { clearCosmeticsCache, cosmeticName, useCosmetics } from "./useCosmetics";

/**
 * The shop list of the cosmetics (docs/COSMETICS.md) as the game, the shop and the lobby share it: loaded once per manager, a failure
 * not kept, ids that left the shop asked for in batches. What the renderer asks for later is in useCosmeticsLookup.spec.ts.
 */
const MANAGER = "http://manager.test";
const crimson = { id: "skin-crimson", kind: "skin", price: 100, colors: ["#e5383b"], step: 1, names: {} };
const fire = { id: "glow-fire", kind: "glow", price: 250, colors: ["#ff8800"], step: 1, names: {} };

type Answer = AccountReply | ((call: AccountCall) => AccountReply | Promise<AccountReply>);

function fakeHttp(shop: Answer = { status: 200, data: [crimson, fire] }, lookedUp: Answer = { status: 200, data: [] }) {
  const request = vi.fn(async (call: AccountCall): Promise<AccountReply> => {
    const answer = call.url.includes("?ids=") ? lookedUp : shop;
    return typeof answer === "function" ? answer(call) : answer;
  });
  return { request };
}

const urls = (http: ReturnType<typeof fakeHttp>) => http.request.mock.calls.map(([call]) => call.url);

beforeEach(() => clearCosmeticsCache());

describe("useCosmetics load", () => {
  it("asks the manager for the shop and finds each cosmetic by id and kind", async () => {
    const http = fakeHttp();
    const shop = useCosmetics({ managerUrl: MANAGER, http });

    await shop.load();

    expect(http.request).toHaveBeenCalledWith({ method: "GET", url: `${MANAGER}/cosmetics` });
    expect(shop.cosmetics.value.map((cosmetic) => cosmetic.id)).toEqual(["skin-crimson", "glow-fire"]);
    expect(shop.lookup("skin-crimson", "skin")?.colors).toEqual(["#e5383b"]);
    expect(shop.lookup("glow-fire", "glow")?.id).toBe("glow-fire");
  });

  it("finds nothing for another kind than the cosmetic's, or for no id", async () => {
    const shop = useCosmetics({ managerUrl: MANAGER, http: fakeHttp() });
    await shop.load();

    expect(shop.lookup("skin-crimson", "glow")).toBeUndefined();
    expect(shop.lookup(undefined, "skin")).toBeUndefined();
  });

  it("asks once for the whole page: callers at the same moment, and callers after it loaded, share one list", async () => {
    const http = fakeHttp();
    const game = useCosmetics({ managerUrl: MANAGER, http });
    const lobby = useCosmetics({ managerUrl: `${MANAGER}//`, http });

    await Promise.all([game.load(), lobby.load()]);
    await game.load();

    expect(http.request).toHaveBeenCalledTimes(1);
    expect(lobby.cosmetics).toBe(game.cosmetics);
  });

  it("keeps a list per manager", async () => {
    const http = fakeHttp();
    await useCosmetics({ managerUrl: MANAGER, http }).load();
    await useCosmetics({ managerUrl: "http://other.test", http }).load();

    expect(urls(http)).toEqual([`${MANAGER}/cosmetics`, "http://other.test/cosmetics"]);
  });

  it.each([
    ["answers with an error", () => ({ status: 503 })],
    [
      "cannot be reached",
      () => {
        throw new Error("offline");
      },
    ],
  ])("never rejects when the manager %s, finds nothing, and asks again on the next load", async (_, failing) => {
    let fails = true;
    const http = fakeHttp((call) => (fails ? failing() : { status: 200, data: [crimson] }));
    const shop = useCosmetics({ managerUrl: MANAGER, http });

    await expect(shop.load()).resolves.toBeUndefined();
    expect(shop.cosmetics.value).toEqual([]);
    expect(shop.lookup("skin-crimson", "skin")).toBeUndefined();

    fails = false;
    await shop.load();

    expect(http.request).toHaveBeenCalledTimes(2);
    expect(shop.lookup("skin-crimson", "skin")?.id).toBe("skin-crimson");
  });
});

describe("useCosmetics ensure", () => {
  it("asks only for ids it does not know, once each, leaving out empty ones", async () => {
    const http = fakeHttp(undefined, { status: 200, data: [{ ...crimson, id: "drop-old", names: { en: "Old" } }] });
    const shop = useCosmetics({ managerUrl: MANAGER, http });
    await shop.load();

    await shop.ensure(["skin-crimson", "", "drop-old", "drop-old", "gone-forever"]);
    await shop.ensure(["drop-old", "gone-forever"]);

    expect(urls(http)).toEqual([`${MANAGER}/cosmetics`, `${MANAGER}/cosmetics?ids=drop-old,gone-forever`]);
    expect(shop.others.value.map((cosmetic) => cosmetic.id)).toEqual(["drop-old"]);
    expect(shop.lookup("drop-old", "skin")?.id).toBe("drop-old");
  });

  it("asks for at most 50 ids in one call", async () => {
    const http = fakeHttp(undefined, { status: 200, data: [] });
    const shop = useCosmetics({ managerUrl: MANAGER, http });
    const ids = Array.from({ length: 120 }, (_, index) => `id-${index}`);

    await shop.ensure(ids);

    const asked = urls(http).map((url) => url.split("?ids=")[1].split(","));
    expect(asked.map((batch) => batch.length)).toEqual([50, 50, 20]);
    expect(asked.flat()).toEqual(ids);
  });

  it("encodes the ids it asks for", async () => {
    const http = fakeHttp();
    await useCosmetics({ managerUrl: MANAGER, http }).ensure(["a b/c"]);

    expect(urls(http)).toEqual([`${MANAGER}/cosmetics?ids=a%20b%2Fc`]);
  });

  it("does not ask again for ids of a call that failed, and never rejects", async () => {
    const http = fakeHttp(undefined, () => {
      throw new Error("offline");
    });
    const shop = useCosmetics({ managerUrl: MANAGER, http });

    await expect(shop.ensure(["drop-1"])).resolves.toBeUndefined();
    await shop.ensure(["drop-1"]);

    expect(http.request).toHaveBeenCalledTimes(1);
    expect(shop.others.value).toEqual([]);
  });

  it("does not add twice a cosmetic it already knows when the manager sends it again", async () => {
    const http = fakeHttp(undefined, { status: 200, data: [crimson, { ...fire, id: "drop-2" }] });
    const shop = useCosmetics({ managerUrl: MANAGER, http });
    await shop.load();

    await shop.ensure(["drop-2"]);

    expect(shop.others.value.map((cosmetic) => cosmetic.id)).toEqual(["drop-2"]);
  });
});

describe("cosmeticName", () => {
  const named = (id: string, names: Record<string, string>) => ({ id, names });

  it("takes what an administrator wrote for the language first", () => {
    expect(cosmeticName(named("skin-crimson", { pt: "Vermelho", en: "Red" }), "pt")).toBe("Vermelho");
  });

  it("then the site's own name in the language", () => {
    expect(cosmeticName(named("skin-crimson", { en: "Red" }), "pt")).toBe("Carmesim");
  });

  it("then the administrator's English name, then the site's English name", () => {
    expect(cosmeticName(named("custom-1", { en: "Custom" }), "pt")).toBe("Custom");
    expect(cosmeticName(named("skin-crimson", {}), "de")).toBe("Crimson");
  });

  it("then the id", () => {
    expect(cosmeticName(named("custom-2", {}), "pt")).toBe("custom-2");
  });
});
