import { beforeEach, describe, expect, it, vi } from "vitest";
import { ACCOUNT_TOKEN_STORAGE_KEY, tokenRejected, type AccountCall, type AccountReply, type AccountStorage } from "./useAccount";
import { clearCosmeticsCache, cosmeticName, useCosmetics } from "./useCosmetics";
import { parseWallet, useWallet } from "./useWallet";

function memoryStorage(initial: Record<string, string> = {}): AccountStorage {
  const data = { ...initial };
  return {
    getItem: (key) => data[key] ?? null,
    setItem: (key, value) => {
      data[key] = value;
    },
    removeItem: (key) => {
      delete data[key];
    },
  };
}

const shop = [
  { id: "skin-crimson", kind: "skin", price: 100, colors: ["#e5383b"], step: 1, names: {} },
  { id: "skin-admin", kind: "skin", price: 5, colors: ["#ffffff"], step: 1, names: { pt: "Feita à mão" } },
  { id: "glow-fire", kind: "glow", price: 600, colors: ["#ff7b00", "#ffd23f"], step: 1, names: {} },
  { id: "bg-midnight", kind: "background", price: 200, colors: ["#0b1026", "#1c2550"], step: 1, names: {} },
];
const walletBody = { coins: 250, owned: ["skin-crimson"], equipped: { skin: "skin-crimson" } };

function setup(answer: (call: AccountCall) => AccountReply | undefined = () => undefined, stored: Record<string, string> = { [ACCOUNT_TOKEN_STORAGE_KEY]: "tok-1" }) {
  const request = vi.fn(async (call: AccountCall): Promise<AccountReply> => {
    const given = answer(call);
    if (given) return given;
    if (call.url.endsWith("/cosmetics")) return { status: 200, data: shop };
    return { status: 200, data: walletBody };
  });
  const options = { managerUrl: "http://manager.test/", http: { request }, storage: memoryStorage(stored) };
  return { wallet: useWallet(options), cosmetics: useCosmetics(options), request };
}

describe("parseWallet", () => {
  it("reads coins, what is owned and what is worn, and makes anything odd safe", () => {
    expect(parseWallet({ coins: 12.7, owned: ["a", 3, ""], equipped: { skin: "a", glow: 5, hat: "h" } })).toEqual({ coins: 12, owned: ["a"], equipped: { skin: "a" } });
    expect(parseWallet(null)).toEqual({ coins: 0, owned: [], equipped: {} });
    expect(parseWallet({ coins: -5 })).toEqual({ coins: 0, owned: [], equipped: {} });
  });
});

describe("useCosmetics", () => {
  beforeEach(() => clearCosmeticsCache());

  it("loads the shop once for every part of the page that asks, and finds a cosmetic by id and kind", async () => {
    const { cosmetics, request } = setup();

    await Promise.all([cosmetics.load(), cosmetics.load()]);

    expect(request).toHaveBeenCalledTimes(1);
    expect(request).toHaveBeenCalledWith({ method: "GET", url: "http://manager.test/cosmetics" });
    expect(cosmetics.cosmetics.value.map((item) => item.id)).toEqual(["skin-crimson", "skin-admin", "glow-fire", "bg-midnight"]);
    expect(cosmetics.lookup("glow-fire", "glow")?.colors).toEqual(["#ff7b00", "#ffd23f"]);
    expect(cosmetics.lookup("glow-fire", "skin")).toBeUndefined();
  });

  it("leaves every snake plain when the shop cannot be loaded, and asks again the next time", async () => {
    let fail = true;
    const { cosmetics, request } = setup((call) => (call.url.endsWith("/cosmetics") && fail ? { status: 500 } : undefined));

    await cosmetics.load();
    expect(cosmetics.cosmetics.value).toEqual([]);
    expect(cosmetics.lookup("skin-crimson", "skin")).toBeUndefined();

    fail = false;
    await cosmetics.load();
    expect(request).toHaveBeenCalledTimes(2);
    expect(cosmetics.lookup("skin-crimson", "skin")).toBeDefined();
  });
});

describe("cosmeticName", () => {
  const crimson = { id: "skin-crimson", names: {} as Record<string, string> };
  const admin = { id: "skin-admin", names: { pt: "Feita à mão" } as Record<string, string> };

  it("is the name an administrator wrote for the language, else the name the site has, else the id", () => {
    expect(cosmeticName(admin, "pt")).toBe("Feita à mão");
    expect(cosmeticName(admin, "en")).toBe("skin-admin");
    expect(cosmeticName(crimson, "en")).toBe("Crimson");
    expect(cosmeticName(crimson, "pt")).toBe("Carmesim");
    expect(cosmeticName(crimson, "fr")).toBe("Crimson");
  });
});

describe("useWallet", () => {
  beforeEach(() => {
    clearCosmeticsCache();
    tokenRejected.value = false;
  });

  it("loads the wallet with the bearer token", async () => {
    const { wallet, request } = setup();

    await wallet.load();

    expect(request).toHaveBeenCalledWith({ method: "GET", url: "http://manager.test/accounts/me/wallet", token: "tok-1" });
    expect(wallet.status.value).toBe("ready");
    expect(wallet.wallet.value).toEqual({ coins: 250, owned: ["skin-crimson"], equipped: { skin: "skin-crimson" } });
  });

  it("is signed out without a token, and asks nothing", async () => {
    const { wallet, request } = setup(undefined, {});

    await wallet.load();

    expect(wallet.status.value).toBe("signedOut");
    expect(wallet.wallet.value).toBeNull();
    expect(request).not.toHaveBeenCalled();
  });

  it("is signed out when the manager refuses the token, and forgets it", async () => {
    const { wallet } = setup((call) => (call.url.endsWith("/wallet") ? { status: 401, data: { error: "invalidToken" } } : undefined));

    await wallet.load();

    expect(wallet.status.value).toBe("signedOut");
    expect(tokenRejected.value).toBe(true);
  });

  it("says error when the wallet cannot be read", async () => {
    const { wallet } = setup((call) => (call.url.endsWith("/wallet") ? { status: 500 } : undefined));

    await wallet.load();

    expect(wallet.status.value).toBe("error");
  });

  it("buys, and has the wallet the manager answers with", async () => {
    const { wallet, request } = setup((call) =>
      call.method === "POST" ? { status: 200, data: { coins: 50, owned: ["skin-crimson", "bg-midnight"], equipped: { skin: "skin-crimson" } } } : undefined
    );
    await wallet.load();

    const refused = await wallet.buy("bg-midnight");

    expect(refused).toBeNull();
    expect(request).toHaveBeenLastCalledWith({ method: "POST", url: "http://manager.test/accounts/me/cosmetics/bg-midnight/buy", token: "tok-1" });
    expect(wallet.wallet.value?.coins).toBe(50);
    expect(wallet.wallet.value?.owned).toContain("bg-midnight");
  });

  it("says why a purchase was refused, and the wallet stays", async () => {
    const { wallet } = setup((call) => (call.method === "POST" ? { status: 409, data: { error: "notEnoughCoins" } } : undefined));
    await wallet.load();

    expect(await wallet.buy("glow-fire")).toBe("notEnoughCoins");
    expect(wallet.wallet.value?.coins).toBe(250);
  });

  it("wears and takes off", async () => {
    const { wallet, request } = setup((call) => (call.method === "PUT" ? { status: 200, data: { coins: 250, owned: ["skin-crimson"], equipped: {} } } : undefined));
    await wallet.load();

    expect(await wallet.equip("skin", null)).toBeNull();

    expect(request).toHaveBeenLastCalledWith({ method: "PUT", url: "http://manager.test/accounts/me/equipped/skin", body: { id: null }, token: "tok-1" });
    expect(wallet.wallet.value?.equipped).toEqual({});
  });

  it("answers failed when nothing comes back", async () => {
    const { wallet } = setup((call) => {
      if (call.method === "POST") throw new Error("offline");
      return undefined;
    });
    await wallet.load();

    expect(await wallet.buy("glow-fire")).toBe("failed");
  });
});
