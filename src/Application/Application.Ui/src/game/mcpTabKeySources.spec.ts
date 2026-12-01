import { describe, expect, it } from "vitest";
import { keySources, parseMcpPayload } from "./mcpTab";

const payload = (status: Record<string, unknown>) => ({ status, address: "/api/mcp", tools: [], guarantees: [], history: null });

describe("where the keys come from", () => {
  it("reads the keys of the settings and the ones made on the page", () => {
    const read = parseMcpPayload(payload({ on: true, keys: { read: 3, admin: 2 }, fromSettings: { read: 1, admin: 1 }, stored: { read: 2, admin: 1 }, notes: [] }));

    expect(read?.status.fromSettings).toEqual({ read: 1, admin: 1 });
    expect(read?.status.stored).toEqual({ read: 2, admin: 1 });
    expect(keySources(read!.status)).toEqual({ fromSettings: 2, stored: 3 });
  });

  it("counts every key as from the settings when an older manager does not say", () => {
    const read = parseMcpPayload(payload({ on: true, keys: { read: 1, admin: 1 }, notes: [] }));

    expect(read?.status.stored).toBeUndefined();
    expect(keySources(read!.status)).toEqual({ fromSettings: 2, stored: 0 });
  });
});
