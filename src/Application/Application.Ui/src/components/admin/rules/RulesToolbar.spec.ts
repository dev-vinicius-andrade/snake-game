import { describe, expect, it } from "vitest";
import type { PresetSummary } from "@/game/rulesTransfer";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import RulesToolbar from "./RulesToolbar.vue";

/** The top of the Rules tab: search, the two switches, and the Presets menu, export and import. */
const presets: PresetSummary[] = [
  { name: "Calm", createdBy: "Ana#0001", createdAt: "2026-11-20T10:00:00Z", settings: 12 },
  { name: "Chaos", createdBy: "Bia#0002", createdAt: "2026-11-21T10:00:00Z", settings: 3 },
];

function mountToolbar(props: Partial<{ presets: PresetSummary[]; presetsStored: boolean; presetsNote: string | null; busy: boolean }> = {}) {
  return mountAdmin(RulesToolbar, {
    props: { query: "", advanced: false, changedOnly: false, presets, presetsStored: true, presetsNote: null, busy: false, ...props },
  });
}

async function openPresets(wrapper: ReturnType<typeof mountToolbar>) {
  await wrapper.get("[data-test=rules-presets]").trigger("click");
  await settle();
}

describe("RulesToolbar", () => {
  it("asks to search for what is typed", async () => {
    const wrapper = mountToolbar();

    await wrapper.get("[data-test=rules-search] input").setValue("coins");

    expect(wrapper.emitted("update:query")).toEqual([["coins"]]);
  });

  it.each([
    ["rules-advanced", "update:advanced"],
    ["rules-changed-only", "update:changedOnly"],
  ])("switches %s on", async (test, event) => {
    const wrapper = mountToolbar();
    const input = wrapper.get(`[data-test=${test}] input`);

    (input.element as HTMLInputElement).checked = true;
    await input.trigger("input");

    expect(wrapper.emitted(event)).toEqual([[true]]);
  });

  it.each([
    ["rules-export", "export"],
    ["rules-import", "import"],
  ])("%s asks to %s", async (test, event) => {
    const wrapper = mountToolbar();

    await wrapper.get(`[data-test=${test}]`).trigger("click");

    expect(wrapper.emitted(event)).toHaveLength(1);
  });

  it("offers no export or import while a transfer is on its way", () => {
    const wrapper = mountToolbar({ busy: true });

    expect(wrapper.get("[data-test=rules-export]").attributes("disabled")).toBeDefined();
    expect(wrapper.get("[data-test=rules-import]").attributes("disabled")).toBeDefined();
  });
});

describe("RulesToolbar presets menu", () => {
  it("asks for the presets when opened and lists each with who saved it and how many settings it holds", async () => {
    const wrapper = mountToolbar();

    await openPresets(wrapper);

    expect(wrapper.emitted("presets-open")).toHaveLength(1);
    const rows = bodyFindAll("[data-preset]");
    expect(rows.map((row) => row.attributes("data-preset"))).toEqual(["Calm", "Chaos"]);
    expect(rows[0].text()).toContain("Ana#0001");
    expect(rows[0].text()).toContain("12 settings");
  });

  it.each([
    ["rules-preset-apply", "preset-apply"],
    ["rules-preset-delete", "preset-delete"],
  ])("%s asks for it with the preset's name", async (test, event) => {
    const wrapper = mountToolbar();
    await openPresets(wrapper);

    await bodyFindAll(`[data-test=${test}]`)[1].trigger("click");

    expect(wrapper.emitted(event)).toEqual([["Chaos"]]);
  });

  it("asks to save the current settings as a preset", async () => {
    const wrapper = mountToolbar();
    await openPresets(wrapper);

    await bodyFind("[data-test=rules-preset-save]")!.trigger("click");

    expect(wrapper.emitted("preset-save")).toHaveLength(1);
  });

  it("says when there are no presets yet", async () => {
    const wrapper = mountToolbar({ presets: [] });
    await openPresets(wrapper);

    expect(bodyFind("[data-test=rules-presets-empty]")?.text()).toContain("No presets yet.");
  });

  it("says when the server keeps no presets, with its reason, and offers no save", async () => {
    const wrapper = mountToolbar({ presets: [], presetsStored: false, presetsNote: "No database." });
    await openPresets(wrapper);

    expect(bodyFind("[data-test=rules-presets-not-kept]")?.text()).toContain("No database.");
    expect(bodyFind("[data-test=rules-presets-empty]")).toBeNull();
    expect(bodyFind("[data-test=rules-preset-save]")?.classes()).toContain("v-list-item--disabled");
  });

  it("gives its own reason when the server gives none", async () => {
    const wrapper = mountToolbar({ presets: [], presetsStored: false });
    await openPresets(wrapper);

    expect(bodyFind("[data-test=rules-presets-not-kept]")?.text()).toContain("Presets are not kept on this server.");
  });

  it("offers no apply or delete while a transfer is on its way", async () => {
    const wrapper = mountToolbar({ busy: true });
    await openPresets(wrapper);

    expect(bodyFindAll("[data-test=rules-preset-apply]").every((button) => button.attributes("disabled") !== undefined)).toBe(true);
    expect(bodyFindAll("[data-test=rules-preset-delete]").every((button) => button.attributes("disabled") !== undefined)).toBe(true);
  });
});
