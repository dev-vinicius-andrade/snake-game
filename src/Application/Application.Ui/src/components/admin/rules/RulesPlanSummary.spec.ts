import { describe, expect, it } from "vitest";
import type { TransferPlan } from "@/game/rulesTransfer";
import { mountAdmin } from "@/test/mountAdmin";
import RulesPlanSummary from "./RulesPlanSummary.vue";
import RulesTransferAlert from "./RulesTransferAlert.vue";

/** What a preset apply or an import would do: each change from and to, the keys left out, and what the server refuses. */
const labelOf = (key: string) => ({ "coins.daily": "Daily coins", "movement.turnRate": "Turn rate" }[key] ?? key);
const plan = (part: Partial<TransferPlan>): TransferPlan => ({ changes: [], skipped: [], errors: [], ...part });
const mountPlan = (part: Partial<TransferPlan>) => mountAdmin(RulesPlanSummary, { props: { plan: plan(part), labelOf } });

describe("RulesPlanSummary", () => {
  it("lists each setting that changes by its label, from and to", () => {
    const wrapper = mountPlan({
      changes: [
        { key: "coins.daily", from: 20, to: 30 },
        { key: "movement.turnRate", from: undefined, to: { slow: true } },
      ],
    });

    expect(wrapper.text()).toContain("2 settings change:");
    const rows = wrapper.findAll("[data-test=rules-plan-changes] tr").map((row) => row.findAll("td").map((cell) => cell.text()));
    expect(rows).toEqual([
      ["Daily coins", "20", "→", "30"],
      ["Turn rate", "—", "→", '{"slow":true}'],
    ]);
  });

  it("says one setting changes in the singular", () => {
    expect(mountPlan({ changes: [{ key: "coins.daily", from: 20, to: 30 }] }).text()).toContain("1 setting changes:");
  });

  it("says when nothing changes", () => {
    const wrapper = mountPlan({});

    expect(wrapper.get("[data-test=rules-plan-none]").text()).toBe("Nothing changes: the values are the ones in force.");
    expect(wrapper.find("[data-test=rules-plan-changes]").exists()).toBe(false);
  });

  it("lists the keys left out", () => {
    expect(mountPlan({ skipped: ["old.one", "old.two"] }).get("[data-test=rules-plan-skipped]").text()).toBe("Left out, no such setting here: old.one, old.two");
  });

  it("lists what the server refuses, by label, and a reason with no key as it is", () => {
    const wrapper = mountPlan({
      errors: [
        { key: "coins.daily", message: "Too many." },
        { key: "", message: "Revision is old." },
      ],
    });

    const items = wrapper.findAll("[data-test=rules-plan-errors] li").map((item) => item.text());
    expect(items).toEqual(["Daily coins: Too many.", "Revision is old."]);
  });

  it("shows neither the errors nor the keys left out when there are none", () => {
    const wrapper = mountPlan({ changes: [{ key: "coins.daily", from: 20, to: 30 }] });

    expect(wrapper.find("[data-test=rules-plan-errors]").exists()).toBe(false);
    expect(wrapper.find("[data-test=rules-plan-skipped]").exists()).toBe(false);
  });
});

describe("RulesTransferAlert", () => {
  it("shows nothing without an error", () => {
    expect(mountAdmin(RulesTransferAlert, { props: { error: null, messages: [] } }).find("[data-test=rules-transfer-error]").exists()).toBe(false);
  });

  it.each([
    ["invalidKey", "That key was not accepted"],
    ["presetsNotKept", "Presets are not kept on this server."],
    ["somethingElse", "The manager could not be reached"],
  ])("says why a transfer failed (%s)", (error, text) => {
    const wrapper = mountAdmin(RulesTransferAlert, { props: { error, messages: [] } });

    expect(wrapper.get("[data-test=rules-transfer-error]").text()).toBe(text);
  });

  it("lists the server's reasons", () => {
    const wrapper = mountAdmin(RulesTransferAlert, { props: { error: "invalid", messages: ["coins.daily: Too many.", "Name is taken."] } });

    expect(wrapper.findAll("li").map((item) => item.text())).toEqual(["coins.daily: Too many.", "Name is taken."]);
  });
});
