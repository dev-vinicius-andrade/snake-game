import { defineComponent, h, type PropType } from "vue";
import { ACCOUNT_TOKEN_STORAGE_KEY } from "@/composables/useAccount";
import type { AdminRoom } from "@/composables/useAdminRooms";

/**
 * Data and stand-ins for the spec of the admin view (src/views/admin/index.vue). The view's composables run as in the site, on a fake axios; the
 * tabs' editors, the room dialog and the top bar are replaced by stubs that say they are there (each has its own specs), so the spec looks at
 * the view: who gets in, which tabs and which owner-only offers each role sees.
 */
export const FAKE_ACCOUNT_TOKEN = "fake-device-token-for-specs";
export const FAKE_SITE_ADMIN_KEY = "fake-site-admin-key-for-specs";

/** What `GET /accounts/me` answers for an account with these roles (the manager adds admin to an owner, docs/ROLES.md). */
export function meAnswer(roles: string[]) {
  return { username: "Vini", tag: 9291, display: "Vini#09291", displayName: "Vini", linked: [], roles: ["user", ...roles] };
}

/** Signs a player in on this device, as a past sign in left it. */
export function storeAccountToken() {
  localStorage.setItem(ACCOUNT_TOKEN_STORAGE_KEY, FAKE_ACCOUNT_TOKEN);
}

/** The rooms the admin api lists: a public one and a private one. Bot fields a manager might add are there to check they are never shown. */
export function viewRooms(): AdminRoom[] {
  return [
    { id: "aaaaaaaa-0000-0000-0000-000000000001", code: null, name: null, isPrivate: false, players: 9, maxPlayers: 0, createdAt: new Date().toISOString(), server: "game-a" },
    { id: "bbbbbbbb-0000-0000-0000-000000000002", code: "ABC234", name: "Friends", isPrivate: true, players: 3, maxPlayers: 8, createdAt: new Date().toISOString(), server: "game-b" },
  ].map((room) => ({ ...room, bots: 4, isBot: true, botNames: ["BOT_Ana"] }) as unknown as AdminRoom);
}

/** A stand-in for one of the view's children: a marker, and a button that asks for the site admin key as the MCP and Events tabs do. */
function stub(name: string) {
  return defineComponent({
    name,
    props: { target: { type: Object as PropType<AdminRoom | null>, default: null } },
    emits: ["askKey", "sign-out", "close"],
    setup(props, { emit }) {
      return () =>
        h("div", { "data-test": `stub-${name}` }, [
          props.target ? h("span", { "data-test": "stub-target" }, props.target.name ?? props.target.id) : null,
          h("button", { type: "button", "data-test": `stub-${name}-ask-key`, onClick: () => emit("askKey") }, "ask key"),
          h("button", { type: "button", "data-test": `stub-${name}-sign-out`, onClick: () => emit("sign-out") }, "sign out"),
        ]);
    },
  });
}

/** The tabs, by their value and the stub that stands in for each one's editor. */
export const VIEW_TABS = [
  { value: "rooms", label: "Rooms", stub: null },
  { value: "gameplay", label: "Gameplay", stub: "GameplayEditor" },
  { value: "rules", label: "Rules", stub: "RulesEditor" },
  { value: "achievements", label: "Achievements", stub: "AchievementsEditor" },
  { value: "cosmetics", label: "Cosmetics", stub: "CosmeticsEditor" },
  { value: "events", label: "Events", stub: "CustomEventsEditor" },
  { value: "mechanics", label: "Mechanics", stub: "MechanicsEditor" },
  { value: "mcp", label: "MCP", stub: "McpTab" },
] as const;

export const viewStubs = Object.fromEntries(
  ["GameplayEditor", "RulesEditor", "AchievementsEditor", "CosmeticsEditor", "CustomEventsEditor", "MechanicsEditor", "McpTab", "RoomConfigDialog", "TopBar"].map((name) => [name, stub(name)])
);
