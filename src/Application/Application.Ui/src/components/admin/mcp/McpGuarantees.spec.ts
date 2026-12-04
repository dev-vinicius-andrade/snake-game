import { describe, expect, it } from "vitest";
import { mountAdmin } from "@/test/mountAdmin";
import McpGuarantees from "./McpGuarantees.vue";

/** What the server promises, as the server says it. */
describe("McpGuarantees", () => {
  it("lists the server's lines as text", () => {
    const lines = ["A key never shows another key.", "<b>not bold</b>"];
    const wrapper = mountAdmin(McpGuarantees, { props: { lines } });

    expect(wrapper.text()).toContain("Guarantees and limits");
    expect(wrapper.findAll("li").map((item) => item.text())).toEqual(lines);
    expect(wrapper.find("b").exists()).toBe(false);
  });

  it("shows nothing when the server gives no line", () => {
    const wrapper = mountAdmin(McpGuarantees, { props: { lines: [] } });

    expect(wrapper.find("[data-test=mcp-guarantees]").exists()).toBe(false);
  });

  it("speaks Portuguese", () => {
    const wrapper = mountAdmin(McpGuarantees, { props: { lines: ["x"] }, locale: "pt" });

    expect(wrapper.text()).toContain("Garantias e limites");
  });
});
