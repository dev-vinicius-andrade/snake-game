import { describe, expect, it } from "vitest";
import type { StylesList } from "@/game/gameStyles";
import type { AppLocale } from "@/locales/locale";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import { stylesList, stylesListBody } from "@/test/stylesFixtures";
import RulesStylesMenu from "./RulesStylesMenu.vue";

/** The Styles menu of the Rules tab: the styles the manager read from GitHub, each to show or apply, reading again and exporting. */
async function openMenu(props: { list?: StylesList | null; busy?: boolean; error?: string | null } = {}, locale: AppLocale = "en") {
  const wrapper = mountAdmin(RulesStylesMenu, { props: { list: stylesList(), busy: false, error: null, ...props }, locale });
  await wrapper.get("[data-test=rules-styles]").trigger("click");
  await settle();
  return wrapper;
}

const row = (id: string) => bodyFind(`[data-style="${id}"]`)!;
const isDisabled = (selector: string) => {
  const element = bodyFind(selector)!;
  return element.attributes("disabled") !== undefined || element.classes().includes("v-list-item--disabled");
};

describe("RulesStylesMenu", () => {
  it("asks for the list when it opens", async () => {
    const wrapper = await openMenu();

    expect(wrapper.emitted("open")).toHaveLength(1);
    expect(bodyFind(".v-card:has([data-test=rules-styles-list]) > .v-progress-linear")).toBeNull();
  });

  it("lists each style by name with its description, and the one that cannot be applied with why", async () => {
    await openMenu();

    expect(bodyFindAll("[data-style]").map((item) => item.attributes("data-style"))).toEqual(["classic", "big-maps", "broken"]);
    expect(row("classic").text()).toContain("Classic");
    expect(row("classic").text()).toContain("As it comes.");
    expect(row("broken").text()).toContain("broken");
    expect(row("broken").text()).toContain("The file is not JSON.");
    expect(row("broken").find("[data-test=rules-style-invalid]").attributes("aria-label")).toBe("This style cannot be applied");
    expect(row("classic").find("[data-test=rules-style-invalid]").exists()).toBe(false);
    expect(bodyFind("[data-test=rules-styles-fetched]")?.text()).toContain("Read from GitHub");
  });

  it("names the styles in Portuguese, in English where a style has no Portuguese text", async () => {
    await openMenu({}, "pt");

    expect(bodyFind("[data-test=rules-styles]")?.text()).toBe("Estilos");
    expect(row("classic").text()).toContain("Clássico");
    expect(row("classic").text()).toContain("Como vem.");
    expect(row("big-maps").text()).toContain("Big maps");
    expect(row("big-maps").text()).toContain("Rooms twice as wide.");
  });

  it("offers no apply for a style that cannot be applied, but still shows it", async () => {
    await openMenu();

    expect(row("broken").get("[data-test=rules-style-apply]").attributes("disabled")).toBeDefined();
    expect(row("broken").get("[data-test=rules-style-show]").attributes("disabled")).toBeUndefined();
    expect(row("classic").get("[data-test=rules-style-apply]").attributes("disabled")).toBeUndefined();
  });

  it("asks to show or apply a style by its id", async () => {
    const wrapper = await openMenu();

    await row("big-maps").get("[data-test=rules-style-show]").trigger("click");
    await openMenuAgain(wrapper);
    await row("classic").get("[data-test=rules-style-apply]").trigger("click");

    expect(wrapper.emitted("show")).toEqual([["big-maps"]]);
    expect(wrapper.emitted("apply")).toEqual([["classic"]]);
  });

  it("asks to read the folder again, and to export the game as a style", async () => {
    const wrapper = await openMenu();

    await bodyFind("[data-test=rules-styles-refresh]")!.trigger("click");
    await openMenuAgain(wrapper);
    await bodyFind("[data-test=rules-styles-export]")!.trigger("click");

    expect(wrapper.emitted("refresh")).toHaveLength(1);
    expect(wrapper.emitted("export")).toHaveLength(1);
  });

  it("while busy, shows it and offers nothing to do", async () => {
    await openMenu({ busy: true });

    expect(bodyFind(".v-card:has([data-test=rules-styles-list]) > .v-progress-linear")).not.toBeNull();
    expect(row("classic").get("[data-test=rules-style-show]").attributes("disabled")).toBeDefined();
    expect(row("classic").get("[data-test=rules-style-apply]").attributes("disabled")).toBeDefined();
    expect(isDisabled("[data-test=rules-styles-refresh]")).toBe(true);
    expect(isDisabled("[data-test=rules-styles-export]")).toBe(true);
  });

  it("says when the list is stale, and when GitHub was never read", async () => {
    await openMenu({ list: stylesList({ ...stylesListBody, stale: true }) });
    expect(bodyFind("[data-test=rules-styles-stale]")?.text()).toBe("The styles could not be read again from GitHub; these are the ones read last.");
  });

  it("says GitHub could not be read at all when there is no list read before", async () => {
    await openMenu({ list: stylesList({ ...stylesListBody, stale: true, fetchedAt: null, styles: [] }) });

    expect(bodyFind("[data-test=rules-styles-stale]")?.text()).toBe("The styles could not be read from GitHub. Try again in a minute.");
    expect(bodyFind("[data-test=rules-styles-fetched]")).toBeNull();
  });

  it("says when the repository has no styles", async () => {
    await openMenu({ list: stylesList({ ...stylesListBody, styles: [] }) });

    expect(bodyFind("[data-test=rules-styles-empty]")?.text()).toBe("No styles in the repository yet.");
    expect(bodyFind("[data-test=rules-styles-stale]")).toBeNull();
  });

  it.each([
    ["unavailable", "The manager could not be reached"],
    ["invalidKey", "That key was not accepted"],
    ["unknownStyle", "That style is gone."],
  ])("says why the styles could not be read (%s)", async (error, text) => {
    await openMenu({ list: null, error });

    expect(bodyFind("[data-test=rules-styles-error]")?.text()).toBe(text);
  });
});

/** The menu closes on a click inside it; open it again for the next one. */
async function openMenuAgain(wrapper: Awaited<ReturnType<typeof openMenu>>) {
  await settle();
  if (!bodyFind("[data-style]")) {
    await wrapper.get("[data-test=rules-styles]").trigger("click");
    await settle();
  }
}
