import { beforeEach, describe, expect, it, vi } from "vitest";
import { ACCOUNT_TOKEN_STORAGE_KEY, tokenRejected, type AccountCall, type AccountReply, type AccountStorage } from "./useAccount";
import { useSkills } from "./useSkills";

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

const skills = [
  { id: "aim", branch: "shooting", effect: "Precision", perRank: 0.04, maxRanks: 5 },
  { id: "range", branch: "shooting", effect: "ShotRange", perRank: 0.03, maxRanks: 5, requires: "aim", requiresRank: 2 },
];
const treeBody = { pointsPerLevel: 1, skills };
const sheetBody = { ...treeBody, level: 4, points: 3, spent: 1, free: 2, ranks: { aim: 1 } };

function setup(answer: (call: AccountCall) => AccountReply | undefined = () => undefined, stored: Record<string, string> = { [ACCOUNT_TOKEN_STORAGE_KEY]: "tok-1" }) {
  const storage = memoryStorage(stored);
  const request = vi.fn(async (call: AccountCall): Promise<AccountReply> => {
    const given = answer(call);
    if (given) return given;
    if (call.url.endsWith("/skills") && !call.url.includes("/me/")) return { status: 200, data: treeBody };
    return { status: 200, data: sheetBody };
  });
  return { skills: useSkills({ managerUrl: "http://manager.test/", http: { request }, storage }), request, storage };
}

describe("useSkills", () => {
  beforeEach(() => {
    tokenRejected.value = false;
  });

  it("reads where the signed-in player stands, with the tree", async () => {
    const { skills: tree, request } = setup();

    await tree.load();

    expect(request).toHaveBeenCalledWith({ method: "GET", url: "http://manager.test/accounts/me/skills", token: "tok-1" });
    expect(tree.status.value).toBe("ready");
    expect(tree.sheet.value).toEqual({ level: 4, points: 3, spent: 1, free: 2, ranks: { aim: 1 } });
    expect(tree.tree.value.skills.map((skill) => skill.id)).toEqual(["aim", "range"]);
  });

  it("shows a guest the tree, and nothing of its own", async () => {
    const { skills: tree, request } = setup(undefined, {});

    await tree.load();

    expect(request).toHaveBeenCalledWith({ method: "GET", url: "http://manager.test/skills" });
    expect(tree.status.value).toBe("signedOut");
    expect(tree.sheet.value).toBeNull();
    expect(tree.tree.value.skills).toHaveLength(2);
  });

  it("forgets a token the manager refuses, and still shows the tree", async () => {
    const { skills: tree, storage } = setup((call) => (call.url.includes("/me/") ? { status: 401, data: { error: "invalidToken" } } : undefined));

    await tree.load();

    expect(tree.status.value).toBe("signedOut");
    expect(storage.getItem(ACCOUNT_TOKEN_STORAGE_KEY)).toBeNull();
    expect(tokenRejected.value).toBe(true);
    expect(tree.tree.value.skills).toHaveLength(2);
  });

  it("says it could not read the skills when the manager fails", async () => {
    const { skills: tree } = setup((call) => (call.url.includes("/me/") ? { status: 500, data: null } : undefined));

    await tree.load();

    expect(tree.status.value).toBe("error");
    expect(tree.tree.value.skills).toHaveLength(2);
  });

  it("spends a point and takes the sheet it is answered with", async () => {
    const after = { ...sheetBody, spent: 2, free: 1, ranks: { aim: 2 } };
    const { skills: tree, request } = setup((call) => (call.method === "POST" ? { status: 200, data: after } : undefined));

    const refused = await tree.spend("aim");

    expect(refused).toBeNull();
    expect(request).toHaveBeenCalledWith({ method: "POST", url: "http://manager.test/accounts/me/skills/aim/spend", token: "tok-1" });
    expect(tree.sheet.value?.ranks).toEqual({ aim: 2 });
  });

  it("says why a point was refused", async () => {
    const { skills: tree } = setup((call) => (call.method === "POST" ? { status: 409, data: { error: "notEnoughPoints" } } : undefined));

    expect(await tree.spend("aim")).toBe("notEnoughPoints");
  });

  it("takes every point back", async () => {
    const after = { ...sheetBody, spent: 0, free: 3, ranks: {} };
    const { skills: tree, request } = setup((call) => (call.method === "POST" ? { status: 200, data: after } : undefined));

    expect(await tree.reset()).toBeNull();

    expect(request).toHaveBeenCalledWith({ method: "POST", url: "http://manager.test/accounts/me/skills/reset", token: "tok-1" });
    expect(tree.sheet.value?.free).toBe(3);
  });

  it("asks a guest to sign in to spend", async () => {
    const { skills: tree, request } = setup(undefined, {});

    expect(await tree.spend("aim")).toBe("invalidToken");
    expect(request).not.toHaveBeenCalled();
  });

  it("says it failed when the manager cannot be reached", async () => {
    const { skills: tree } = setup((call) => {
      if (call.method === "POST") throw new Error("offline");
      return undefined;
    });

    expect(await tree.spend("aim")).toBe("failed");
  });
});
