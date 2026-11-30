import { beforeEach, describe, expect, it, vi } from "vitest";
import type { AccountCall, AccountReply } from "./useAccount";
import { resetBadgeRarities, useBadgeRarities } from "./useBadgeRarities";

const body = {
  players: 200,
  signedIn: false,
  worn: null,
  badges: [
    { id: "first-steps", icon: "game-icons:snake", stat: "games", threshold: 1, holders: 150 },
    { id: "champion", icon: "game-icons:crown", stat: "bestScore", threshold: 1000, holders: 2 },
  ],
};

function setup(replies: Array<AccountReply | Error> = [{ status: 200, data: body }]) {
  let call = 0;
  const request = vi.fn(async (_call: AccountCall): Promise<AccountReply> => {
    const reply = replies[Math.min(call++, replies.length - 1)];
    if (reply instanceof Error) throw reply;
    return reply;
  });
  const storage = { getItem: () => null, setItem: () => undefined, removeItem: () => undefined };
  return { request, use: () => useBadgeRarities({ managerUrl: "https://m.example/api", http: { request }, storage }) };
}

describe("useBadgeRarities", () => {
  beforeEach(() => resetBadgeRarities());

  it("knows no rarity before the list is read", () => {
    expect(setup().use().rarityOf("champion")).toBeNull();
  });

  it("says how rare a badge is once the list is read", async () => {
    const rarities = setup().use();

    await rarities.load();

    expect(rarities.rarityOf("champion")).toBe("legendary");
    expect(rarities.rarityOf("first-steps")).toBe("common");
    expect(rarities.rarityOf("unknown")).toBeNull();
    expect(rarities.rarityOf(null)).toBeNull();
  });

  it("reads the list once for the whole page, however many badges ask", async () => {
    const { request, use } = setup();

    await Promise.all([use().load(), use().load(), use().load()]);
    await use().load();

    expect(request).toHaveBeenCalledTimes(1);
    expect(use().rarityOf("champion")).toBe("legendary");
  });

  it("asks again after a failure, and never rejects", async () => {
    const { request, use } = setup([new Error("offline"), { status: 200, data: body }]);

    await use().load();
    expect(use().rarityOf("champion")).toBeNull();
    await use().load();

    expect(request).toHaveBeenCalledTimes(2);
    expect(use().rarityOf("champion")).toBe("legendary");
  });
});
