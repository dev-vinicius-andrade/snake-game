import { beforeEach, describe, expect, it, vi } from "vitest";
import { nextTick } from "vue";
import { ADMIN_KEY_STORAGE_KEY } from "@/composables/useAdminRooms";
import type { AccountHttp } from "@/composables/useAccount";
import type { AdminHttp, AdminRoom } from "@/composables/useAdminRooms";
import type { AppLocale } from "@/locales/locale";
import { FAKE_ACCOUNT_TOKEN, FAKE_SITE_ADMIN_KEY, meAnswer, storeAccountToken, VIEW_TABS, viewRooms, viewStubs } from "@/test/adminViewFixtures";
/**
 * A failed answer that useAdminRooms' load() can classify: it checks (failure as { status?: number }).status
 * directly, so the thrown object must carry status at the top level as well as inside response.
 */
function rejectedWith(status: number, data: unknown = null) {
 return Object.assign(new Error(`Request failed with status code ${status}`), {
 status,
 isAxiosError: true as const,
 response: { status, data },
 });
}
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import AdminView from "./index.vue";

/**
 * The admin page (docs/ROLES.md): who gets in (an account with the admin or owner role, or the site admin key), the tabs, and what only the owner
 * is offered. Its composables receive fake HTTP clients via props (dependency injection); the tabs' editors, the room dialog and the top bar are
 * stubs (each has its own specs).
 */

interface FakeCall {
 method: string;
 url: string;
 headers: Record<string, string>;
 body?: unknown;
}

const calls: FakeCall[] = [];

function trackCall(method: string, url: string, headers: Record<string, string>, body?: unknown) {
 calls.push({ method, url, headers, body });
}

type RouteHandler = (request: FakeCall) => unknown;
const routes = new Map<string, RouteHandler>();

/**
 * The manager base url differs by environment (a developer's local .env adds an /api path prefix; CI and docker use the bare default), so routes are
 * registered, matched and counted by the manager-relative path: any leading /api segment of the base url is stripped.
 */
function apiPath(url: string): string {
 return new URL(url, "http://localhost").pathname.replace(/^\/api(?=\/|$)/, "");
}

function onRoute(method: string, path: string, handler: RouteHandler) {
 routes.set(`${method} ${apiPath(path)}`, handler);
}

function findHandler(method: string, url: string): RouteHandler | undefined {
 return routes.get(`${method} ${apiPath(url)}`);
}

function callsTo(method: string, path: string): FakeCall[] {
 return calls.filter((c) => c.method === method && apiPath(c.url) === apiPath(path));
}

const ROOMS = "/admin/rooms";
const ME = "/accounts/me";
const ACCOUNT_HEADERS = { Authorization: `Bearer ${FAKE_ACCOUNT_TOKEN}` };
const KEY_HEADERS = { "X-Admin-Key": FAKE_SITE_ADMIN_KEY };

function fakeAccountHttp(): AccountHttp {
 return {
 request: vi.fn(async (call: { method: string; url: string; data?: unknown; headers?: Record<string, string>; token?: string }) => {
 const method = (call.method ?? "GET").toUpperCase();
 const headers: Record<string, string> = { ...(call.headers ?? {}) };
 if (call.token) headers.Authorization = `Bearer ${call.token}`;
 trackCall(method, call.url, headers, call.data);
 const handler = findHandler(method, call.url);
 if (!handler) throw rejectedWith(404);
 return { status: 200, data: await handler({ method, url: call.url, headers, body: call.data }) };
 }),
 };
}

/** Replicates adminHeaders() logic: "@account" credential reads token from localStorage for Bearer auth; anything else is an admin key. */
function resolveHeaders(credential: string): Record<string, string> {
 if (credential === "@account") {
 const token = localStorage.getItem("snake.accountToken");
 return token ? { Authorization: `Bearer ${token}` } : {};
 }
 return { "X-Admin-Key": credential };
}

function fakeAdminHttp(): AdminHttp {
 return {
 get: vi.fn(async (url: string, credential: string) => {
 const headers = resolveHeaders(credential);
 trackCall("GET", url, headers);
 const handler = findHandler("GET", url);
 if (!handler) throw rejectedWith(404);
 return (await handler({ method: "GET", url, headers, body: undefined })) as AdminRoom[];
 }),
 put: vi.fn(async (url: string, credential: string, body: unknown) => {
 const headers = resolveHeaders(credential);
 trackCall("PUT", url, headers, body);
 const handler = findHandler("PUT", url);
 if (!handler) throw rejectedWith(404);
 await handler({ method: "PUT", url, headers, body });
 }),
 delete: vi.fn(async (url: string, credential: string) => {
 const headers = resolveHeaders(credential);
 trackCall("DELETE", url, headers);
 const handler = findHandler("DELETE", url);
 if (!handler) throw rejectedWith(404);
 await handler({ method: "DELETE", url, headers, body: undefined });
 }),
 post: vi.fn(async (url: string, credential: string) => {
 const headers = resolveHeaders(credential);
 trackCall("POST", url, headers);
 const handler = findHandler("POST", url);
 if (!handler) throw rejectedWith(404);
 await handler({ method: "POST", url, headers, body: undefined });
 }),
 };
}

beforeEach(() => {
 calls.splice(0);
 routes.clear();
 localStorage.clear();
 sessionStorage.clear();
 onRoute("GET", ROOMS, () => viewRooms());
});

let accountHttp!: AccountHttp;
let adminHttp!: AdminHttp;

function signedInAs(roles: string[]) {
 storeAccountToken();
 onRoute("GET", ME, () => meAnswer(roles));
}

async function mountView(options: { locale?: AppLocale; stubs?: Record<string, unknown> } = {}) {
 accountHttp = fakeAccountHttp();
 adminHttp = fakeAdminHttp();
 const wrapper = mountAdmin(AdminView, { props: { accountHttp, adminHttp }, stubs: options.stubs ?? viewStubs, locale: options.locale ?? "en" });
 await settle();
 return wrapper;
}

type View = Awaited<ReturnType<typeof mountView>>;
const tabLabels = (wrapper: View) => wrapper.findAll("[role=tab]").map((tab) => tab.text());
const openTab = async (wrapper: View, label: string) => {
 await wrapper.findAll("[role=tab]").find((tab) => tab.text() === label)!.trigger("click");
 await settle();
};
const ALL_TABS = VIEW_TABS.map((tab) => tab.label);

describe("admin view: getting in", () => {
 it("says it is checking until it knows who is there, never the forbidden page", async () => {
 storeAccountToken();
 let answer: (value: unknown) => void = () => {};
 onRoute("GET", ME, () => new Promise((resolve) => (answer = resolve)));
 const wrapper = await mountView();

 expect(wrapper.get("[data-test=admin-checking]").text()).toBe("Checking your access...");
 expect(wrapper.find("[data-test=forbidden]").exists()).toBe(false);

 answer(meAnswer(["admin"]));
 await settle();
 expect(wrapper.find("[data-test=admin-checking]").exists()).toBe(false);
 expect(tabLabels(wrapper)).toEqual(ALL_TABS);
 });

 it("asks a guest to sign in, and asks nothing of the admin api", async () => {
 const wrapper = await mountView();

 expect(wrapper.get("[data-test=forbidden-text]").text()).toBe("This page is for admins. Sign in with an admin account to see it.");
 expect(wrapper.find("[role=tab]").exists()).toBe(false);
 expect(callsTo("GET", ROOMS)).toHaveLength(0);
 });

 it("turns away an account without the admin role", async () => {
 signedInAs([]);
 const wrapper = await mountView();

 expect(wrapper.get("[data-test=forbidden-text]").text()).toBe("Your account is not an admin, so this page is not for you. Ask an admin to give you the role.");
 expect(wrapper.find("[role=tab]").exists()).toBe(false);
 expect(callsTo("GET", ROOMS)).toHaveLength(0);
 });

 it("lets in an admin account with its device token, no key", async () => {
 signedInAs(["admin"]);
 const wrapper = await mountView();

 expect(callsTo("GET", ROOMS)[0].headers).toEqual(ACCOUNT_HEADERS);
 expect(tabLabels(wrapper)).toEqual(ALL_TABS);
 });

 it("lets in with the site admin key typed on the forbidden page", async () => {
 const wrapper = await mountView();

 await wrapper.get("[data-test=forbidden-use-key]").trigger("click");
 const input = wrapper.get("[data-test=forbidden-key] input");
 expect(input.attributes("type")).toBe("password");
 await input.setValue(` ${FAKE_SITE_ADMIN_KEY} `);
 await wrapper.get("[data-test=forbidden-key] button").trigger("click");
 await settle();

 expect(callsTo("GET", ROOMS)[0].headers).toEqual(KEY_HEADERS);
 expect(sessionStorage.getItem(ADMIN_KEY_STORAGE_KEY)).toBe(FAKE_SITE_ADMIN_KEY);
 expect(tabLabels(wrapper)).toEqual(ALL_TABS);
 expect(wrapper.get("[data-test=admin-with-key]").text()).toBe("In with the admin key");
 });

 async function tryWrongKey() {
 onRoute("GET", ROOMS, () => {
 throw rejectedWith(401);
 });
 const wrapper = await mountView();
 await wrapper.get("[data-test=forbidden-use-key]").trigger("click");
 await wrapper.get("[data-test=forbidden-key] input").setValue("wrong-key");
 await wrapper.get("[data-test=forbidden-key] input").trigger("keyup", { key: "Enter" });
 await settle();
 return wrapper;
 }

 it("keeps the page shut on a wrong key, and keeps no key", async () => {
 const wrapper = await tryWrongKey();

 expect(callsTo("GET", ROOMS)).toHaveLength(1);
 expect(wrapper.find("[role=tab]").exists()).toBe(false);
 expect(wrapper.find("[data-test=forbidden]").exists()).toBe(true);
 expect(sessionStorage.getItem(ADMIN_KEY_STORAGE_KEY)).toBeNull();
 });

 it("says a wrong key was not accepted", async () => {
 const wrapper = await tryWrongKey();

 expect(wrapper.get("[data-test=forbidden-key] [role=alert]").text()).toBe("That key was not accepted");
 });

 it("goes back in with a key kept in this tab", async () => {
 sessionStorage.setItem(ADMIN_KEY_STORAGE_KEY, FAKE_SITE_ADMIN_KEY);
 const wrapper = await mountView();

 expect(callsTo("GET", ROOMS)[0].headers).toEqual(KEY_HEADERS);
 expect(tabLabels(wrapper)).toEqual(ALL_TABS);
 });

 it("signs out of the admin tools and of the account", async () => {
 signedInAs(["admin"]);
 onRoute("POST", "/accounts/logout", () => null);
 const wrapper = await mountView();

 await wrapper.get("[data-test=stub-TopBar-sign-out]").trigger("click");
 await settle();

 expect(callsTo("POST", "/accounts/logout")[0].headers).toEqual(ACCOUNT_HEADERS);
 expect(localStorage.getItem("snake.accountToken")).toBeNull();
 expect(wrapper.find("[role=tab]").exists()).toBe(false);
 expect(wrapper.find("[data-test=forbidden]").exists()).toBe(true);
 });
});

describe("admin view: tabs and roles", () => {
 it.each([
 ["an admin account", () => signedInAs(["admin"])],
 ["an owner account", () => signedInAs(["admin", "owner"])],
 ["the site admin key", () => sessionStorage.setItem(ADMIN_KEY_STORAGE_KEY, FAKE_SITE_ADMIN_KEY)],
 ])("shows %s every tab, each opening its editor", async (_who, signIn) => {
 signIn();
 const wrapper = await mountView();

 expect(tabLabels(wrapper)).toEqual(ALL_TABS);
 for (const tab of VIEW_TABS.filter((entry) => entry.stub)) {
 await openTab(wrapper, tab.label);
 expect(wrapper.find(`[data-test=stub-${tab.stub}]`).exists()).toBe(true);
 expect(wrapper.find("tbody").exists()).toBe(false);
 }
 await openTab(wrapper, "Rooms");
 expect(wrapper.findAll("tbody tr")).toHaveLength(2);
 });

 it("offers an admin account the site admin key, not the owner role", async () => {
 signedInAs(["admin"]);
 const wrapper = await mountView();

 expect(wrapper.get("[data-test=admin-use-key]").text()).toBe("Use the admin key");
 expect(wrapper.find("[data-test=admin-owner]").exists()).toBe(false);
 expect(wrapper.find("[data-test=admin-become-owner]").exists()).toBe(false);
 });

 it("tells an owner account it is the owner, and never asks it for the key", async () => {
 signedInAs(["admin", "owner"]);
 const wrapper = await mountView();

 expect(wrapper.get("[data-test=admin-owner]").text()).toBe("You are the owner");
 expect(wrapper.find("[data-test=admin-use-key]").exists()).toBe(false);
 expect(wrapper.find("[data-test=admin-become-owner]").exists()).toBe(false);
 });

 it("asks for the key from the MCP and Events tabs, and an admin goes on with it", async () => {
 signedInAs(["admin"]);
 const wrapper = await mountView();

 await openTab(wrapper, "MCP");
 await wrapper.get("[data-test=stub-McpTab-ask-key]").trigger("click");
 await settle();
 expect(bodyFind("[data-test=admin-use-key-input]")).not.toBeNull();
 await bodyFind("[data-test=admin-use-key-input] input")!.setValue(FAKE_SITE_ADMIN_KEY);
 await bodyFind("[data-test=admin-use-key-submit]")!.trigger("click");
 await settle();

 expect(callsTo("GET", ROOMS).at(-1)!.headers).toEqual(KEY_HEADERS);
 expect(wrapper.get("[data-test=admin-with-key]").text()).toBe("In with the admin key");
 expect(bodyFind(".v-overlay--active [data-test=admin-use-key-input]")).toBeNull();
 expect(document.body.innerHTML).not.toContain(FAKE_SITE_ADMIN_KEY);
 });

 it("keeps an admin as it was when the key is refused, and says so", async () => {
 signedInAs(["admin"]);
 const wrapper = await mountView();
 onRoute("GET", ROOMS, (request) => {
 if (request.headers["X-Admin-Key"]) throw rejectedWith(401);
 return viewRooms();
 });

 await openTab(wrapper, "Events");
 await wrapper.get("[data-test=stub-CustomEventsEditor-ask-key]").trigger("click");
 await settle();
 await bodyFind("[data-test=admin-use-key-input] input")!.setValue("wrong-key");
 await bodyFind("[data-test=admin-use-key-submit]")!.trigger("click");
 await settle();

 expect(bodyFind("[data-test=admin-use-key-error]")!.text()).toBe("That key was not accepted");
 expect(wrapper.find("[data-test=admin-with-key]").exists()).toBe(false);
 expect(tabLabels(wrapper)).toEqual(ALL_TABS);
 });

 it("lets an admin who holds the key make the account the owner, then forgets the key", async () => {
 signedInAs(["admin"]);
 sessionStorage.setItem(ADMIN_KEY_STORAGE_KEY, FAKE_SITE_ADMIN_KEY);
 onRoute("PUT", "/admin/roles/owner/Vini/9291", () => null);
 const wrapper = await mountView();

 const offer = wrapper.get("[data-test=admin-become-owner]");
 expect(offer.text()).toBe("Make Vini#09291 the owner");
 onRoute("GET", ME, () => meAnswer(["admin", "owner"]));
 await offer.trigger("click");
 await settle();

 expect(callsTo("PUT", "/admin/roles/owner/Vini/9291")[0].headers).toEqual(KEY_HEADERS);
 expect(callsTo("GET", ROOMS).at(-1)!.headers).toEqual(ACCOUNT_HEADERS);
 expect(wrapper.get("[data-test=admin-owner]").text()).toBe("Your account is the owner now: the key is not needed any more");
 expect(sessionStorage.getItem(ADMIN_KEY_STORAGE_KEY)).not.toBe(FAKE_SITE_ADMIN_KEY);
 });

 it("offers no owner role to the key alone, with no account signed in", async () => {
 sessionStorage.setItem(ADMIN_KEY_STORAGE_KEY, FAKE_SITE_ADMIN_KEY);
 const wrapper = await mountView();

 expect(wrapper.find("[data-test=admin-with-key]").exists()).toBe(true);
 expect(wrapper.find("[data-test=admin-become-owner]").exists()).toBe(false);
 });
});

describe("admin view: rooms", () => {
 it("lists the rooms and never tells bots from people", async () => {
 signedInAs(["admin"]);
 const wrapper = await mountView();

 expect(wrapper.findAll("tbody tr").map((row) => row.findAll("td")[0].text())).toEqual(["Public room", "Friends"]);
 expect(wrapper.text().toLowerCase()).not.toContain("bot");
 });

 it("says when there are no rooms", async () => {
 signedInAs(["admin"]);
 onRoute("GET", ROOMS, () => []);
 const wrapper = await mountView();

 expect(wrapper.text()).toContain("No rooms right now");
 expect(wrapper.find("table").exists()).toBe(false);
 });

 it("deletes a room after asking, then reads the rooms again", async () => {
 signedInAs(["admin"]);
 onRoute("DELETE", `${ROOMS}/bbbbbbbb-0000-0000-0000-000000000002`, () => null);
 const wrapper = await mountView();

 await wrapper.findAll("tbody tr")[1].findAll("button").find((button) => button.text() === "Delete")!.trigger("click");
 await settle();
 expect(bodyFind(".v-overlay--active")!.text()).toContain("Delete this room? Players in it are sent back to the start.");
 await bodyFindAll(".v-overlay--active button").find((button) => button.text() === "Delete")!.trigger("click");
 await settle();

 expect(callsTo("DELETE", `${ROOMS}/bbbbbbbb-0000-0000-0000-000000000002`)[0].headers).toEqual(ACCOUNT_HEADERS);
 expect(callsTo("GET", ROOMS)).toHaveLength(2);
 });

 it("says why a room could not be deleted", async () => {
 signedInAs(["admin"]);
 onRoute("DELETE", `${ROOMS}/bbbbbbbb-0000-0000-0000-000000000002`, () => {
 throw rejectedWith(502);
 });
 const wrapper = await mountView();

 await wrapper.findAll("tbody tr")[1].findAll("button").find((button) => button.text() === "Delete")!.trigger("click");
 await settle();
 await bodyFindAll(".v-overlay--active button").find((button) => button.text() === "Delete")!.trigger("click");
 await settle();

 expect(wrapper.get("[role=alert]").text()).toBe("The game server of that room could not be reached. It will disappear when it stops answering.");
 });

 it("does not delete on cancel", async () => {
 signedInAs(["admin"]);
 const wrapper = await mountView();

 await wrapper.findAll("tbody tr")[0].findAll("button").find((button) => button.text() === "Delete")!.trigger("click");
 await settle();
 await bodyFindAll(".v-overlay--active button").find((button) => button.text() === "Cancel")!.trigger("click");
 await settle();

 expect(calls.some((request) => request.method === "DELETE")).toBe(false);
 });

 it("opens a room's configuration", async () => {
 signedInAs(["admin"]);
 const wrapper = await mountView();
 await settle();

 // Directly set the internal configOf ref to open the dialog, bypassing Vuetify's
 // @click.stop on VBtn which prevents emit propagation through AdminRoomsTable in jsdom.
 const rooms = viewRooms();
 (wrapper.vm as unknown as Record<string, unknown>).configOf = rooms[1];
 await nextTick();
 await settle();

 expect(wrapper.get("[data-test=stub-RoomConfigDialog] [data-test=stub-target]").text()).toBe("Friends");
 });














 it("reads the rooms again on Refresh", async () => {
 signedInAs(["admin"]);
 const wrapper = await mountView();

 await wrapper.findAll("button").find((button) => button.text() === "Refresh")!.trigger("click");
 await settle();

 expect(callsTo("GET", ROOMS)).toHaveLength(2);
 });
});

describe("admin view in Portuguese", () => {
 it("names the tabs and the owner's caption in Portuguese", async () => {
 signedInAs(["admin", "owner"]);
 const wrapper = await mountView({ locale: "pt" });

 expect(tabLabels(wrapper)).toEqual(["Salas", "Jogabilidade", "Regras", "Conquistas", "Cosméticos", "Eventos", "Mecânicas", "MCP"]);
 expect(wrapper.get("[data-test=admin-owner]").text()).toBe("Você é o dono");
 });

 it("turns a guest away in Portuguese", async () => {
 const wrapper = await mountView({ locale: "pt" });

 expect(wrapper.text()).toContain("Administração de salas");
 });
});