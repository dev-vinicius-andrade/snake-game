import { vi } from "vitest";
import { useAdminMcpKeys, type McpKeysHttp } from "@/composables/useAdminMcpKeys";
import { parseMcpPayload, type McpPayload } from "@/game/mcpTab";

/**
 * Data and a fake manager for the specs of the MCP tab (src/components/admin/mcp). `mcpAnswer` and `keyListAnswer` are what the manager answers for
 * `GET /admin/mcp` and `GET /admin/mcp/keys`; `fakeKeysHttp` stands in for the keys routes at the composable's `http` option. Every key here is fake.
 */
export const MCP_MANAGER_URL = "http://manager.test";
export const KEYS_URL = `${MCP_MANAGER_URL}/admin/mcp/keys`;

/** A key the manager hands back once, on create. Obviously not a real one. */
export const FAKE_NEW_KEY = "snk_admin_FAKE-KEY-FOR-SPECS-0000000000";

/** What the manager answers for the tab: on, three tools (a read, a two-call write, a one-call write), two guarantees, two changes of three. */
export function mcpAnswer(overrides: Record<string, unknown> = {}) {
  return {
    status: { on: true, keys: { read: 2, admin: 1 }, fromSettings: { read: 1, admin: 0 }, stored: { read: 1, admin: 1 }, notes: [] as string[] },
    address: "/api/mcp",
    tools: [
      {
        name: "rooms",
        description: "Lists the rooms open now.",
        kind: "read",
        level: "read",
        twoCalls: false,
        inputs: [],
      },
      {
        name: "change_setting",
        description: "Changes one game setting by key.",
        kind: "write",
        level: "admin",
        twoCalls: true,
        inputs: [
          { name: "key", type: "string", description: "The setting's key.", required: true },
          { name: "confirm", type: "string", description: null, required: false },
        ],
      },
      {
        name: "preview_setting",
        description: "Says what a change would do.",
        kind: "write",
        level: "admin",
        twoCalls: false,
        inputs: [{ name: "key", type: "string", description: null, required: true }],
      },
    ],
    guarantees: ["A key never shows another key.", "Every change takes two calls."],
    history: {
      stored: true,
      total: 3,
      skip: 0,
      take: 25,
      note: null,
      items: [
        {
          id: 2,
          at: "2026-11-20T10:00:00Z",
          keyLevel: "admin",
          keyLabel: "Claude laptop",
          tool: "change_setting",
          summary: "coins.daily: 20 -> 30\nbots.count: 4 -> 6",
          outcome: "applied",
        },
        {
          id: 1,
          at: "2026-11-21T10:00:00Z",
          keyLevel: "admin",
          keyLabel: "Bot runner",
          tool: "add_perk",
          summary: "perk speedy",
          outcome: "refused",
          reason: "revisionChanged",
        },
      ],
    },
    ...overrides,
  };
}

/** The tab's data as the composable keeps it. */
export const mcpPayload = (overrides: Record<string, unknown> = {}): McpPayload => parseMcpPayload(mcpAnswer(overrides))!;

/** The keys the manager lists: one of the settings, a working admin key the owner made, a working read key, and a revoked one. */
export const mcpKeyEntries = [
  { id: null, label: "read-1", level: "read", source: "settings", state: "active" },
  {
    id: "k-admin",
    label: "Claude laptop",
    level: "admin",
    source: "page",
    prefix: "snk_admin_AbCd",
    createdAt: "2026-11-10T09:00:00Z",
    createdBy: "owner",
    lastUsedAt: "2026-11-20T10:00:00Z",
    expiresAt: null,
    state: "active",
    speaksForOwner: true,
  },
  {
    id: "k-read",
    label: "Assistant reader",
    level: "read",
    source: "page",
    prefix: "snk_read_EfGh",
    createdAt: "2026-11-12T09:00:00Z",
    lastUsedAt: null,
    expiresAt: "2027-02-10T09:00:00Z",
    state: "active",
    speaksForOwner: false,
  },
  {
    id: "k-old",
    label: "Old key",
    level: "admin",
    source: "page",
    prefix: "snk_admin_IjKl",
    createdAt: "2026-10-01T09:00:00Z",
    lastUsedAt: "2026-10-02T09:00:00Z",
    expiresAt: null,
    state: "revoked",
    speaksForOwner: false,
  },
];

/** What `GET /admin/mcp/keys` answers: the owner (canManage) unless told. */
export function keyListAnswer(overrides: Record<string, unknown> = {}) {
  return { canManage: true, available: true, note: null, limits: { maxActive: 20, maxLabel: 32, expiries: ["never", "30d", "90d", "1y"] }, keys: mcpKeyEntries, ...overrides };
}

/** A failed call as the composable's http makes it: the HTTP status and the manager's error code. */
export const keysFailure = (status: number, code?: string) => Object.assign(new Error(`HTTP ${status}`), { status, code });

/** The keys routes: the list, a create that answers with `FAKE_NEW_KEY`, and a revoke. */
export function fakeKeysHttp(list: unknown = keyListAnswer()) {
  const http = {
    get: vi.fn<[string, string], Promise<unknown>>(async () => list),
    post: vi.fn<[string, unknown, string], Promise<unknown>>(async (_url, body) => ({
      key: FAKE_NEW_KEY,
      entry: { id: "k-new", label: (body as { label: string }).label, level: (body as { level: string }).level, source: "page", prefix: "snk_admin_FAKE", state: "active" },
    })),
    delete: vi.fn<[string, string], Promise<void>>(async () => undefined),
  };
  return http satisfies McpKeysHttp;
}

/** A real `useAdminMcpKeys` on the fake routes, signed in with an admin key. */
export function fakeMcpKeys(http = fakeKeysHttp()) {
  const keys = useAdminMcpKeys({ managerUrl: MCP_MANAGER_URL, http, storage: { getItem: () => "admin-key", setItem: () => {}, removeItem: () => {} } });
  return { keys, http };
}
