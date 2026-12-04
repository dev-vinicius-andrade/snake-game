import { afterEach, describe, expect, it, vi } from "vitest";
import type { AppLocale } from "@/locales/locale";
import { FAKE_NEW_KEY, fakeKeysHttp, fakeMcpKeys, KEYS_URL, keysFailure } from "@/test/mcpFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import McpNewKeyDialog from "./McpNewKeyDialog.vue";

/**
 * Making an MCP key (only the owner opens it): a label, a level, an expiry; then the key shown once with its command. The key lives in the
 * composable's `revealed` only while the dialog is open.
 */
async function mountDialog(http = fakeKeysHttp(), locale: AppLocale = "en") {
  const { keys } = fakeMcpKeys(http);
  await keys.load();
  const wrapper = mountAdmin(McpNewKeyDialog, { props: { keys, path: "/api/mcp" }, locale });
  await settle();
  return { wrapper, keys, http };
}

const dialog = () => bodyFind("[data-test=mcp-new-key-dialog]")!;
const labelInput = () => bodyFind("[data-test=mcp-key-label] input")!;
const create = async () => {
  await bodyFind("[data-test=mcp-key-create]")!.trigger("click");
  await settle();
};

async function pick(select: string, text: string) {
  await bodyFind(`[data-test=${select}] .v-field`)!.trigger("click");
  await settle();
  await bodyFindAll(".v-overlay--active .v-list-item")
    .find((item) => item.text() === text)!
    .trigger("click");
  await settle();
}

afterEach(() => {
  vi.useRealTimers();
});

describe("McpNewKeyDialog", () => {
  it("asks for a label, a level (read unless told) and an expiry (90 days unless told)", async () => {
    await mountDialog();

    expect(dialog().text()).toContain("New MCP key");
    expect(bodyFind("[data-test=mcp-key-level]")!.text()).toContain("read: the read tools only");
    expect(bodyFind("[data-test=mcp-key-expiry]")!.text()).toContain("90 days");
    expect(bodyFind("[data-test=mcp-key-owner-note]")).toBeNull();
  });

  it("says an admin key acts as the owner once that level is picked", async () => {
    await mountDialog();

    await pick("mcp-key-level", "admin: every tool, changes take two calls");

    expect(bodyFind("[data-test=mcp-key-owner-note]")!.text()).toContain("An admin key you make acts as you, the owner");
  });

  it.each([
    ["", "A label is needed."],
    ["   ", "A label is needed."],
    ["x".repeat(33), "At most 32 characters."],
    ["claude LAPTOP", "A working key already has that label."],
  ])("refuses the label %j before asking the server", async (label, message) => {
    const { http } = await mountDialog();

    await labelInput().setValue(label);
    await create();

    expect(dialog().text()).toContain(message);
    expect(http.post).not.toHaveBeenCalled();
  });

  it("takes a label of a revoked key again", async () => {
    const { http } = await mountDialog();

    await labelInput().setValue("Old key");
    await create();

    expect(http.post).toHaveBeenCalledTimes(1);
  });

  it("makes the key, then shows it once with the command that uses it", async () => {
    const { wrapper, http, keys } = await mountDialog();

    await labelInput().setValue("  New laptop ");
    await pick("mcp-key-level", "admin: every tool, changes take two calls");
    await pick("mcp-key-expiry", "1 year");
    await create();

    expect(http.post).toHaveBeenCalledWith(KEYS_URL, { label: "New laptop", level: "admin", expiry: "1y" }, "admin-key");
    expect(wrapper.emitted("created")).toHaveLength(1);
    expect(http.get).toHaveBeenCalledTimes(2);
    expect(bodyFind("[data-test=mcp-key-once]")!.text()).toContain("You will not see it again");
    expect(bodyFind("[data-test=mcp-key-value]")!.text()).toBe(FAKE_NEW_KEY);
    expect(bodyFind("[data-test=mcp-key-command]")!.text()).toBe(
      `claude mcp add --transport http snake ${window.location.origin}/api/mcp --header "Authorization: Bearer ${FAKE_NEW_KEY}"`
    );
    expect(bodyFind("[data-test=mcp-key-label]")).toBeNull();
    expect(keys.revealed.value?.key).toBe(FAKE_NEW_KEY);
  });

  it("forgets the key when closed: it is gone from the page and the composable", async () => {
    const { wrapper, keys } = await mountDialog();
    await labelInput().setValue("New laptop");
    await create();

    await bodyFind("[data-test=mcp-key-done]")!.trigger("click");
    await settle();

    expect(wrapper.emitted("close")).toHaveLength(1);
    expect(keys.revealed.value).toBeNull();
    expect(document.body.innerHTML).not.toContain(FAKE_NEW_KEY);
    const stored = (storage: Storage) => Array.from({ length: storage.length }, (_, index) => storage.getItem(storage.key(index)!));
    expect([...stored(sessionStorage), ...stored(localStorage)].join("\n")).not.toContain(FAKE_NEW_KEY);
    expect(window.location.href).not.toContain(FAKE_NEW_KEY);
  });

  it("forgets the key when it goes away without Done", async () => {
    const { wrapper, keys } = await mountDialog();
    await labelInput().setValue("New laptop");
    await create();

    wrapper.unmount();

    expect(keys.revealed.value).toBeNull();
  });

  it("copies the key and the command", async () => {
    vi.useFakeTimers();
    const writeText = vi.fn(async (_text: string) => {});
    Object.defineProperty(navigator, "clipboard", { value: { writeText }, configurable: true });
    await mountDialog();
    await labelInput().setValue("New laptop");
    await create();

    await bodyFind("[data-test=mcp-copy-key]")!.trigger("click");
    await settle();
    expect(writeText).toHaveBeenLastCalledWith(FAKE_NEW_KEY);
    expect(bodyFind("[data-test=mcp-copy-key]")!.text()).toBe("Copied");

    await bodyFind("[data-test=mcp-copy-key-command]")!.trigger("click");
    await settle();
    expect(writeText).toHaveBeenLastCalledWith(bodyFind("[data-test=mcp-key-command]")!.text());

    await vi.advanceTimersByTimeAsync(2000);
    expect(bodyFind("[data-test=mcp-copy-key-command]")!.text()).toBe("Copy");
  });

  it.each([
    [403, "ownerOnly", "Only the owner (with the site admin key) can make or revoke keys."],
    [409, "labelTaken", "A working key already has that label."],
    [400, "tooManyKeys", "There are already 20 working keys: revoke one first."],
    [500, undefined, "The keys could not be read or changed right now."],
  ])("says why the server refused (%i %s) and shows no key", async (status, code, message) => {
    const http = fakeKeysHttp();
    http.post.mockRejectedValueOnce(keysFailure(status, code));
    const { wrapper, keys } = await mountDialog(http);

    await labelInput().setValue("New laptop");
    await create();

    expect(bodyFind("[data-test=mcp-key-error]")!.text()).toBe(message);
    expect(bodyFind("[data-test=mcp-key-revealed]")).toBeNull();
    expect(keys.revealed.value).toBeNull();
    expect(wrapper.emitted("created")).toBeUndefined();
  });

  it("cancels without asking the server", async () => {
    const { wrapper, http } = await mountDialog();

    await bodyFindAll("[data-test=mcp-new-key-dialog] button")
      .find((button) => button.text() === "Cancel")!
      .trigger("click");

    expect(wrapper.emitted("close")).toHaveLength(1);
    expect(http.post).not.toHaveBeenCalled();
  });

  it("speaks Portuguese", async () => {
    await mountDialog(fakeKeysHttp(), "pt");

    await create();

    expect(dialog().text()).toContain("Um nome é necessário.");
  });
});
