import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { GameStylesHttp } from "@/composables/useGameStyles";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import { transferSettings } from "@/test/rulesFixtures";
import { classicView, stylesListBody } from "@/test/stylesFixtures";
import RulesStyles from "./RulesStyles.vue";

/**
 * The game styles of the Rules tab as a whole: the menu and the dialog on one `useGameStyles`, which receives its HTTP client via props
 * (dependency injection) so no module-level axios mock is needed.
 */

interface FakeCall {
  method: string;
  url: string;
  headers: Record<string, string>;
  body?: unknown;
}

const calls: FakeCall[] = [];
const _ADMIN_HEADERS = { "X-Admin-Key": "admin-key" };

function fakeStylesHttp(overrides: Partial<GameStylesHttp> = {}): GameStylesHttp {
  return {
    list: overrides.list ?? vi.fn(async (_url: string, credential: string) => {
      calls.push({ method: "GET", url: _url, headers: { "X-Admin-Key": credential } });
      return stylesListBody;
    }),
    refresh: overrides.refresh ?? vi.fn(async (_url: string, credential: string) => {
      calls.push({ method: "POST", url: _url, headers: { "X-Admin-Key": credential } });
      return { ...stylesListBody, styles: stylesListBody.styles.slice(0, 1) };
    }),
    style: overrides.style ?? vi.fn(async (_url: string, credential: string) => {
      calls.push({ method: "GET", url: _url, headers: { "X-Admin-Key": credential } });
      return classicView();
    }),
    apply: overrides.apply ?? vi.fn(async (_url: string, credential: string, body) => {
      calls.push({ method: "POST", url: _url, headers: { "X-Admin-Key": credential }, body });
      return { revision: 8, values: { "coins.daily": 30 }, defaults: {} };
    }),
    exportStyle: overrides.exportStyle ?? vi.fn(async (_url: string, credential: string) => {
      calls.push({ method: "GET", url: _url, headers: { "X-Admin-Key": credential } });
      return '{"id":"weekend"}';
    }),
  };
}

beforeEach(() => {
  calls.splice(0);
});

afterEach(() => {
  vi.restoreAllMocks();
});

async function mountStyles(httpOverrides: Partial<GameStylesHttp> = {}) {
  const settings = transferSettings();
  const stylesHttp = fakeStylesHttp(httpOverrides);
  const wrapper = mountAdmin(RulesStyles, { props: { settings, labelOf: (key: string) => key, stylesHttp } });
  await settle();
  return { wrapper, settings, stylesHttp };
}

async function openMenu(wrapper: Awaited<ReturnType<typeof mountStyles>>["wrapper"]) {
  await wrapper.get("[data-test=rules-styles]").trigger("click");
  await settle();
}

const dialogTitle = () => bodyFind("[data-test=rules-style-dialog] .v-card-title")?.text();

describe("RulesStyles", () => {
  it("reads the styles with the admin credential when the menu opens", async () => {
    const { wrapper, stylesHttp } = await mountStyles();
    expect(stylesHttp.list).not.toHaveBeenCalled();

    await openMenu(wrapper);

    expect(stylesHttp.list).toHaveBeenCalledWith(expect.stringContaining("/admin/gameplay/styles"), "admin-key");
    expect(bodyFindAll("[data-style]").map((item) => item.attributes("data-style"))).toEqual(["classic", "big-maps", "broken"]);
  });

  it("reads the folder on GitHub again on refresh", async () => {
    const { wrapper, stylesHttp } = await mountStyles();
    await openMenu(wrapper);

    await bodyFind("[data-test=rules-styles-refresh]")!.trigger("click");
    await settle();

    expect(stylesHttp.refresh).toHaveBeenCalledTimes(1);
    expect(bodyFindAll("[data-style]").map((item) => item.attributes("data-style"))).toEqual(["classic"]);
  });

  it("shows a style's changes in the dialog, then applies it and says it is done", async () => {
    const { wrapper, settings, stylesHttp } = await mountStyles();
    await openMenu(wrapper);

    await bodyFind('[data-style="classic"] [data-test=rules-style-apply]')!.trigger("click");
    await settle();

    expect(dialogTitle()).toBe("Apply style Classic?");
    expect(stylesHttp.style).toHaveBeenCalledTimes(1);

    await bodyFind("[data-test=rules-style-confirm]")!.trigger("click");
    await settle();

    expect(stylesHttp.apply).toHaveBeenCalledWith(
      expect.stringContaining("/classic/apply"),
      "admin-key",
      { expectedRevision: 7, sha: "s1" },
    );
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
    const { wrapper, stylesHttp } = await mountStyles();
    await openMenu(wrapper);

    await bodyFind("[data-test=rules-styles-export]")!.trigger("click");
    await settle();
    await bodyFind("[data-test=rules-style-id] input")!.setValue("weekend");
    await bodyFind("[data-test=rules-style-export-confirm]")!.trigger("click");
    await settle();

    expect(stylesHttp.exportStyle).toHaveBeenCalledTimes(1);
    expect((stylesHttp.exportStyle as ReturnType<typeof vi.fn>).mock.calls[0][0]).toContain("id=weekend");
    expect(clicked).toHaveBeenCalledTimes(1);
    expect(wrapper.emitted("done")).toEqual([["admin.rules.styles.exported"]]);
  });

  it("says in the menu why the styles could not be read", async () => {
    const stylesHttp = fakeStylesHttp({
      list: vi.fn(async () => {
        throw Object.assign(new Error("HTTP 500"), { status: 500, response: { status: 500, data: null } });
      }),
    });
    const { wrapper } = await mountStyles({ list: stylesHttp.list });

    await openMenu(wrapper);

    expect(bodyFind("[data-test=rules-styles-error]")?.text()).toBe("The manager could not be reached");
  });

  it("says an error in the dialog, not in the menu, while the dialog is open", async () => {
    const stylesHttp = fakeStylesHttp({
      style: vi.fn(async () => {
        throw Object.assign(new Error("HTTP 404"), { status: 404, response: { status: 404, data: null } });
      }),
    });
    const { wrapper } = await mountStyles({ style: stylesHttp.style });
    await openMenu(wrapper);

    await bodyFind('[data-style="classic"] [data-test=rules-style-show]')!.trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-style-error]")?.text()).toBe("That style is gone.");
    expect(bodyFind("[data-test=rules-styles-error]")).toBeNull();
  });
});