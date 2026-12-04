import { describe, expect, it } from "vitest";
import { defineComponent, h } from "vue";
import type { SortDirection } from "@/composables/useSortableTable";
import { mountAdmin } from "@/test/mountAdmin";
import SortableHeader from "./SortableHeader.vue";

/** The header sits in a table row, as the tables of the admin page put it. */
const inTable = (props: { label: string; active: boolean; direction: SortDirection | null }) =>
  defineComponent({
    emits: ["toggle"],
    setup: (_, { emit }) => () => h("table", [h("thead", [h("tr", [h(SortableHeader, { ...props, onToggle: () => emit("toggle") })])])]),
  });

describe("SortableHeader", () => {
  it("shows its label in a button named for sorting by it", () => {
    const wrapper = mountAdmin(inTable({ label: "Name", active: false, direction: null }));

    const button = wrapper.get("th button");
    expect(button.text()).toContain("Name");
    expect(button.attributes("aria-label")).toBe("Sort by Name");
  });

  it.each([
    [false, null, "none", "↕", true],
    [true, "asc", "ascending", "▲", false],
    [true, "desc", "descending", "▼", false],
    [false, "asc", "none", "↕", true],
  ] as const)("active %s, direction %s: aria-sort %s and the arrow %s", (active, direction, ariaSort, arrow, idle) => {
    const wrapper = mountAdmin(inTable({ label: "Name", active, direction }));

    expect(wrapper.get("th").attributes("aria-sort")).toBe(ariaSort);
    const indicator = wrapper.get(".sort-indicator");
    expect(indicator.text()).toBe(arrow);
    expect(indicator.classes("idle")).toBe(idle);
    expect(indicator.attributes("aria-hidden")).toBe("true");
  });

  it("asks for the next sort when clicked", async () => {
    const wrapper = mountAdmin(inTable({ label: "Name", active: false, direction: null }));

    await wrapper.get("th button").trigger("click");

    expect(wrapper.emitted("toggle")).toHaveLength(1);
  });
});
