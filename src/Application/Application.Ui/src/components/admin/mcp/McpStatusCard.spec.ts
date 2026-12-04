import { describe, expect, it } from "vitest";
import { mcpPayload } from "@/test/mcpFixtures";
import { mountAdmin } from "@/test/mountAdmin";
import McpStatusCard from "./McpStatusCard.vue";

/** Whether the MCP server is on, how many keys it takes and from where, and what to do when it is off. */
describe("McpStatusCard", () => {
  it("shows the server on, its keys by level and where they come from", () => {
    const wrapper = mountAdmin(McpStatusCard, { props: { status: mcpPayload().status } });

    expect(wrapper.get("[data-test=mcp-on-off]").text()).toBe("On");
    expect(wrapper.get("[data-test=mcp-keys]").text()).toBe("Keys accepted: 2 read, 1 admin.");
    expect(wrapper.get("[data-test=mcp-key-sources]").text()).toBe("1 from the deploy settings, 2 made on this page.");
    expect(wrapper.find("[data-test=mcp-off-help]").exists()).toBe(false);
    expect(wrapper.find("[data-test=mcp-notes]").exists()).toBe(false);
  });

  it("says how to switch it on when it is off, naming the settings, never a key", () => {
    const status = { on: false, keys: { read: 0, admin: 0 }, notes: [] };
    const wrapper = mountAdmin(McpStatusCard, { props: { status } });

    expect(wrapper.get("[data-test=mcp-on-off]").text()).toBe("Off");
    const help = wrapper.get("[data-test=mcp-off-help]").text();
    expect(help).toContain("MCP_READ_KEY");
    expect(help).toContain("MCP_ADMIN_KEY");
  });

  it("counts every key as from the settings when an older manager does not say", () => {
    const status = { on: true, keys: { read: 1, admin: 1 }, notes: [] };
    const wrapper = mountAdmin(McpStatusCard, { props: { status } });

    expect(wrapper.get("[data-test=mcp-key-sources]").text()).toBe("2 from the deploy settings, 0 made on this page.");
  });

  it("lists why configured keys were left out", () => {
    const status = { ...mcpPayload().status, notes: ["admin-2: shorter than 32 characters."] };
    const wrapper = mountAdmin(McpStatusCard, { props: { status } });

    expect(wrapper.get("[data-test=mcp-notes]").text()).toContain("Keys left out");
    expect(wrapper.get("[data-test=mcp-notes] li").text()).toBe("admin-2: shorter than 32 characters.");
  });

  it("speaks Portuguese", () => {
    const wrapper = mountAdmin(McpStatusCard, { props: { status: mcpPayload().status }, locale: "pt" });

    expect(wrapper.get("[data-test=mcp-on-off]").text()).toBe("Ligado");
    expect(wrapper.get("[data-test=mcp-keys]").text()).toBe("Chaves aceitas: 2 de leitura, 1 de admin.");
  });
});
