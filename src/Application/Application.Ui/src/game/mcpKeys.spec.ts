import { describe, expect, it } from "vitest";
import {
  activeStored,
  canRevoke,
  cleanLabel,
  clientCommandWithKey,
  DEFAULT_EXPIRIES,
  errorCodeOf,
  labelProblem,
  ownerChip,
  parseCreated,
  parseKeyList,
  sortKeys,
  speaksForOwnerWhenMade,
  type McpKeyEntry,
} from "./mcpKeys";

const stored = (label: string, state: McpKeyEntry["state"] = "active", createdAt = "2026-12-01T12:00:00+00:00"): McpKeyEntry => ({
  id: `id-${label}`,
  label,
  level: "admin",
  source: "page",
  prefix: "snk_admin_AbCdEf",
  createdAt,
  createdBy: "owner",
  lastUsedAt: null,
  expiresAt: null,
  revokedAt: state === "revoked" ? createdAt : null,
  state,
  speaksForOwner: false,
});

const settings: McpKeyEntry = {
  id: null, label: "admin-1", level: "admin", source: "settings", prefix: null, createdAt: null, createdBy: null, lastUsedAt: null, expiresAt: null, revokedAt: null, state: "active",
  speaksForOwner: false,
};

describe("parseKeyList", () => {
  it("reads the list, the limits and whether the viewer may manage", () => {
    const list = parseKeyList({
      canManage: true,
      available: true,
      note: null,
      limits: { maxActive: 20, maxLabel: 32, expiries: ["never", "30d"] },
      keys: [
        { id: null, label: "read-1", level: "read", source: "settings", state: "active" },
        { id: "abc", label: "Laptop", level: "admin", source: "page", prefix: "snk_admin_AbCdEf", createdAt: "2026-12-01T12:00:00Z", state: "revoked" },
        { nonsense: true },
      ],
    });

    expect(list?.canManage).toBe(true);
    expect(list?.limits).toEqual({ maxActive: 20, maxLabel: 32, expiries: ["never", "30d"] });
    expect(list?.keys.map((entry) => [entry.label, entry.source, entry.state, entry.id])).toEqual([
      ["read-1", "settings", "active", null],
      ["Laptop", "page", "revoked", "abc"],
    ]);
  });

  it("is safe with what it does not know: no manage, not available, the default limits", () => {
    const list = parseKeyList({ keys: [], limits: { maxActive: "lots" } });

    expect(list).toEqual({ canManage: false, available: false, note: null, limits: { maxActive: 20, maxLabel: 32, expiries: DEFAULT_EXPIRIES }, keys: [] });
    expect(parseKeyList({ hello: "world" })).toBeNull();
    expect(parseKeyList(null)).toBeNull();
  });

  it("never gives a key of the settings an id, so it can never be revoked from here", () => {
    const list = parseKeyList({ keys: [{ id: "sneaky", label: "admin-1", level: "admin", source: "settings", state: "active" }] });

    expect(list?.keys[0].id).toBeNull();
    expect(canRevoke(list!.keys[0])).toBe(false);
  });
});

describe("keys that speak for the owner", () => {
  const list = parseKeyList({
    keys: [
      { id: "a", label: "Owner laptop", level: "admin", source: "page", state: "active", speaksForOwner: true },
      { id: "b", label: "Owner reader", level: "read", source: "page", state: "active", speaksForOwner: true },
      { id: "c", label: "Laptop", level: "admin", source: "page", state: "active" },
      { id: null, label: "admin-1", level: "admin", source: "settings", state: "active", speaksForOwner: true },
      { id: "d", label: "Text", level: "admin", source: "page", state: "active", speaksForOwner: "yes" },
      { id: "e", label: "Old owner laptop", level: "admin", source: "page", state: "revoked", speaksForOwner: true },
    ],
  });

  it("get the owner chip: an admin key made on the page and marked so, and nothing else", () => {
    expect(list!.keys.map((entry) => [entry.label, ownerChip(entry)])).toEqual([
      ["Owner laptop", true],
      ["Owner reader", false],
      ["Laptop", false],
      ["admin-1", false],
      ["Text", false],
      ["Old owner laptop", true],
    ]);
  });

  it("are what an admin key made by the owner becomes, never a read key", () => {
    expect(speaksForOwnerWhenMade("admin")).toBe(true);
    expect(speaksForOwnerWhenMade("read")).toBe(false);
  });

  it("are read from the answer to a create too", () => {
    const made = parseCreated({ key: "snk_admin_secret", entry: { id: "x", label: "Owner laptop", level: "admin", source: "page", state: "active", speaksForOwner: true } });

    expect(made && ownerChip(made.entry)).toBe(true);
  });
});

describe("parseCreated", () => {
  it("takes the key and its line from the answer to a create", () => {
    const made = parseCreated({ key: "snk_read_secret", entry: { id: "x", label: "Reader", level: "read", source: "page", state: "active" } });

    expect(made?.key).toBe("snk_read_secret");
    expect(made?.entry.label).toBe("Reader");
    expect(parseCreated({ key: "", entry: {} })).toBeNull();
    expect(parseCreated({ entry: { label: "x" } })).toBeNull();
  });
});

describe("the list", () => {
  it("shows the keys of the settings first, then the working ones, then the others, newest first", () => {
    const sorted = sortKeys([stored("Old", "revoked"), stored("A", "active", "2026-11-01T00:00:00Z"), settings, stored("B", "active", "2026-12-01T00:00:00Z")]);

    expect(sorted.map((entry) => entry.label)).toEqual(["admin-1", "B", "A", "Old"]);
  });

  it("counts and revokes only working keys made on the page", () => {
    const keys = [settings, stored("A"), stored("B", "expired"), stored("C", "revoked")];

    expect(activeStored(keys)).toBe(1);
    expect(keys.map(canRevoke)).toEqual([false, true, false, false]);
  });
});

describe("labels", () => {
  it("are trimmed with their spaces made one", () => {
    expect(cleanLabel("  Claude   laptop ")).toBe("Claude laptop");
  });

  it("are needed, short, and not the label of another working key", () => {
    const keys = [stored("Laptop"), stored("Gone", "revoked")];

    expect(labelProblem("   ", keys, 32)).toBe("labelRequired");
    expect(labelProblem("x".repeat(33), keys, 32)).toBe("labelTooLong");
    expect(labelProblem(" laptop ", keys, 32)).toBe("labelTaken");
    expect(labelProblem("Gone", keys, 32)).toBeNull();
    expect(labelProblem("Desk", keys, 32)).toBeNull();
  });
});

describe("the client command", () => {
  it("has the new key filled in", () => {
    expect(clientCommandWithKey("https://snake.test/api/mcp", "snk_read_abc")).toBe(
      'claude mcp add --transport http snake https://snake.test/api/mcp --header "Authorization: Bearer snk_read_abc"'
    );
  });
});

describe("errorCodeOf", () => {
  it("keeps the codes it knows and makes anything else unavailable", () => {
    expect(errorCodeOf("ownerOnly")).toBe("ownerOnly");
    expect(errorCodeOf("tooManyKeys")).toBe("tooManyKeys");
    expect(errorCodeOf("<b>boom</b>")).toBe("unavailable");
    expect(errorCodeOf(undefined)).toBe("unavailable");
  });
});
