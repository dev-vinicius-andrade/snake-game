import { describe, expect, it, vi } from "vitest";
import { filterIconGroups, iconGroups } from "@/game/iconPicker";
import type { AppLocale } from "@/locales/locale";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import IconPicker from "./IconPicker.vue";

/** Choosing an icon by name: typed in the field, or picked from the searchable grid of every icon that ships. */
async function mountPicker(props: Record<string, unknown> = {}, locale: AppLocale = "en") {
  const wrapper = mountAdmin(IconPicker, { props: { modelValue: "game-icons:money-stack", label: "Icon", ...props }, locale });
  await settle();
  return wrapper;
}

async function openGrid(wrapper: Awaited<ReturnType<typeof mountPicker>>) {
  await wrapper.get("[data-test=icon-picker-open]").trigger("click");
  await settle();
}

const search = async (text: string) => {
  await bodyFind("[data-test=icon-picker-search] input")!.setValue(text);
  await settle();
};
/** The dialog stays in the page once opened; open is whether its overlay is active. */
const gridOpen = () => bodyFind(".v-overlay--active [data-test=icon-picker-dialog]") !== null;
const shown = () => bodyFindAll("[data-test=icon-picker-dialog] button.cell").map((cell) => cell.attributes("aria-label"));
const total = iconGroups().reduce((sum, group) => sum + group.names.length, 0);

describe("IconPicker", () => {
  it("shows the name in a labelled field, with a button to browse", async () => {
    const wrapper = await mountPicker();

    expect(wrapper.get("label").text()).toBe("Icon");
    expect((wrapper.get("[data-test=icon-picker] input").element as HTMLInputElement).value).toBe("game-icons:money-stack");
    expect(wrapper.get("[data-test=icon-picker-open]").attributes("aria-label")).toBe("Pick an icon from the list");
  });

  it("sends up a name typed in, and an empty one when cleared", async () => {
    const wrapper = await mountPicker({ clearable: true });

    await wrapper.get("[data-test=icon-picker] input").setValue("mdi-trophy");
    await wrapper.get("[data-test=icon-picker] .v-field__clearable i").trigger("click");

    expect(wrapper.emitted("update:modelValue")).toEqual([["mdi-trophy"], [""]]);
  });

  it("shows a hint when given one", async () => {
    const wrapper = await mountPicker({ hint: "A Material Design name works too." });

    expect(wrapper.text()).toContain("A Material Design name works too.");
  });

  it("opens the grid of every icon, by set, with how many there are", async () => {
    const wrapper = await mountPicker();

    expect(gridOpen()).toBe(false);
    await openGrid(wrapper);

    expect(gridOpen()).toBe(true);
    expect(bodyFind("[data-test=icon-picker-dialog] .v-card-title")?.text()).toBe("Icons");
    expect(bodyFind("[data-test=icon-picker-dialog]")?.text()).toContain(`${total} icons`);
    expect(bodyFindAll("[data-test=icon-picker-dialog] .set-title").map((title) => title.text())).toEqual(["Game Icons", "Pixelarticons", "Phosphor"]);
    expect(bodyFind('[data-test="icon-game-icons:money-stack"]')!.classes()).toContain("chosen");
  });

  it("narrows the grid to what is searched for, and says when nothing matches", async () => {
    const wrapper = await mountPicker();
    await openGrid(wrapper);

    await search("money-stack");
    const expected = filterIconGroups(iconGroups(), "money-stack").flatMap((group) => group.names);
    expect(shown()).toEqual(expected);
    expect(bodyFind("[data-test=icon-picker-dialog]")?.text()).toContain(`${expected.length} icons`);

    await search("no-icon-is-called-this");
    expect(shown()).toEqual([]);
    expect(bodyFind("[data-test=icon-picker-dialog]")?.text()).toContain("No icon has that name.");
  });

  it("sends up the icon picked from the grid and closes it", async () => {
    const wrapper = await mountPicker();
    await openGrid(wrapper);
    await search("money-stack");

    await bodyFind('[data-test="icon-game-icons:money-stack"]')!.trigger("click");
    await settle();

    expect(wrapper.emitted("update:modelValue")).toEqual([["game-icons:money-stack"]]);
    expect(gridOpen()).toBe(false);
  });

  it("closes the grid with nothing picked", async () => {
    const wrapper = await mountPicker();
    await openGrid(wrapper);
    await search("money");

    await bodyFindAll("[data-test=icon-picker-dialog] button").find((button) => button.text() === "Close")!.trigger("click");
    await settle();

    expect(gridOpen()).toBe(false);
    expect(wrapper.emitted("update:modelValue")).toBeUndefined();
  });

  it("speaks Portuguese", async () => {
    const wrapper = await mountPicker({}, "pt");
    await openGrid(wrapper);

    expect(bodyFind("[data-test=icon-picker-dialog] .v-card-title")?.text()).toBe("Ícones");
    expect(bodyFind("[data-test=icon-picker-dialog]")?.text()).toContain(`${total} ícones`);
  });

  it("applies a passed class to the text field", async () => {
    const wrapper = await mountPicker({ class: "my-custom-class" });

    expect(wrapper.get("[data-test=icon-picker]").classes()).toContain("my-custom-class");
  });

  it("renders without a label and without warning", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    const wrapper = mountAdmin(IconPicker, { props: { modelValue: "game-icons:money-stack" } });
    await settle();

    expect(wrapper.find("[data-test=icon-picker]").exists()).toBe(true);
    expect(warn).not.toHaveBeenCalledWith(expect.stringContaining("Missing required prop"));
    warn.mockRestore();
  });

  it("renders an empty field without warning when the bound name is undefined", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    const wrapper = mountAdmin(IconPicker, { props: { modelValue: undefined, label: "Icon" } });
    await settle();

    expect((wrapper.get("[data-test=icon-picker] input").element as HTMLInputElement).value).toBe("");
    expect(warn).not.toHaveBeenCalledWith(expect.stringContaining("Missing required prop"));
    warn.mockRestore();
  });
});
