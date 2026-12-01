import { describe, expect, it } from "vitest";
import {
  PAGE_SIZE,
  canLoadMore,
  clientCommand,
  filterTools,
  groupTools,
  inputTypeLabel,
  mcpUrl,
  mergeHistory,
  parseMcpPayload,
  summaryLines,
  whenLabel,
  type McpHistoryItem,
  type McpTool,
} from "./mcpTab";

const tool = (name: string, kind: "read" | "write", extra: Partial<McpTool> = {}): McpTool => ({
  name,
  description: `${name} does a thing`,
  kind,
  level: kind === "read" ? "read" : "admin",
  twoCalls: kind === "write",
  inputs: [],
  ...extra,
});

const item = (id: number): McpHistoryItem => ({
  id,
  at: "2026-12-01T12:00:00+00:00",
  keyLevel: "admin",
  keyLabel: "admin-1",
  tool: "change_zone",
  summary: `change ${id}`,
  outcome: "applied",
  revisionBefore: "a",
  revisionAfter: "b",
});

const payload = {
  status: { on: true, keys: { read: 1, admin: 2 }, notes: ["MCP key read-2 is shorter than 32 characters and is not accepted."] },
  address: "/api/mcp",
  tools: [tool("rooms", "read"), tool("change_zone", "write", { inputs: [{ name: "changes", type: "object", description: "the settings", required: true }] })],
  guarantees: ["Every change takes two calls."],
  history: { stored: true, total: 3, skip: 0, take: 25, items: [item(3), item(2), item(1)], note: null },
};

describe("parseMcpPayload", () => {
  it("reads what the manager answers", () => {
    const read = parseMcpPayload(payload)!;

    expect(read.status).toEqual({ on: true, keys: { read: 1, admin: 2 }, notes: payload.status.notes });
    expect(read.address).toBe("/api/mcp");
    expect(read.tools.map((entry) => entry.name)).toEqual(["rooms", "change_zone"]);
    expect(read.tools[1].inputs[0]).toEqual({ name: "changes", type: "object", description: "the settings", required: true });
    expect(read.guarantees).toEqual(["Every change takes two calls."]);
    expect(read.history.total).toBe(3);
    expect(read.history.items[0].summary).toBe("change 3");
  });

  it("refuses an answer that is not one, and tolerates a missing history", () => {
    expect(parseMcpPayload(null)).toBeNull();
    expect(parseMcpPayload({ status: {} })).toBeNull();
    const { history: _history, ...without } = payload;
    expect(parseMcpPayload(without)!.history).toEqual({ stored: false, total: 0, skip: 0, take: PAGE_SIZE, items: [], note: null });
  });

  it("drops what is not a tool or a history line, and never keeps a field it does not know", () => {
    const read = parseMcpPayload({
      ...payload,
      tools: [tool("rooms", "read"), { name: 5 }, null],
      history: { ...payload.history, items: [item(1), { id: "x" }], secret: "x" },
    })!;

    expect(read.tools).toHaveLength(1);
    expect(read.history.items).toHaveLength(1);
    expect(Object.keys(read.history)).not.toContain("secret");
  });
});

describe("groupTools and filterTools", () => {
  const tools = [tool("rooms", "read"), tool("rankings", "read", { description: "the lobby top scores" }), tool("change_zone", "write")];

  it("splits the tools into the read ones and the write ones, each by name", () => {
    const groups = groupTools(tools);

    expect(groups.read.map((entry) => entry.name)).toEqual(["rankings", "rooms"]);
    expect(groups.write.map((entry) => entry.name)).toEqual(["change_zone"]);
  });

  it("filters by a part of the name or of the description, whatever the case", () => {
    expect(filterTools(tools, "ZONE").map((entry) => entry.name)).toEqual(["change_zone"]);
    expect(filterTools(tools, "lobby").map((entry) => entry.name)).toEqual(["rankings"]);
    expect(filterTools(tools, "  ").length).toBe(3);
    expect(filterTools(tools, "nothing like it")).toEqual([]);
  });

  it("finds a tool by the name of one of its inputs too", () => {
    const withInput = tool("save_reward", "write", { inputs: [{ name: "givenBy", type: "array", description: null, required: false }] });

    expect(filterTools([...tools, withInput], "givenby").map((entry) => entry.name)).toEqual(["save_reward"]);
  });
});

describe("the address and the client command", () => {
  it("builds the full address from the page's own origin", () => {
    expect(mcpUrl("https://snake.example.com", "/api/mcp")).toBe("https://snake.example.com/api/mcp");
    expect(mcpUrl("https://snake.example.com/", "api/mcp")).toBe("https://snake.example.com/api/mcp");
  });

  it("gives the command to connect Claude Code with a placeholder for the key, never a key", () => {
    expect(clientCommand("https://snake.example.com/api/mcp")).toBe(
      'claude mcp add --transport http snake https://snake.example.com/api/mcp --header "Authorization: Bearer <your key>"'
    );
  });
});

describe("summaryLines and inputTypeLabel", () => {
  it("splits a summary into its lines and drops the empty ones", () => {
    expect(summaryLines("one\n\ntwo\r\nthree ")).toEqual(["one", "two", "three"]);
    expect(summaryLines("")).toEqual([]);
  });

  it("says a type plainly", () => {
    expect(inputTypeLabel({ name: "a", type: "string", description: null, required: true })).toBe("string");
    expect(inputTypeLabel({ name: "a", type: "integer or number", description: null, required: false })).toBe("integer or number");
  });
});

describe("the history", () => {
  it("can load more while the page held less than the total", () => {
    expect(canLoadMore({ stored: true, total: 3, skip: 0, take: 25, items: [item(3)], note: null })).toBe(true);
    expect(canLoadMore({ stored: true, total: 1, skip: 0, take: 25, items: [item(1)], note: null })).toBe(false);
    expect(canLoadMore({ stored: false, total: 0, skip: 0, take: 25, items: [], note: "x" })).toBe(false);
  });

  it("adds the next page after the ones shown, without showing a change twice", () => {
    const shown = { stored: true, total: 4, skip: 0, take: 2, items: [item(4), item(3)], note: null };
    const next = { stored: true, total: 5, skip: 2, take: 2, items: [item(3), item(2)], note: null };

    const merged = mergeHistory(shown, next);

    expect(merged.items.map((entry) => entry.id)).toEqual([4, 3, 2]);
    expect(merged.total).toBe(5);
  });
});

describe("whenLabel", () => {
  it("writes a date for the page's language, and leaves what is not a date as it came", () => {
    expect(whenLabel("2026-12-01T12:00:00+00:00", "en")).toContain("2026");
    expect(whenLabel("yesterday", "en")).toBe("yesterday");
  });
});
