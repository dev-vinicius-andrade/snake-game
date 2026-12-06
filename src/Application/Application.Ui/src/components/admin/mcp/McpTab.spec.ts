import { beforeEach, describe, expect, it, vi } from "vitest";
import { ADMIN_KEY_STORAGE_KEY } from "@/composables/useAdminRooms";
import type { McpHttp } from "@/composables/useAdminMcp";
import { useAdminMcp } from "@/composables/useAdminMcp";
import type { McpKeysHttp } from "@/composables/useAdminMcpKeys";
import type { AppLocale } from "@/locales/locale";
import { keyListAnswer, mcpAnswer } from "@/test/mcpFixtures";
import { bodyFind, mountAdmin, settle } from "@/test/mountAdmin";
import McpTab from "./McpTab.vue";

/**
 * The MCP tab as a whole, its composables running as in the site: both the tab data and the keys are faked via http options (dependency injection),
 * so no module-level axios mock is needed.
 */

interface FakeCall {
  method: string;
  url: string;
  headers: Record<string, string>;
  body?: unknown;
}

const calls: FakeCall[] = [];

function fakeMcpHttp(answer: unknown = mcpAnswer()): McpHttp & { answer: unknown } {
  return {
    answer,
    get: vi.fn(async (url: string, credential: string) => {
      calls.push({ method: "GET", url, headers: { "X-Admin-Key": credential } });
      return answer;
    }),
  };
}

function fakeKeysHttpForTab(
  list: unknown = keyListAnswer(),
  overrides: { onDelete?: () => void; onPost?: (body: unknown) => unknown } = {},
): McpKeysHttp {
  return {
    get: vi.fn(async (_url: string, credential: string) => {
      calls.push({ method: "GET", url: _url, headers: { "X-Admin-Key": credential } });
      return list;
    }),
    post: vi.fn(async (_url: string, body: unknown, credential: string) => {
      calls.push({ method: "POST", url: _url, headers: { "X-Admin-Key": credential }, body });
      return overrides.onPost ? overrides.onPost(body) : { key: "fake-key", entry: {} };
    }),
    delete: vi.fn(async (url: string, credential: string) => {
      calls.push({ method: "DELETE", url, headers: { "X-Admin-Key": credential } });
      overrides.onDelete?.();
    }),
  };
}

beforeEach(() => {
  calls.splice(0);
  sessionStorage.setItem(ADMIN_KEY_STORAGE_KEY, "admin-key");
});

async function mountTab(
  options: { locale?: AppLocale; mcpHttp?: McpHttp; keysHttp?: McpKeysHttp; pendingMcp?: boolean } = {},
) {
  let resolvePending: ((value: unknown) => void) | null = null;
  const mcpHttp = options.pendingMcp
    ? ({ get: vi.fn(async () => new Promise((resolve) => { resolvePending = resolve; })) } as McpHttp)
    : (options.mcpHttp ?? fakeMcpHttp());
  const keysHttp = options.keysHttp ?? fakeKeysHttpForTab();
  const mcp = useAdminMcp({ http: mcpHttp });
  const wrapper = mountAdmin(McpTab, { props: { mcp, keysHttp }, locale: options.locale });
  await settle();
  return { wrapper, mcp, mcpHttp, keysHttp, resolvePending: resolvePending as ((value: unknown) => void) | null };
}

describe("McpTab", () => {
  it("reads the tab and the keys with the admin key, and shows every part", async () => {
    const { wrapper } = await mountTab();

    const mcpCalls = calls.filter((c) => c.method === "GET" && c.url.includes("/admin/mcp?"));
    const keysCalls = calls.filter((c) => c.method === "GET" && c.url.endsWith("/keys"));
    expect(mcpCalls).toHaveLength(1);
    expect(mcpCalls[0].url).toMatch(/\/admin\/mcp\?skip=0&take=25$/);
    expect(mcpCalls[0].headers).toEqual({ "X-Admin-Key": "admin-key" });
    expect(keysCalls[0].headers).toEqual({ "X-Admin-Key": "admin-key" });
    for (const part of ["mcp-status", "mcp-keys-section", "mcp-address", "mcp-tools", "mcp-guarantees", "mcp-history"]) {
      expect(wrapper.find(`[data-test=${part}]`).exists()).toBe(true);
    }
    expect(wrapper.get("[data-test=mcp-url]").text()).toBe(`${window.location.origin}/api/mcp`);
  });

  it("says it is loading until the manager answers", async () => {
    const { wrapper, resolvePending } = await mountTab({ pendingMcp: true });

    expect(wrapper.get("[role=status]").text()).toBe("Loading...");
    expect(wrapper.get("[data-test=mcp-refresh]").classes()).toContain("v-btn--loading");

    resolvePending?.(mcpAnswer());
    await settle();
    expect(wrapper.find("[role=status]").exists()).toBe(false);
    expect(wrapper.find("[data-test=mcp-status]").exists()).toBe(true);
  });

  it.each([
    [500, "The manager did not answer."],
    [401, "The admin key was refused."],
    [403, "The admin key was refused."],
  ])("says why the tab could not be read (%#)", async (status, message) => {
    const mcpHttp: McpHttp = {
      get: vi.fn(async () => {
        throw Object.assign(new Error(`HTTP ${status}`), { status, response: { status, data: null } });
      }),
    };
    const { wrapper } = await mountTab({ mcpHttp });

    expect(wrapper.get("[data-test=mcp-error]").text()).toBe(message);
    expect(wrapper.find("[data-test=mcp-status]").exists()).toBe(false);
  });

  it("says when the manager answers with something else", async () => {
    const mcpHttp = fakeMcpHttp({ hello: "world" });
    const { wrapper } = await mountTab({ mcpHttp });

    expect(wrapper.get("[data-test=mcp-error]").text()).toBe("The manager answered with something this page does not understand.");
  });

  it("reads everything again on refresh", async () => {
    const { wrapper } = await mountTab();

    await wrapper.get("[data-test=mcp-refresh]").trigger("click");
    await settle();

    const mcpCalls = calls.filter((c) => c.method === "GET" && c.url.includes("/admin/mcp?"));
    const keysCalls = calls.filter((c) => c.method === "GET" && c.url.endsWith("/keys"));
    expect(mcpCalls).toHaveLength(2);
    expect(keysCalls).toHaveLength(2);
  });

  it("loads the next page of the history after the ones shown", async () => {
    const more = mcpAnswer();
    const secondPage = {
      ...more,
      history: {
        ...more.history,
        skip: 2,
        items: [
          { id: 0, at: "2026-11-01T10:00:00Z", keyLevel: "admin", keyLabel: "Old key", tool: "rooms", summary: "x", outcome: "applied" },
        ],
      },
    };
    let callCount = 0;
    const mcpHttp: McpHttp = {
      get: vi.fn(async (url: string, credential: string) => {
        calls.push({ method: "GET", url, headers: { "X-Admin-Key": credential } });
        callCount++;
        return callCount === 1 ? mcpAnswer() : secondPage;
      }),
    };
    const { wrapper } = await mountTab({ mcpHttp });

    await wrapper.get("[data-test=mcp-load-more]").trigger("click");
    await settle();

    const mcpCalls = calls.filter((c) => c.method === "GET" && c.url.includes("/admin/mcp?"));
    expect(mcpCalls[1].url).toMatch(/skip=2&take=25$/);
    expect(wrapper.findAll("[data-test=mcp-history] tbody tr")).toHaveLength(3);
    expect(wrapper.find("[data-test=mcp-load-more]").exists()).toBe(false);
  });

  it("reads the tab again after a key is revoked, so the status counts it", async () => {
    const keysHttp = fakeKeysHttpForTab(keyListAnswer(), { onDelete: () => {} });
    const { wrapper } = await mountTab({ keysHttp });

    await wrapper.get("[data-test=mcp-revoke-k-read]").trigger("click");
    await settle();
    await bodyFind("[data-test=mcp-revoke-confirm]")!.trigger("click");
    await settle();

    const deleteCalls = calls.filter((c) => c.method === "DELETE" && c.url.includes("/k-read"));
    const mcpCalls = calls.filter((c) => c.method === "GET" && c.url.includes("/admin/mcp?"));
    expect(deleteCalls).toHaveLength(1);
    expect(mcpCalls).toHaveLength(2);
  });

  it("passes on an admin's ask for the site admin key", async () => {
    const keysHttp = fakeKeysHttpForTab(keyListAnswer({ canManage: false }));
    const { wrapper } = await mountTab({ keysHttp });

    await wrapper.get("[data-test=mcp-keys-use-admin-key]").trigger("click");

    expect(wrapper.emitted("askKey")).toHaveLength(1);
    expect(wrapper.find("[data-test=mcp-new-key]").exists()).toBe(false);
  });

  it("speaks Portuguese", async () => {
    const { wrapper } = await mountTab({ locale: "pt" });

    expect(wrapper.text()).toContain("O que o servidor MCP oferece a um assistente de IA");
  });
});