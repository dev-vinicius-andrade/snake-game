import { describe, expect, it } from "vitest";
import type { PresetAction } from "@/game/rulesTransfer";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import { failure, fakeTransfer, fakeTransferHttp } from "@/test/rulesFixtures";
import RulesPresetDialog from "./RulesPresetDialog.vue";

/** Applying a preset after showing what changes, deleting one, and saving the current settings as one. */
const labelOf = (key: string) => ({ "coins.daily": "Daily coins" }[key] ?? key);

async function openDialog(action: PresetAction | null, setup = fakeTransfer()) {
  const wrapper = mountAdmin(RulesPresetDialog, { props: { action, transfer: setup.transfer, labelOf } });
  await settle();
  return { wrapper, ...setup };
}

const dialog = () => bodyFind("[data-test=rules-preset-dialog]");
const confirmButton = () => bodyFind("[data-test=rules-preset-confirm]")!;
const isDisabled = (button: ReturnType<typeof confirmButton>) => button.attributes("disabled") !== undefined;

describe("RulesPresetDialog", () => {
  it("shows nothing without an action", async () => {
    await openDialog(null);

    expect(dialog()).toBeNull();
  });

  it("asks to close on cancel", async () => {
    const { wrapper } = await openDialog({ kind: "delete", name: "Calm" });

    const cancel = bodyFindAll("[data-test=rules-preset-dialog] button").find((button) => button.text() === "Cancel")!;
    await cancel.trigger("click");

    expect(wrapper.emitted("close")).toHaveLength(1);
  });
});

describe("RulesPresetDialog applying a preset", () => {
  it("shows what would change, and what the preset holds that is no setting here", async () => {
    const { http } = await openDialog({ kind: "apply", name: "Calm" });

    expect(dialog()?.text()).toContain("Apply preset Calm?");
    expect(http.preset).toHaveBeenCalledWith("http://manager.test/admin/gameplay/presets/Calm", "admin-key");
    const change = bodyFind("[data-test=rules-plan-changes] tr")!;
    expect(change.text()).toContain("Daily coins");
    expect(change.text()).toContain("20");
    expect(change.text()).toContain("30");
    expect(bodyFind("[data-test=rules-plan-skipped]")?.text()).toContain("no.such.key");
    expect(isDisabled(confirmButton())).toBe(false);
  });

  it("applies it and says it is done", async () => {
    const { wrapper, http, settings } = await openDialog({ kind: "apply", name: "Calm" });

    await confirmButton().trigger("click");
    await settle();

    expect(http.applyPreset).toHaveBeenCalledWith("http://manager.test/admin/gameplay/presets/Calm/apply", "admin-key", { expectedRevision: 7 });
    expect(settings.accept).toHaveBeenCalled();
    expect(wrapper.emitted("done")).toEqual([["admin.rules.transfer.applied"]]);
  });

  it("offers no apply when nothing would change", async () => {
    await openDialog({ kind: "apply", name: "Calm" }, fakeTransfer(fakeTransferHttp({ presetValues: { "coins.daily": 20 } })));

    expect(bodyFind("[data-test=rules-plan-none]")?.text()).toBe("Nothing changes: the values are the ones in force.");
    expect(isDisabled(confirmButton())).toBe(true);
  });

  it("offers no apply when the server refuses a value, and says why", async () => {
    const http = fakeTransferHttp({ check: { errors: [{ key: "coins.daily", message: "Too many." }] } });
    await openDialog({ kind: "apply", name: "Calm" }, fakeTransfer(http));

    expect(bodyFind("[data-test=rules-plan-errors]")?.text()).toContain("Daily coins: Too many.");
    expect(isDisabled(confirmButton())).toBe(true);
  });

  it("says when someone else saved first, and stays open", async () => {
    const http = fakeTransferHttp();
    http.applyPreset.mockRejectedValueOnce(failure(409, { error: "revisionChanged" }));
    const { wrapper, settings } = await openDialog({ kind: "apply", name: "Calm" }, fakeTransfer(http));

    await confirmButton().trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-transfer-error]")?.text()).toContain("Someone else saved first.");
    expect(settings.poll).toHaveBeenCalled();
    expect(wrapper.emitted("done")).toBeUndefined();
  });
});

describe("RulesPresetDialog deleting a preset", () => {
  it("asks first, then deletes it and says it is done", async () => {
    const { wrapper, http } = await openDialog({ kind: "delete", name: "Calm" });

    expect(dialog()?.text()).toContain("Delete preset Calm?");
    expect(confirmButton().text()).toBe("Delete");
    await confirmButton().trigger("click");
    await settle();

    expect(http.deletePreset).toHaveBeenCalledWith("http://manager.test/admin/gameplay/presets/Calm", "admin-key");
    expect(wrapper.emitted("done")).toEqual([["admin.rules.transfer.presetDeleted"]]);
  });

  it("says when the preset is gone", async () => {
    const http = fakeTransferHttp();
    http.deletePreset.mockRejectedValueOnce(failure(404));
    const { wrapper } = await openDialog({ kind: "delete", name: "Calm" }, fakeTransfer(http));

    await confirmButton().trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-transfer-error]")?.text()).toContain("That preset is gone.");
    expect(wrapper.emitted("done")).toBeUndefined();
  });
});

describe("RulesPresetDialog saving a preset", () => {
  it("needs a name, then saves the current settings under it", async () => {
    const { wrapper, http } = await openDialog({ kind: "save" });
    expect(isDisabled(confirmButton())).toBe(true);

    await bodyFind("[data-test=rules-preset-name] input")!.setValue("  Weekend ");
    await confirmButton().trigger("click");
    await settle();

    expect(http.savePreset).toHaveBeenCalledWith("http://manager.test/admin/gameplay/presets", "admin-key", { name: "Weekend", replace: false });
    expect(wrapper.emitted("done")).toEqual([["admin.rules.transfer.presetSaved"]]);
  });

  it("asks before replacing a preset of that name, then replaces it", async () => {
    const http = fakeTransferHttp();
    http.savePreset.mockRejectedValueOnce(failure(409));
    const { wrapper } = await openDialog({ kind: "save" }, fakeTransfer(http));
    await bodyFind("[data-test=rules-preset-name] input")!.setValue("Calm");

    await confirmButton().trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-preset-replace]")?.text()).toContain("There is a preset named Calm already.");
    expect(confirmButton().text()).toBe("Replace");
    expect(wrapper.emitted("done")).toBeUndefined();

    await confirmButton().trigger("click");
    await settle();

    expect(http.savePreset).toHaveBeenLastCalledWith("http://manager.test/admin/gameplay/presets", "admin-key", { name: "Calm", replace: true });
    expect(wrapper.emitted("done")).toEqual([["admin.rules.transfer.presetSaved"]]);
  });

  it("drops the question of replacing when the name changes", async () => {
    const http = fakeTransferHttp();
    http.savePreset.mockRejectedValueOnce(failure(409));
    await openDialog({ kind: "save" }, fakeTransfer(http));
    const name = bodyFind("[data-test=rules-preset-name] input")!;
    await name.setValue("Calm");
    await confirmButton().trigger("click");
    await settle();

    await name.setValue("Calm 2");

    expect(bodyFind("[data-test=rules-preset-replace]")).toBeNull();
    expect(confirmButton().text()).toBe("Save");
  });
});
