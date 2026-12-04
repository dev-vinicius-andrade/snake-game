import { afterEach, describe, expect, it, vi } from "vitest";
import { mountAdmin, settle } from "@/test/mountAdmin";
import McpAddressCard from "./McpAddressCard.vue";

/** The address of the server from the page's origin, and the command to connect, with the key as a placeholder; each copied by a button. */
const writeText = vi.fn(async (_text: string) => {});

function withClipboard(write: (text: string) => Promise<void>) {
  Object.defineProperty(navigator, "clipboard", { value: { writeText: write }, configurable: true });
}

afterEach(() => {
  writeText.mockClear();
  vi.useRealTimers();
});

describe("McpAddressCard", () => {
  it("builds the address from this page's origin and puts a placeholder where the key goes", () => {
    const wrapper = mountAdmin(McpAddressCard, { props: { path: "/api/mcp" } });

    const url = `${window.location.origin}/api/mcp`;
    expect(wrapper.get("[data-test=mcp-url]").text()).toBe(url);
    expect(wrapper.get("[data-test=mcp-command]").text()).toBe(`claude mcp add --transport http snake ${url} --header "Authorization: Bearer <your key>"`);
    expect(wrapper.text()).toContain("Replace <your key> with one of your keys.");
  });

  it("copies the address, says so, then goes back to Copy", async () => {
    vi.useFakeTimers();
    withClipboard(writeText);
    const wrapper = mountAdmin(McpAddressCard, { props: { path: "api/mcp" } });

    await wrapper.get("[data-test=mcp-copy-url]").trigger("click");
    await settle();

    expect(writeText).toHaveBeenCalledWith(`${window.location.origin}/api/mcp`);
    expect(wrapper.get("[data-test=mcp-copy-url]").text()).toBe("Copied");
    expect(wrapper.get("[data-test=mcp-copy-command]").text()).toBe("Copy");

    await vi.advanceTimersByTimeAsync(2000);
    expect(wrapper.get("[data-test=mcp-copy-url]").text()).toBe("Copy");
  });

  it("copies the command", async () => {
    withClipboard(writeText);
    const wrapper = mountAdmin(McpAddressCard, { props: { path: "/api/mcp" } });

    await wrapper.get("[data-test=mcp-copy-command]").trigger("click");
    await settle();

    expect(writeText).toHaveBeenCalledWith(wrapper.get("[data-test=mcp-command]").text());
    expect(wrapper.get("[data-test=mcp-copy-command]").text()).toBe("Copied");
  });

  it("leaves the text to select when the clipboard is refused", async () => {
    withClipboard(async () => {
      throw new Error("denied");
    });
    const wrapper = mountAdmin(McpAddressCard, { props: { path: "/api/mcp" } });

    await wrapper.get("[data-test=mcp-copy-url]").trigger("click");
    await settle();

    expect(wrapper.get("[data-test=mcp-copy-url]").text()).toBe("Copy");
  });

  it("speaks Portuguese", () => {
    const wrapper = mountAdmin(McpAddressCard, { props: { path: "/api/mcp" }, locale: "pt" });

    expect(wrapper.text()).toContain("Endereço");
  });
});
