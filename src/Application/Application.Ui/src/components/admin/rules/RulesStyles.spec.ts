import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { fakeAxios, httpFailure } from "@/test/fakeAxios";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import { transferSettings } from "@/test/rulesFixtures";
import { classicView, stylesListBody } from "@/test/stylesFixtures";
import RulesStyles from "./RulesStyles.vue";

/**
 * The game styles of the Rules tab as a whole: the menu and the dialog on one `useGameStyles`, which the component creates with no options, so the manager is
 * faked at axios (src/test/fakeAxios.ts).
 */
vi.mock("axios", () => import("@/test/fakeAxios").then((module) => module.axiosModule));

const STYLES = "/admin/gameplay/styles";
const ADMIN_HEADERS = { "X-Admin-Key": "admin-key" };

beforeEach(() => {
  fakeAxios.reset();
  fakeAxios.on("GET", STYLES, () => stylesListBody);
  fakeAxios.on("POST", `${STYLES}/refresh`, () => ({ ...stylesListBody, styles: stylesListBody.styles.slice(0, 1) }));
  fakeAxios.on("GET", `${STYLES}/classic`, () => classicView());
  fakeAxios.on("POST", `${STYLES}/classic/apply`, () => ({ revision: 8, values: { "coins.daily": 30 }, defaults: {} }));
  fakeAxios.on("GET", `${STYLES}/export`, () => '{"id":"weekend"}');
});

afterEach(() => {
  vi.restoreAllMocks();
});

async function mountStyles() {
  const settings = transferSettings();
  const wrapper = mountAdmin(RulesStyles, { props: { settings, labelOf: (key: string) => key } });
  await settle();
  return { wrapper, settings };
}

async function openMenu(wrapper: Awaited<ReturnType<typeof mountStyles>>["wrapper"]) {
  await wrapper.get("[data-test=rules-styles]").trigger("click");
  await settle();
}

const dialogTitle = () => bodyFind("[data-test=rules-style-dialog] .v-card-title")?.text();

describe("RulesStyles", () => {
  it("reads the styles with the admin credential when the menu opens", async () => {
    const { wrapper } = await mountStyles();
    expect(fakeAxios.callsTo("GET", STYLES)).toHaveLength(0);

    await openMenu(wrapper);

    expect(fakeAxios.callsTo("GET", STYLES)[0].headers).toEqual(ADMIN_HEADERS);
    expect(bodyFindAll("[data-style]").map((item) => item.attributes("data-style"))).toEqual(["classic", "big-maps", "broken"]);
  });

  it("reads the folder on GitHub again on refresh", async () => {
    const { wrapper } = await mountStyles();
    await openMenu(wrapper);

    await bodyFind("[data-test=rules-styles-refresh]")!.trigger("click");
    await settle();

    expect(fakeAxios.callsTo("POST", `${STYLES}/refresh`)).toHaveLength(1);
    expect(bodyFindAll("[data-style]").map((item) => item.attributes("data-style"))).toEqual(["classic"]);
  });

  it("shows a style's changes in the dialog, then applies it and says it is done", async () => {
    const { wrapper, settings } = await mountStyles();
    await openMenu(wrapper);

    await bodyFind('[data-style="classic"] [data-test=rules-style-apply]')!.trigger("click");
    await settle();

    expect(dialogTitle()).toBe("Apply style Classic?");
    expect(fakeAxios.callsTo("GET", `${STYLES}/classic`)).toHaveLength(1);

    await bodyFind("[data-test=rules-style-confirm]")!.trigger("click");
    await settle();

    expect(fakeAxios.callsTo("POST", `${STYLES}/classic/apply`)[0].body).toEqual({ expectedRevision: 7, sha: "s1" });
    expect(settings.accept).toHaveBeenCalledWith(expect.objectContaining({ revision: 8 }));
    expect(wrapper.emitted("done")).toEqual([["admin.rules.styles.applied"]]);
    expect(bodyFind("[data-test=rules-style-dialog]")).toBeNull();
  });

  it("opens the show dialog with Close, and closes it", async () => {
    const { wrapper } = await mountStyles();
    await openMenu(wrapper);

    await bodyFind('[data-style="classic"] [data-test=rules-style-show]')!.trigger("click");
    await settle();
    expect(dialogTitle()).toBe("Style Classic");

    await bodyFindAll("[data-test=rules-style-dialog] button").find((button) => button.text() === "Close")!.trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-style-dialog]")).toBeNull();
    expect(wrapper.emitted("done")).toBeUndefined();
  });

  it("exports the game as a style file the browser saves", async () => {
    const created = vi.fn(() => "blob:style");
    Object.assign(URL, { createObjectURL: created, revokeObjectURL: vi.fn() });
    const clicked = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
      expect(this.download).toBe("weekend.json");
    });
    const { wrapper } = await mountStyles();
    await openMenu(wrapper);

    await bodyFind("[data-test=rules-styles-export]")!.trigger("click");
    await settle();
    await bodyFind("[data-test=rules-style-id] input")!.setValue("weekend");
    await bodyFind("[data-test=rules-style-export-confirm]")!.trigger("click");
    await settle();

    expect(fakeAxios.callsTo("GET", `${STYLES}/export`)[0].url).toContain("id=weekend");
    expect(clicked).toHaveBeenCalledTimes(1);
    expect(wrapper.emitted("done")).toEqual([["admin.rules.styles.exported"]]);
  });

  it("says in the menu why the styles could not be read", async () => {
    fakeAxios.on("GET", STYLES, () => {
      throw httpFailure(500);
    });
    const { wrapper } = await mountStyles();

    await openMenu(wrapper);

    expect(bodyFind("[data-test=rules-styles-error]")?.text()).toBe("The manager could not be reached");
  });

  it("says an error in the dialog, not in the menu, while the dialog is open", async () => {
    fakeAxios.on("GET", `${STYLES}/classic`, () => {
      throw httpFailure(404);
    });
    const { wrapper } = await mountStyles();
    await openMenu(wrapper);

    await bodyFind('[data-style="classic"] [data-test=rules-style-show]')!.trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-style-error]")?.text()).toBe("That style is gone.");
    expect(bodyFind("[data-test=rules-styles-error]")).toBeNull();
  });
});
