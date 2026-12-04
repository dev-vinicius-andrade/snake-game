import { describe, expect, it } from "vitest";
import { mcpPayload } from "@/test/mcpFixtures";
import { mountAdmin } from "@/test/mountAdmin";
import McpHistoryTable from "./McpHistoryTable.vue";

/** The changes made through MCP: when, which key, the tool, what changed, the outcome; sortable, a page at a time. */
const history = mcpPayload().history;
const rowIds = (wrapper: ReturnType<typeof mountAdmin>) => wrapper.findAll("tbody tr").map((row) => row.attributes("data-test"));
const sortBy = (wrapper: ReturnType<typeof mountAdmin>, column: string) => wrapper.get(`button[aria-label="Sort by ${column}"]`).trigger("click");

describe("McpHistoryTable", () => {
  it("shows each change with its key's label, tool, lines and outcome", () => {
    const wrapper = mountAdmin(McpHistoryTable, { props: { history, loading: false } });

    const applied = wrapper.get("[data-test=mcp-change-2]");
    expect(applied.text()).toContain("Claude laptop");
    expect(applied.text()).toContain("change_setting");
    expect(applied.findAll("td")[3].findAll("div").map((line) => line.text())).toEqual(["coins.daily: 20 -> 30", "bots.count: 4 -> 6"]);
    expect(applied.text()).toContain("applied");
    const refused = wrapper.get("[data-test=mcp-change-1]");
    expect(refused.text()).toContain("refused");
    expect(refused.text()).toContain("revisionChanged");
    expect(wrapper.text()).toContain("2 of 3");
  });

  it("sorts by its headers, and a third click puts the server's order back", async () => {
    const wrapper = mountAdmin(McpHistoryTable, { props: { history, loading: false } });
    expect(rowIds(wrapper)).toEqual(["mcp-change-2", "mcp-change-1"]);

    await sortBy(wrapper, "When");
    expect(rowIds(wrapper)).toEqual(["mcp-change-2", "mcp-change-1"]);
    await sortBy(wrapper, "When");
    expect(rowIds(wrapper)).toEqual(["mcp-change-1", "mcp-change-2"]);
    expect(wrapper.get('th[aria-sort="descending"]').text()).toContain("When");

    await sortBy(wrapper, "Key");
    expect(rowIds(wrapper)).toEqual(["mcp-change-1", "mcp-change-2"]);
    await sortBy(wrapper, "Tool");
    expect(rowIds(wrapper)).toEqual(["mcp-change-1", "mcp-change-2"]);
    await sortBy(wrapper, "Tool");
    await sortBy(wrapper, "Tool");
    expect(rowIds(wrapper)).toEqual(["mcp-change-2", "mcp-change-1"]);
  });

  it("asks for more while some are not shown", async () => {
    const wrapper = mountAdmin(McpHistoryTable, { props: { history, loading: false } });

    await wrapper.get("[data-test=mcp-load-more]").trigger("click");

    expect(wrapper.emitted("more")).toHaveLength(1);
  });

  it("offers no more once all are shown", () => {
    const wrapper = mountAdmin(McpHistoryTable, { props: { history: { ...history, total: 2 }, loading: false } });

    expect(wrapper.find("[data-test=mcp-load-more]").exists()).toBe(false);
  });

  it("says when nothing was changed yet", () => {
    const wrapper = mountAdmin(McpHistoryTable, { props: { history: { ...history, items: [], total: 0 }, loading: false } });

    expect(wrapper.get("[data-test=mcp-history-empty]").text()).toBe("No change has been made through MCP yet.");
  });

  it("says when the history is not kept, and why", () => {
    const wrapper = mountAdmin(McpHistoryTable, { props: { history: { ...history, stored: false, note: "No database." }, loading: false } });

    expect(wrapper.get("[data-test=mcp-not-stored]").text()).toContain("The history is not being kept.");
    expect(wrapper.get("[data-test=mcp-not-stored]").text()).toContain("No database.");
    expect(wrapper.find("table").exists()).toBe(false);
  });

  it("speaks Portuguese", () => {
    const wrapper = mountAdmin(McpHistoryTable, { props: { history: { ...history, items: [], total: 0 }, loading: false }, locale: "pt" });

    expect(wrapper.get("[data-test=mcp-history-empty]").text()).toBe("Nenhuma mudança foi feita pelo MCP ainda.");
  });
});
