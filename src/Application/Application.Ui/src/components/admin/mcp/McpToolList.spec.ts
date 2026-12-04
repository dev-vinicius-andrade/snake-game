import { describe, expect, it } from "vitest";
import { mcpPayload } from "@/test/mcpFixtures";
import { mountAdmin } from "@/test/mountAdmin";
import McpToolList from "./McpToolList.vue";

/** The server's tools in two groups, with their level, whether a change takes two calls, and the inputs on expand; a filter. */
const tools = mcpPayload().tools;
const names = (wrapper: ReturnType<typeof mountAdmin>, group: string) =>
  wrapper.findAll(`[data-test=mcp-group-${group}] code.name`).map((name) => name.text());

describe("McpToolList", () => {
  it("lists the read and the write tools apart, by name, with their counts", () => {
    const wrapper = mountAdmin(McpToolList, { props: { tools } });

    expect(wrapper.text()).toContain("3 tools");
    expect(names(wrapper, "read")).toEqual(["rooms"]);
    expect(names(wrapper, "write")).toEqual(["change_setting", "preview_setting"]);
    expect(wrapper.get("[data-test=mcp-group-read] h4").text()).toBe("Read tools (1)");
    expect(wrapper.get("[data-test=mcp-group-write] h4").text()).toBe("Write tools (2)");
  });

  it("marks the level and how many calls a write takes", () => {
    const wrapper = mountAdmin(McpToolList, { props: { tools } });

    expect(wrapper.get("[data-test=mcp-tool-rooms]").text()).toContain("any key");
    expect(wrapper.get("[data-test=mcp-tool-rooms]").find("[data-test=mcp-two-calls]").exists()).toBe(false);
    expect(wrapper.get("[data-test=mcp-tool-change_setting]").text()).toContain("admin key");
    expect(wrapper.get("[data-test=mcp-tool-change_setting] [data-test=mcp-two-calls]").text()).toBe("two calls");
    expect(wrapper.get("[data-test=mcp-tool-preview_setting] [data-test=mcp-one-call]").text()).toBe("one call, changes nothing");
  });

  it("shows a tool's inputs when it is opened", async () => {
    const wrapper = mountAdmin(McpToolList, { props: { tools } });

    await wrapper.get("[data-test=mcp-tool-change_setting] button").trigger("click");

    const key = wrapper.get("[data-test=mcp-input-change_setting-key]");
    expect(key.text()).toContain("string, required");
    expect(key.text()).toContain("The setting's key.");
    expect(wrapper.get("[data-test=mcp-input-change_setting-confirm]").text()).toContain("string, optional");

    await wrapper.get("[data-test=mcp-tool-rooms] button").trigger("click");
    expect(wrapper.get("[data-test=mcp-tool-rooms]").text()).toContain("No inputs.");
  });

  it("filters by name, description or input, and says when nothing matches", async () => {
    const wrapper = mountAdmin(McpToolList, { props: { tools } });
    const filter = wrapper.get("[data-test=mcp-filter] input");

    await filter.setValue("ROOMS");
    expect(names(wrapper, "read")).toEqual(["rooms"]);
    expect(wrapper.find("[data-test=mcp-group-write]").exists()).toBe(false);

    await filter.setValue("would do");
    expect(names(wrapper, "write")).toEqual(["preview_setting"]);

    await filter.setValue("confirm");
    expect(names(wrapper, "write")).toEqual(["change_setting"]);

    await filter.setValue("nothing like this");
    expect(wrapper.get("[data-test=mcp-no-match]").text()).toBe("No tool matches.");
  });

  it("speaks Portuguese around the server's English text", () => {
    const wrapper = mountAdmin(McpToolList, { props: { tools }, locale: "pt" });

    expect(wrapper.text()).toContain("Ferramentas de leitura (1)");
    expect(wrapper.text()).toContain("Lists the rooms open now.");
  });
});
