import { describe, expect, it } from "vitest";
import type { AppLocale } from "@/locales/locale";
import { fakeKeysHttp, fakeMcpKeys, KEYS_URL, keyListAnswer, keysFailure } from "@/test/mcpFixtures";
import { bodyFind, mountAdmin, settle } from "@/test/mountAdmin";
import McpKeysSection from "./McpKeysSection.vue";

/**
 * The keys of the MCP server: any admin sees the list (nothing secret in it); only the owner (canManage) makes and revokes keys (docs/MCP.md,
 * docs/ROLES.md). An admin is offered the site admin key instead.
 */
async function mountSection(http = fakeKeysHttp(), locale: AppLocale = "en") {
  const { keys } = fakeMcpKeys(http);
  await keys.load();
  const wrapper = mountAdmin(McpKeysSection, { props: { keys, path: "/api/mcp" }, locale });
  await settle();
  return { wrapper, keys, http };
}

type Section = Awaited<ReturnType<typeof mountSection>>["wrapper"];
const rowIds = (wrapper: Section) => wrapper.findAll("tbody tr").map((row) => row.attributes("data-test"));
const sortBy = (wrapper: Section, column: string) => wrapper.get(`button[aria-label="Sort by ${column}"]`).trigger("click");
const asAdmin = () => fakeKeysHttp(keyListAnswer({ canManage: false }));

describe("McpKeysSection", () => {
  it("lists the keys: the settings' first, then the working ones, then the revoked, with no secret", async () => {
    const { wrapper } = await mountSection();

    expect(rowIds(wrapper)).toEqual(["mcp-key-settings-read-1", "mcp-key-page-Assistant reader", "mcp-key-page-Claude laptop", "mcp-key-page-Old key"]);
    const settings = wrapper.get('[data-test="mcp-key-settings-read-1"]');
    expect(settings.text()).toContain("from the deploy settings");
    const admin = wrapper.get('[data-test="mcp-key-page-Claude laptop"]');
    expect(admin.text()).toContain("snk_admin_AbCd…");
    expect(admin.text()).toContain("working");
    expect(admin.text()).toContain("never");
    expect(wrapper.get('[data-test="mcp-key-page-Assistant reader"]').text()).toContain("not yet");
    expect(wrapper.get('[data-test="mcp-key-page-Old key"]').text()).toContain("revoked");
    expect(wrapper.get("[data-test=mcp-keys-settings-help]").text()).toContain("MCP_READ_KEY");
  });

  it("marks only an admin key the owner made with the owner chip", async () => {
    const { wrapper } = await mountSection();

    expect(wrapper.find("[data-test=mcp-key-owner-k-admin]").text()).toBe("owner");
    expect(wrapper.find("[data-test=mcp-key-owner-k-read]").exists()).toBe(false);
    expect(wrapper.find("[data-test=mcp-key-owner-k-old]").exists()).toBe(false);
  });

  describe("for the owner", () => {
    it("offers a new key, and revoking only the working keys made on the page", async () => {
      const { wrapper } = await mountSection();

      expect(wrapper.find("[data-test=mcp-new-key]").exists()).toBe(true);
      expect(wrapper.find("[data-test=mcp-revoke-k-admin]").exists()).toBe(true);
      expect(wrapper.find("[data-test=mcp-revoke-k-read]").exists()).toBe(true);
      expect(wrapper.find("[data-test=mcp-revoke-k-old]").exists()).toBe(false);
      expect(wrapper.get('[data-test="mcp-key-settings-read-1"]').find("button").exists()).toBe(false);
      expect(wrapper.find("[data-test=mcp-keys-not-owner]").exists()).toBe(false);
    });

    it("opens the new-key dialog and tells the tab when a key was made", async () => {
      const { wrapper } = await mountSection();

      await wrapper.get("[data-test=mcp-new-key]").trigger("click");
      await settle();
      expect(bodyFind("[data-test=mcp-new-key-dialog]")).not.toBeNull();

      await bodyFind("[data-test=mcp-key-label] input")!.setValue("Fresh key");
      await bodyFind("[data-test=mcp-key-create]")!.trigger("click");
      await settle();

      expect(wrapper.emitted("changed")).toHaveLength(1);
    });

    it("revokes a key after asking, then reads the list again", async () => {
      const { wrapper, http } = await mountSection();

      await wrapper.get("[data-test=mcp-revoke-k-read]").trigger("click");
      await settle();
      expect(bodyFind("[data-test=mcp-revoke-dialog]")!.text()).toContain("Assistant reader");
      await bodyFind("[data-test=mcp-revoke-confirm]")!.trigger("click");
      await settle();

      expect(http.delete).toHaveBeenCalledWith(`${KEYS_URL}/k-read`, "admin-key");
      expect(http.get).toHaveBeenCalledTimes(2);
      expect(wrapper.emitted("changed")).toHaveLength(1);
      expect(bodyFind("[data-test=mcp-revoke-dialog]")).toBeNull();
    });

    it("keeps the question open and says why when the server refuses", async () => {
      const http = fakeKeysHttp();
      http.delete.mockRejectedValueOnce(keysFailure(409, "alreadyRevoked"));
      const { wrapper } = await mountSection(http);

      await wrapper.get("[data-test=mcp-revoke-k-read]").trigger("click");
      await settle();
      await bodyFind("[data-test=mcp-revoke-confirm]")!.trigger("click");
      await settle();

      expect(bodyFind("[data-test=mcp-revoke-dialog] [role=alert]")!.text()).toBe("That key was already revoked.");
      expect(wrapper.find("[data-test=mcp-keys-error]").exists()).toBe(false);
      expect(wrapper.emitted("changed")).toBeUndefined();
    });

    it("cancels a revoke without asking the server", async () => {
      const { wrapper, http } = await mountSection();

      await wrapper.get("[data-test=mcp-revoke-k-read]").trigger("click");
      await settle();
      const cancel = [...document.body.querySelectorAll("[data-test=mcp-revoke-dialog] button")].find((button) => button.textContent?.trim() === "Cancel") as HTMLElement;
      cancel.click();
      await settle();

      expect(http.delete).not.toHaveBeenCalled();
      expect(bodyFind("[data-test=mcp-revoke-dialog]")).toBeNull();
    });
  });

  describe("for an admin who is not the owner", () => {
    it("shows the list but no new key and no revoke", async () => {
      const { wrapper } = await mountSection(asAdmin());

      expect(rowIds(wrapper)).toHaveLength(4);
      expect(wrapper.find("[data-test=mcp-new-key]").exists()).toBe(false);
      expect(wrapper.find("[data-test^=mcp-revoke-]").exists()).toBe(false);
      expect(wrapper.findAll("thead th")).toHaveLength(7);
    });

    it("says making keys is for the owner and offers the site admin key", async () => {
      const { wrapper } = await mountSection(asAdmin());

      expect(wrapper.get("[data-test=mcp-keys-not-owner]").text()).toContain("Making or revoking a key is for the owner");
      await wrapper.get("[data-test=mcp-keys-use-admin-key]").trigger("click");

      expect(wrapper.emitted("askKey")).toHaveLength(1);
    });

    it("says the server's ownerOnly when a revoke is refused anyway", async () => {
      // The owner's list, but the server says the request is not the owner's (the role was taken meanwhile).
      const http = fakeKeysHttp();
      http.delete.mockRejectedValueOnce(keysFailure(403, "ownerOnly"));
      const { wrapper, keys } = await mountSection(http);

      await wrapper.get("[data-test=mcp-revoke-k-read]").trigger("click");
      await settle();
      await bodyFind("[data-test=mcp-revoke-confirm]")!.trigger("click");
      await settle();

      expect(bodyFind("[data-test=mcp-revoke-dialog] [role=alert]")!.text()).toBe("Only the owner (with the site admin key) can make or revoke keys.");
      expect(keys.status.value).toBe("ready");
    });
  });

  it("says when keys cannot be made here, with the server's note", async () => {
    const { wrapper } = await mountSection(fakeKeysHttp(keyListAnswer({ available: false, note: "No database.", keys: [] })));

    expect(wrapper.get("[data-test=mcp-keys-unavailable]").text()).toContain("Keys cannot be made on this page yet.");
    expect(wrapper.get("[data-test=mcp-keys-unavailable]").text()).toContain("No database.");
    expect(wrapper.find("[data-test=mcp-new-key]").exists()).toBe(false);
    expect(wrapper.get("[data-test=mcp-keys-empty]").text()).toBe("No key yet.");
  });

  it("says when the list could not be read", async () => {
    const http = fakeKeysHttp();
    http.get.mockRejectedValueOnce(keysFailure(500));
    const { wrapper } = await mountSection(http);

    expect(wrapper.get("[data-test=mcp-keys-error]").text()).toBe("The keys could not be read or changed right now.");
    expect(wrapper.find("table").exists()).toBe(false);
  });

  it("says when the admin key was refused", async () => {
    const http = fakeKeysHttp();
    http.get.mockRejectedValueOnce(keysFailure(401));
    const { wrapper } = await mountSection(http);

    expect(wrapper.get("[data-test=mcp-keys-error]").text()).toBe("The admin key was refused.");
  });

  it("sorts by its headers", async () => {
    const { wrapper } = await mountSection();

    await sortBy(wrapper, "Label");
    expect(rowIds(wrapper)).toEqual(["mcp-key-page-Assistant reader", "mcp-key-page-Claude laptop", "mcp-key-page-Old key", "mcp-key-settings-read-1"]);
    await sortBy(wrapper, "Label");
    expect(rowIds(wrapper)).toEqual(["mcp-key-settings-read-1", "mcp-key-page-Old key", "mcp-key-page-Claude laptop", "mcp-key-page-Assistant reader"]);

    // Dates: the settings' key has none, so it is last both ways.
    await sortBy(wrapper, "Created");
    expect(rowIds(wrapper)).toEqual(["mcp-key-page-Old key", "mcp-key-page-Claude laptop", "mcp-key-page-Assistant reader", "mcp-key-settings-read-1"]);
    await sortBy(wrapper, "Created");
    expect(rowIds(wrapper)).toEqual(["mcp-key-page-Assistant reader", "mcp-key-page-Claude laptop", "mcp-key-page-Old key", "mcp-key-settings-read-1"]);
    await sortBy(wrapper, "Created");
    expect(rowIds(wrapper)).toEqual(["mcp-key-settings-read-1", "mcp-key-page-Assistant reader", "mcp-key-page-Claude laptop", "mcp-key-page-Old key"]);
  });

  it("speaks Portuguese", async () => {
    const { wrapper } = await mountSection(asAdmin(), "pt");

    expect(wrapper.text()).toContain("Chaves");
    expect(wrapper.get("[data-test=mcp-keys-not-owner]").text()).toContain("Você entrou como admin.");
  });
});
