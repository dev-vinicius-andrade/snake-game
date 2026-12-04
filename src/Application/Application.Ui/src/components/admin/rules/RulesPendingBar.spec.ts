import { describe, expect, it } from "vitest";
import { mountAdmin } from "@/test/mountAdmin";
import RulesPendingBar from "./RulesPendingBar.vue";

/** The bar at the bottom of the Rules tab while there are edits. */
const mountBar = (props: Partial<{ count: number; hasErrors: boolean; saving: boolean }> = {}) =>
  mountAdmin(RulesPendingBar, { props: { count: 2, hasErrors: false, saving: false, ...props } });

describe("RulesPendingBar", () => {
  it("says how many edits wait, one in the singular", () => {
    expect(mountBar().get("[data-test=rules-pending-count]").text()).toBe("2 changes");
    expect(mountBar({ count: 1 }).get("[data-test=rules-pending-count]").text()).toBe("1 change");
  });

  it.each([
    ["rules-save", "save"],
    ["rules-discard", "discard"],
  ])("%s asks to %s", async (test, event) => {
    const wrapper = mountBar();

    await wrapper.get(`[data-test=${test}]`).trigger("click");

    expect(wrapper.emitted(event)).toHaveLength(1);
  });

  it("offers no save while an edit has an error, and says to fix it", () => {
    const wrapper = mountBar({ hasErrors: true });

    expect(wrapper.get("[data-test=rules-save]").attributes("disabled")).toBeDefined();
    expect(wrapper.text()).toContain("Fix the errors before saving.");
  });

  it("offers no discard while saving", () => {
    const wrapper = mountBar({ saving: true });

    expect(wrapper.get("[data-test=rules-discard]").attributes("disabled")).toBeDefined();
    expect(wrapper.text()).not.toContain("Fix the errors");
  });
});
