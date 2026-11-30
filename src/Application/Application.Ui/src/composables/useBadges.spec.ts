import { beforeEach, describe, expect, it, vi } from "vitest";
import { ACCOUNT_TOKEN_STORAGE_KEY, tokenRejected, type AccountCall, type AccountReply, type AccountStorage } from "./useAccount";
import { parseBadgeCatalog, useBadges } from "./useBadges";

function memoryStorage(initial: Record<string, string> = {}): AccountStorage & { data: Record<string, string> } {
  const data = { ...initial };
  return {
    data,
    getItem: (key) => data[key] ?? null,
    setItem: (key, value) => {
      data[key] = value;
    },
    removeItem: (key) => {
      delete data[key];
    },
  };
}

const snake = { id: "first-steps", icon: "game-icons:snake", stat: "games", threshold: 1, texts: {}, holders: 8, unlockedAt: "2026-11-01T10:00:00Z" };
const crown = { id: "champion", icon: "game-icons:crown", stat: "bestScore", threshold: 1000, texts: { en: { name: "Champ", description: "Score 1000." } }, holders: 1 };
const body = { players: 10, signedIn: true, worn: "first-steps", badges: [snake, crown] };

function setup(reply: AccountReply | Error = { status: 200, data: body }, stored: Record<string, string> = { [ACCOUNT_TOKEN_STORAGE_KEY]: "tok-1" }) {
  const storage = memoryStorage(stored);
  const request = vi.fn(async (_call: AccountCall): Promise<AccountReply> => {
    if (reply instanceof Error) throw reply;
    return reply;
  });
  return { request, storage, badges: useBadges({ managerUrl: "https://m.example/api/", http: { request }, storage }) };
}

describe("parseBadgeCatalog", () => {
  it("reads the badges with who holds them and what the caller holds and wears", () => {
    expect(parseBadgeCatalog(body)).toEqual({
      players: 10,
      signedIn: true,
      worn: "first-steps",
      badges: [
        { id: "first-steps", icon: "game-icons:snake", stat: "games", threshold: 1, texts: undefined, holders: 8, unlockedAt: "2026-11-01T10:00:00Z" },
        { id: "champion", icon: "game-icons:crown", stat: "bestScore", threshold: 1000, texts: { en: { name: "Champ", description: "Score 1000." } }, holders: 1, unlockedAt: null },
      ],
    });
  });

  it("takes what is missing as a guest's answer with nobody counted", () => {
    expect(parseBadgeCatalog({ badges: [{ id: "x", stat: "games", threshold: 2 }] })).toEqual({
      players: 0,
      signedIn: false,
      worn: null,
      badges: [{ id: "x", icon: "", stat: "games", threshold: 2, texts: undefined, holders: 0, unlockedAt: null }],
    });
  });

  it("leaves out a badge that makes no sense", () => {
    expect(parseBadgeCatalog({ badges: [null, { id: "no-stat" }, snake] }).badges.map((badge) => badge.id)).toEqual(["first-steps"]);
  });

  it.each([null, {}, [], { badges: "x" }])("refuses %j", (data) => {
    expect(() => parseBadgeCatalog(data)).toThrow();
  });
});

describe("useBadges", () => {
  beforeEach(() => {
    tokenRejected.value = false;
  });

  it("asks for the badges with the token of the player", async () => {
    const { badges, request } = setup();

    await badges.load();

    expect(request.mock.calls).toEqual([[{ method: "GET", url: "https://m.example/api/badges", token: "tok-1" }]]);
    expect(badges.status.value).toBe("ready");
    expect(badges.catalog.value?.badges).toHaveLength(2);
  });

  it("asks without a token for a guest", async () => {
    const { badges, request } = setup({ status: 200, data: { ...body, signedIn: false, worn: undefined } }, {});

    await badges.load();

    expect(request.mock.calls).toEqual([[{ method: "GET", url: "https://m.example/api/badges" }]]);
    expect(badges.status.value).toBe("ready");
    expect(badges.catalog.value?.signedIn).toBe(false);
    expect(tokenRejected.value).toBe(false);
  });

  it("forgets a token the manager did not take, and notes the rejection", async () => {
    const { badges, storage } = setup({ status: 200, data: { ...body, signedIn: false } });

    await badges.load();

    expect(badges.status.value).toBe("ready");
    expect(storage.data[ACCOUNT_TOKEN_STORAGE_KEY]).toBeUndefined();
    expect(tokenRejected.value).toBe(true);
  });

  it.each([{ status: 500 }, { status: 200, data: "nonsense" }, new Error("offline")])("reports an error for %j, and never rejects", async (reply) => {
    const { badges } = setup(reply);

    await badges.load();

    expect(badges.status.value).toBe("error");
    expect(badges.catalog.value).toBeNull();
  });

  it("keeps what it had while it asks again", async () => {
    const { badges } = setup();
    await badges.load();

    const again = badges.load();

    expect(badges.status.value).toBe("ready");
    await again;
  });
});
