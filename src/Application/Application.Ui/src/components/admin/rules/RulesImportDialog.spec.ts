import { describe, expect, it } from "vitest";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import { exportFile, failure, fakeTransfer, fakeTransferHttp } from "@/test/rulesFixtures";
import RulesImportDialog from "./RulesImportDialog.vue";

/** Importing a file exported from the Rules tab: pick it, see what changes, import it as one change. */
const labelOf = (key: string) => ({ "coins.daily": "Daily coins" }[key] ?? key);

async function openDialog(open = true, setup = fakeTransfer()) {
  const wrapper = mountAdmin(RulesImportDialog, { props: { open, transfer: setup.transfer, labelOf } });
  await settle();
  return { wrapper, ...setup };
}

/** Picks a file in the dialog's file field, as the browser's file picker does. */
async function pick(text: string) {
  const input = bodyFind("[data-test=rules-import-file] input[type=file]")!;
  Object.defineProperty(input.element, "files", { value: [new File([text], "game-settings.json", { type: "application/json" })], configurable: true });
  await input.trigger("change");
  await settle();
}

const confirmButton = () => bodyFind("[data-test=rules-import-confirm]")!;
const isDisabled = () => confirmButton().attributes("disabled") !== undefined;

describe("RulesImportDialog", () => {
  it("shows nothing while closed", async () => {
    await openDialog(false);

    expect(bodyFind("[data-test=rules-import-dialog]")).toBeNull();
  });

  it("offers no import before a file is picked", async () => {
    await openDialog();

    expect(bodyFind("[data-test=rules-import-dialog]")?.text()).toContain("Import settings");
    expect(isDisabled()).toBe(true);
  });

  it("shows what the file would change, then imports it on the revision the page has", async () => {
    const { wrapper, http, settings } = await openDialog();

    await pick(exportFile({ "coins.daily": 30, "gone.key": 2 }));

    expect(bodyFind("[data-test=rules-plan-changes]")?.text()).toContain("Daily coins");
    expect(bodyFind("[data-test=rules-plan-skipped]")?.text()).toContain("gone.key");
    expect(isDisabled()).toBe(false);

    await confirmButton().trigger("click");
    await settle();

    expect(http.importSettings).toHaveBeenCalledWith(
      "http://manager.test/admin/gameplay/import",
      "admin-key",
      expect.objectContaining({ values: { "coins.daily": 30, "gone.key": 2 }, expectedRevision: 7 })
    );
    expect(settings.accept).toHaveBeenCalled();
    expect(wrapper.emitted("done")).toEqual([["admin.rules.transfer.imported"]]);
  });

  it.each([
    ["is not JSON", "{ nope", "This file is not JSON."],
    ["is no export", JSON.stringify({ hello: 1 }), "This file is not an export of the game settings."],
    ["is of another version", JSON.stringify({ format: "snake-game-settings", version: 99, values: {} }), "This export is of another version and cannot be read here."],
  ])("says when the file %s, and offers no import", async (_, text, message) => {
    const { http } = await openDialog();

    await pick(text);

    expect(bodyFind("[data-test=rules-import-read-error]")?.text()).toBe(message);
    expect(http.check).not.toHaveBeenCalled();
    expect(isDisabled()).toBe(true);
  });

  it("shows the server's reasons when it refuses the import", async () => {
    const http = fakeTransferHttp();
    http.importSettings.mockRejectedValueOnce(failure(400, { errors: [{ key: "coins.daily", message: "Too many." }] }));
    const { wrapper } = await openDialog(true, fakeTransfer(http));
    await pick(exportFile({ "coins.daily": 30 }));

    await confirmButton().trigger("click");
    await settle();

    const alert = bodyFind("[data-test=rules-transfer-error]")!;
    expect(alert.text()).toContain("The server refused it:");
    expect(alert.text()).toContain("coins.daily: Too many.");
    expect(wrapper.emitted("done")).toBeUndefined();
  });

  it("asks to close on cancel", async () => {
    const { wrapper } = await openDialog();

    await bodyFindAll("[data-test=rules-import-dialog] button").find((button) => button.text() === "Cancel")!.trigger("click");

    expect(wrapper.emitted("close")).toHaveLength(1);
  });
});
