import { describe, expect, it } from "vitest";
import { parseKeyList } from "@/game/mcpKeys";
import { keyListAnswer } from "@/test/mcpFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import McpRevokeKeyDialog from "./McpRevokeKeyDialog.vue";

/** Asks before a key is revoked. */
const entry = parseKeyList(keyListAnswer())!.keys.find((key) => key.id === "k-admin")!;
const button = (text: string) => bodyFindAll("[data-test=mcp-revoke-dialog] button").find((found) => found.text() === text)!;

describe("McpRevokeKeyDialog", () => {
  it("is closed with no key", () => {
    mountAdmin(McpRevokeKeyDialog, { props: { entry: null, busy: false, error: "" } });

    expect(bodyFind("[data-test=mcp-revoke-dialog]")).toBeNull();
  });

  it("names the key and its start, and says it cannot be undone", async () => {
    mountAdmin(McpRevokeKeyDialog, { props: { entry, busy: false, error: "" } });
    await settle();

    const dialog = bodyFind("[data-test=mcp-revoke-dialog]")!;
    expect(dialog.text()).toContain("Revoke this key?");
    expect(dialog.text()).toContain("The key 'Claude laptop' stops working at once");
    expect(dialog.text()).toContain("This cannot be undone");
    expect(dialog.get("code").text()).toBe("snk_admin_AbCd…");
  });

  it("confirms or cancels", async () => {
    const wrapper = mountAdmin(McpRevokeKeyDialog, { props: { entry, busy: false, error: "" } });
    await settle();

    await bodyFind("[data-test=mcp-revoke-confirm]")!.trigger("click");
    await button("Cancel").trigger("click");

    expect(wrapper.emitted("confirm")).toHaveLength(1);
    expect(wrapper.emitted("cancel")).toHaveLength(1);
  });

  it("shows the error it is given", async () => {
    mountAdmin(McpRevokeKeyDialog, { props: { entry, busy: false, error: "That key was already revoked." } });
    await settle();

    expect(bodyFind("[data-test=mcp-revoke-dialog] [role=alert]")!.text()).toBe("That key was already revoked.");
  });

  it("speaks Portuguese", async () => {
    mountAdmin(McpRevokeKeyDialog, { props: { entry, busy: false, error: "" }, locale: "pt" });
    await settle();

    expect(bodyFind("[data-test=mcp-revoke-dialog]")!.text()).toContain("Revogar esta chave?");
  });
});
