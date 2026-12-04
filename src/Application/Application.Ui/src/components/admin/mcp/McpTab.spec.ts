import { beforeEach, describe, expect, it, vi } from "vitest";
import { ADMIN_KEY_STORAGE_KEY } from "@/composables/useAdminRooms";
import { useAdminMcp } from "@/composables/useAdminMcp";
import type { AppLocale } from "@/locales/locale";
import { fakeAxios, httpFailure } from "@/test/fakeAxios";
import { keyListAnswer, mcpAnswer } from "@/test/mcpFixtures";
import { bodyFind, mountAdmin, settle } from "@/test/mountAdmin";
import McpTab from "./McpTab.vue";

/**
 * The MCP tab as a whole, its composables running as in the site: the tab makes its keys composable with no options, so the manager is faked
 * at axios (src/test/fakeAxios.ts).
 */
vi.mock("axios", () => import("@/test/fakeAxios").then((module) => module.axiosModule));

const MCP = "/admin/mcp";
const KEYS = "/admin/mcp/keys";

beforeEach(() => {
  fakeAxios.reset();
  sessionStorage.setItem(ADMIN_KEY_STORAGE_KEY, "admin-key");
  fakeAxios.on("GET", MCP, () => mcpAnswer());
  fakeAxios.on("GET", KEYS, () => keyListAnswer());
});

async function mountTab(locale: AppLocale = "en") {
  const mcp = useAdminMcp();
  const wrapper = mountAdmin(McpTab, { props: { mcp }, locale });
  await settle();
  return { wrapper, mcp };
}

describe("McpTab", () => {
  it("reads the tab and the keys with the admin key, and shows every part", async () => {
    const { wrapper } = await mountTab();

    const [read] = fakeAxios.callsTo("GET", MCP);
    expect(read.url).toMatch(/\/admin\/mcp\?skip=0&take=25$/);
    expect(read.headers).toEqual({ "X-Admin-Key": "admin-key" });
    expect(fakeAxios.callsTo("GET", KEYS)[0].headers).toEqual({ "X-Admin-Key": "admin-key" });
    for (const part of ["mcp-status", "mcp-keys-section", "mcp-address", "mcp-tools", "mcp-guarantees", "mcp-history"]) {
      expect(wrapper.find(`[data-test=${part}]`).exists()).toBe(true);
    }
    expect(wrapper.get("[data-test=mcp-url]").text()).toBe(`${window.location.origin}/api/mcp`);
  });

  it("says it is loading until the manager answers", async () => {
    let answer: (value: unknown) => void = () => {};
    fakeAxios.on("GET", MCP, () => new Promise((resolve) => (answer = resolve)));
    const { wrapper } = await mountTab();

    expect(wrapper.get("[role=status]").text()).toBe("Loading...");
    expect(wrapper.get("[data-test=mcp-refresh]").classes()).toContain("v-btn--loading");

    answer(mcpAnswer());
    await settle();
    expect(wrapper.find("[role=status]").exists()).toBe(false);
    expect(wrapper.find("[data-test=mcp-status]").exists()).toBe(true);
  });

  it.each([
    [() => httpFailure(500), "The manager did not answer."],
    [() => httpFailure(401), "The admin key was refused."],
    [() => httpFailure(403), "The admin key was refused."],
  ])("says why the tab could not be read (%#)", async (failure, message) => {
    fakeAxios.on("GET", MCP, () => {
      throw failure();
    });
    const { wrapper } = await mountTab();

    expect(wrapper.get("[data-test=mcp-error]").text()).toBe(message);
    expect(wrapper.find("[data-test=mcp-status]").exists()).toBe(false);
  });

  it("says when the manager answers with something else", async () => {
    fakeAxios.on("GET", MCP, () => ({ hello: "world" }));
    const { wrapper } = await mountTab();

    expect(wrapper.get("[data-test=mcp-error]").text()).toBe("The manager answered with something this page does not understand.");
  });

  it("reads everything again on refresh", async () => {
    const { wrapper } = await mountTab();

    await wrapper.get("[data-test=mcp-refresh]").trigger("click");
    await settle();

    expect(fakeAxios.callsTo("GET", MCP)).toHaveLength(2);
    expect(fakeAxios.callsTo("GET", KEYS)).toHaveLength(2);
  });

  it("loads the next page of the history after the ones shown", async () => {
    const { wrapper } = await mountTab();
    const more = mcpAnswer();
    fakeAxios.on("GET", MCP, () => ({
      ...more,
      history: { ...more.history, skip: 2, items: [{ id: 0, at: "2026-11-01T10:00:00Z", keyLevel: "admin", keyLabel: "Old key", tool: "rooms", summary: "x", outcome: "applied" }] },
    }));

    await wrapper.get("[data-test=mcp-load-more]").trigger("click");
    await settle();

    expect(fakeAxios.callsTo("GET", MCP)[1].url).toMatch(/skip=2&take=25$/);
    expect(wrapper.findAll("[data-test=mcp-history] tbody tr")).toHaveLength(3);
    expect(wrapper.find("[data-test=mcp-load-more]").exists()).toBe(false);
  });

  it("reads the tab again after a key is revoked, so the status counts it", async () => {
    fakeAxios.on("DELETE", `${KEYS}/k-read`, () => null);
    const { wrapper } = await mountTab();

    await wrapper.get("[data-test=mcp-revoke-k-read]").trigger("click");
    await settle();
    await bodyFind("[data-test=mcp-revoke-confirm]")!.trigger("click");
    await settle();

    expect(fakeAxios.callsTo("DELETE", `${KEYS}/k-read`)).toHaveLength(1);
    expect(fakeAxios.callsTo("GET", MCP)).toHaveLength(2);
  });

  it("passes on an admin's ask for the site admin key", async () => {
    fakeAxios.on("GET", KEYS, () => keyListAnswer({ canManage: false }));
    const { wrapper } = await mountTab();

    await wrapper.get("[data-test=mcp-keys-use-admin-key]").trigger("click");

    expect(wrapper.emitted("askKey")).toHaveLength(1);
    expect(wrapper.find("[data-test=mcp-new-key]").exists()).toBe(false);
  });

  it("speaks Portuguese", async () => {
    const { wrapper } = await mountTab("pt");

    expect(wrapper.text()).toContain("O que o servidor MCP oferece a um assistente de IA");
  });
});
