import { defineComponent, h, ref } from "vue";
import { describe, expect, it } from "vitest";
import { nextSort, sortRows, type SortColumn, type SortState } from "@/composables/useSortableTable";
import { RULE_STATUSES, listRows, ruleFrom, type RuleListRow, type RuleMechanic } from "@/game/ruleMechanics";
import { mechanicRules } from "@/test/mechanicsFixtures";
import { bodyFind, mountAdmin, settle } from "@/test/mountAdmin";
import { effectLabel, triggerLabel } from "./labels";
import MechanicList from "./MechanicList.vue";

/** The list of the Mechanics tab, a table whose every column sorts with SortableHeader. */
const rows = listRows(
  mechanicRules.map((raw) => ruleFrom(raw) as RuleMechanic),
  "en",
  effectLabel
);

const columns: SortColumn<RuleListRow>[] = [
  { key: "label", type: "text" },
  { key: "trigger", type: "text", value: (row) => triggerLabel(row.trigger) },
  { key: "status", type: "number", value: (row) => RULE_STATUSES.indexOf(row.status) },
  { key: "effects", type: "text" },
];

/** A thin parent that owns the sort state MechanicList now expects, so the list's sorting specs still work. */
const SortedMechanicList = defineComponent({
  components: { MechanicList },
  setup() {
    const state = ref<SortState | null>(null);
    const sorted = () => {
      const current = state.value;
      const column = current ? columns.find((entry) => entry.key === current.key) : undefined;
      return current && column ? sortRows(rows, column, current.direction, "en") : [...rows];
    };
    return { state, sorted, columns };
  },
  render() {
    return h(MechanicList, {
      rows: this.sorted(),
      selectedId: null,
      sortKey: this.state?.key ?? null,
      sortDirection: this.state?.direction ?? null,
      onToggleSort: (key: string) => {
        this.state = nextSort(this.state, key);
      },
      onSelect: (id: string) => this.$emit("select", id),
      onStatus: (id: string, status: string) => this.$emit("status", id, status),
    });
  },
});

const mountList = (selectedId: string | null = null) =>
  selectedId
    ? mountAdmin(MechanicList, { props: { rows, selectedId, sortKey: null, sortDirection: null } })
    : mountAdmin(SortedMechanicList, {});
type List = ReturnType<typeof mountList>;

const ids = (wrapper: List) => wrapper.findAll("tbody tr").map((row) => row.attributes("data-test")?.replace("mechanic-row-", ""));
const header = (wrapper: List, label: string) => wrapper.findAll("thead th").find((cell) => cell.text().startsWith(label))!;

describe("MechanicList", () => {
  it("shows a row per rule: its name (and id under it when they differ), trigger, status and effects", () => {
    const wrapper = mountList();

    expect(ids(wrapper)).toEqual(["double-food", "tick-bonus", "boost-tax"]);
    const [first, second] = wrapper.findAll("tbody tr");
    const cells = first.findAll("td").map((cell) => cell.text());
    expect(cells[0]).toBe("Double fooddouble-food");
    expect(cells[1]).toBe("Eats food");
    expect(first.get("[data-test=mechanic-status]").attributes("data-status")).toBe("Live");
    expect(cells[3]).toBe("Give mass");
    expect(second.findAll("td")[0].text()).toBe("tick-bonus");
    expect(second.get("[data-test=mechanic-effects]").text()).toBe("Give coins, Power-up");
  });

  it("shows no row for no rules", () => {
    const wrapper = mountAdmin(MechanicList, { props: { rows: [], selectedId: null } });

    expect(wrapper.findAll("tbody tr")).toHaveLength(0);
    expect(wrapper.findAll("thead th")).toHaveLength(4);
  });

  it("marks the selected rule", () => {
    const wrapper = mountList("tick-bonus");

    const selected = wrapper.findAll("tbody tr").filter((row) => row.attributes("aria-selected") === "true");
    expect(selected.map((row) => row.attributes("data-test"))).toEqual(["mechanic-row-tick-bonus"]);
    expect(selected[0].classes()).toContain("selected");
  });

  it("picks a rule by click or by Enter", async () => {
    const wrapper = mountList();

    await wrapper.get("[data-test=mechanic-row-boost-tax]").trigger("click");
    await wrapper.get("[data-test=mechanic-row-double-food]").trigger("keyup", { key: "Enter" });

    expect(wrapper.emitted("select")).toEqual([["boost-tax"], ["double-food"]]);
  });

  it("changes a rule's status from its menu without picking the rule", async () => {
    const wrapper = mountList();

    await wrapper.get("[data-test=mechanic-row-boost-tax] [data-test=mechanic-status]").trigger("click");
    await settle();
    await bodyFind("[data-test=mechanic-status-Trial]")!.trigger("click");

    expect(wrapper.emitted("status")).toEqual([["boost-tax", "Trial"]]);
    expect(wrapper.emitted("select")).toBeUndefined();
  });

  it("sends no change when the status picked is the one it has", async () => {
    const wrapper = mountList();

    await wrapper.get("[data-test=mechanic-row-boost-tax] [data-test=mechanic-status]").trigger("click");
    await settle();
    await bodyFind("[data-test=mechanic-status-Off]")!.trigger("click");

    expect(wrapper.emitted("status")).toBeUndefined();
  });
});

describe("MechanicList sorting", () => {
  it("sorts by name ascending, then descending, then puts the list's own order back, saying so in aria-sort", async () => {
    const wrapper = mountList();
    const name = () => header(wrapper, "Mechanic");
    expect(name().attributes("aria-sort")).toBe("none");

    await name().get("button").trigger("click");
    expect(ids(wrapper)).toEqual(["boost-tax", "double-food", "tick-bonus"]);
    expect(name().attributes("aria-sort")).toBe("ascending");
    expect(name().get(".sort-indicator").text()).toBe("▲");

    await name().get("button").trigger("click");
    expect(ids(wrapper)).toEqual(["tick-bonus", "double-food", "boost-tax"]);
    expect(name().attributes("aria-sort")).toBe("descending");
    expect(name().get(".sort-indicator").text()).toBe("▼");

    await name().get("button").trigger("click");
    expect(ids(wrapper)).toEqual(["double-food", "tick-bonus", "boost-tax"]);
    expect(name().attributes("aria-sort")).toBe("none");
  });

  it("sorts the status in the menu's order, Off, Trial, Live, and marks only the column sorted", async () => {
    const wrapper = mountList();

    await header(wrapper, "Status").get("button").trigger("click");

    expect(ids(wrapper)).toEqual(["boost-tax", "tick-bonus", "double-food"]);
    expect(header(wrapper, "Status").attributes("aria-sort")).toBe("ascending");
    expect(header(wrapper, "Mechanic").attributes("aria-sort")).toBe("none");
  });

  it("sorts the trigger by the text it shows", async () => {
    const wrapper = mountList();

    await header(wrapper, "Trigger").get("button").trigger("click");
    await header(wrapper, "Trigger").get("button").trigger("click");

    // Every few seconds, Eats food, Boosts: descending by the text, not by the names Tick, Eat, Boost.
    expect(ids(wrapper)).toEqual(["tick-bonus", "double-food", "boost-tax"]);
  });
});
