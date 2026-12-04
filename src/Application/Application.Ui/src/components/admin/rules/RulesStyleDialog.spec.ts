import { describe, expect, it } from "vitest";
import type { StyleAction } from "@/game/gameStyles";
import type { AppLocale } from "@/locales/locale";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import { classicView, fakeStyles, fakeStylesHttp, styleFailure, STYLES_URL } from "@/test/stylesFixtures";
import RulesStyleDialog from "./RulesStyleDialog.vue";

/** Showing what a game style changes and applying it (with "someone else saved first" handled), and exporting the game as a style. */
const labelOf = (key: string) => ({ "coins.daily": "Daily coins", "bots.count": "Bot count" }[key] ?? key);

async function openDialog(action: StyleAction | null, setup = fakeStyles(), locale: AppLocale = "en") {
  const wrapper = mountAdmin(RulesStyleDialog, { props: { action, styles: setup.styles, labelOf }, locale });
  await settle();
  return { wrapper, ...setup };
}

const dialog = () => bodyFind("[data-test=rules-style-dialog]");
const applyButton = () => bodyFind("[data-test=rules-style-confirm]")!;
const exportButton = () => bodyFind("[data-test=rules-style-export-confirm]")!;
const isDisabled = (button: { attributes: (name: string) => string | undefined }) => button.attributes("disabled") !== undefined;
const buttonNamed = (text: string) => bodyFindAll("[data-test=rules-style-dialog] button").find((button) => button.text() === text)!;
const titleOf = () => bodyFind("[data-test=rules-style-dialog] .v-card-title")?.text();

describe("RulesStyleDialog", () => {
  it("shows nothing without an action", async () => {
    await openDialog(null);

    expect(dialog()).toBeNull();
  });

  it("asks to close", async () => {
    const { wrapper } = await openDialog({ kind: "show", id: "classic" });

    await buttonNamed("Close").trigger("click");

    expect(wrapper.emitted("close")).toHaveLength(1);
  });

  it("says it is reading the style until the manager answers", async () => {
    const http = fakeStylesHttp();
    let answer!: (view: unknown) => void;
    http.style.mockImplementationOnce(() => new Promise((resolve) => (answer = resolve)));
    await openDialog({ kind: "show", id: "classic" }, fakeStyles(http));

    expect(bodyFind("[data-test=rules-style-dialog] .v-card-text .v-progress-linear")).not.toBeNull();
    expect(bodyFind("[data-test=rules-plan]")).toBeNull();

    answer(classicView());
    await settle();

    expect(bodyFind("[data-test=rules-style-dialog] .v-card-text .v-progress-linear")).toBeNull();
    expect(bodyFind("[data-test=rules-plan]")).not.toBeNull();
  });
});

describe("RulesStyleDialog showing a style", () => {
  it("reads the style with the admin credential and shows what it would change", async () => {
    const { http } = await openDialog({ kind: "show", id: "classic" });

    expect(http.style).toHaveBeenCalledWith(`${STYLES_URL}/classic`, "admin-key");
    expect(titleOf()).toBe("Style Classic");
    expect(bodyFind("[data-test=rules-style-description]")?.text()).toBe("As it comes.");
    const change = bodyFind("[data-test=rules-plan-changes] tr")!;
    expect(change.text()).toContain("Daily coins");
    expect(change.text()).toContain("20");
    expect(change.text()).toContain("30");
    expect(bodyFindAll("[data-test=rules-style-rules] li").map((line) => line.text())).toEqual([
      "Rule mechanics added: double-food",
      "Rule mechanics removed: boost-tax",
    ]);
    expect(isDisabled(applyButton())).toBe(false);
  });

  it("speaks Portuguese", async () => {
    await openDialog({ kind: "apply", id: "classic" }, fakeStyles(), "pt");

    expect(titleOf()).toBe("Aplicar o estilo Clássico?");
    expect(bodyFind("[data-test=rules-style-description]")?.text()).toBe("Como vem.");
    expect(bodyFindAll("[data-test=rules-style-rules] li")[1].text()).toBe("Mecânicas de regra removidas: boost-tax");
  });

  it("says why a style cannot be applied, and offers no apply", async () => {
    await openDialog({ kind: "show", id: "broken" });

    expect(titleOf()).toBe("Style broken");
    expect(bodyFind("[data-test=rules-style-invalid-errors]")?.text()).toContain("This style cannot be applied:");
    expect(bodyFind("[data-test=rules-style-invalid-errors]")?.text()).toContain("The file is not JSON.");
    expect(isDisabled(applyButton())).toBe(true);
  });

  it("says when nothing would change, and offers no apply", async () => {
    const http = fakeStylesHttp();
    http.style.mockResolvedValueOnce(classicView({ settings: [], settingsChanged: 0, rulesAdded: [], rulesRemoved: [] }));
    await openDialog({ kind: "show", id: "classic" }, fakeStyles(http));

    expect(bodyFind("[data-test=rules-style-none]")?.text()).toBe("Nothing changes: the game is already this style.");
    expect(isDisabled(applyButton())).toBe(true);
  });

  it("offers no apply when the server would refuse a value, and says why", async () => {
    const http = fakeStylesHttp();
    http.style.mockResolvedValueOnce(classicView({ errors: [{ key: "coins.daily", message: "Too many." }] }));
    await openDialog({ kind: "show", id: "classic" }, fakeStyles(http));

    expect(bodyFind("[data-test=rules-plan-errors]")?.text()).toContain("Daily coins: Too many.");
    expect(isDisabled(applyButton())).toBe(true);
  });

  it("says the style is gone when the manager has no such style", async () => {
    const http = fakeStylesHttp();
    http.style.mockRejectedValueOnce(styleFailure(404));
    await openDialog({ kind: "show", id: "classic" }, fakeStyles(http));

    expect(bodyFind("[data-test=rules-style-error]")?.text()).toBe("That style is gone.");
    expect(titleOf()).toBe("Style classic");
    expect(isDisabled(applyButton())).toBe(true);
  });
});

describe("RulesStyleDialog and the settings only the owner sees", () => {
  it("tells an admin who is not the owner that those settings stay, and lists none of them", async () => {
    const http = fakeStylesHttp();
    http.style.mockResolvedValueOnce(classicView({ ownerOnlyKept: true }));
    await openDialog({ kind: "apply", id: "classic" }, fakeStyles(http));

    expect(bodyFind("[data-test=rules-style-owner-only]")?.text()).toBe("Settings only the owner sees stay as they are.");
    expect(bodyFind("[data-test=rules-plan-changes]")?.text()).not.toContain("Bot count");
  });

  it("shows the owner the owner-only settings the style changes, with no such note", async () => {
    const http = fakeStylesHttp();
    http.style.mockResolvedValueOnce(
      classicView({
        ownerOnlyKept: false,
        settingsChanged: 2,
        settings: [
          { key: "coins.daily", old: 20, new: 30 },
          { key: "bots.count", old: 4, new: 8 },
        ],
      })
    );
    await openDialog({ kind: "apply", id: "classic" }, fakeStyles(http));

    expect(bodyFind("[data-test=rules-style-owner-only]")).toBeNull();
    expect(bodyFind("[data-test=rules-plan-changes]")?.text()).toContain("Bot count");
  });
});

describe("RulesStyleDialog applying a style", () => {
  it("applies the style shown on the revision the page has, takes the saved settings and says it is done", async () => {
    const { wrapper, http, settings } = await openDialog({ kind: "apply", id: "classic" });
    expect(buttonNamed("Cancel")).toBeDefined();

    await applyButton().trigger("click");
    await settle();

    expect(http.apply).toHaveBeenCalledWith(`${STYLES_URL}/classic/apply`, "admin-key", { expectedRevision: 7, sha: "s1" });
    expect(settings.accept).toHaveBeenCalledWith(expect.objectContaining({ revision: 8 }));
    expect(wrapper.emitted("done")).toEqual([["admin.rules.styles.applied"]]);
  });

  it("says when someone else saved first, reads the settings and the changes again, and stays open", async () => {
    const http = fakeStylesHttp();
    http.apply.mockRejectedValueOnce(styleFailure(409, { error: "revisionChanged" }));
    const { wrapper, settings } = await openDialog({ kind: "apply", id: "classic" }, fakeStyles(http));

    await applyButton().trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-style-error]")?.text()).toBe("Someone else saved first. Their values are loaded; the changes below are against them now.");
    expect(settings.poll).toHaveBeenCalled();
    expect(http.style).toHaveBeenCalledTimes(2);
    expect(bodyFind("[data-test=rules-plan-changes]")).not.toBeNull();
    expect(wrapper.emitted("done")).toBeUndefined();

    await applyButton().trigger("click");
    await settle();

    expect(http.apply).toHaveBeenCalledTimes(2);
    expect(wrapper.emitted("done")).toEqual([["admin.rules.styles.applied"]]);
  });

  it("says when the file changed since it was shown, reads the list and the style again", async () => {
    const http = fakeStylesHttp();
    http.apply.mockRejectedValueOnce(styleFailure(409, { error: "styleChanged" }));
    const { wrapper } = await openDialog({ kind: "apply", id: "classic" }, fakeStyles(http));

    await applyButton().trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-style-error]")?.text()).toBe("The style's file changed since it was shown. The changes below are read again.");
    expect(http.list).toHaveBeenCalledTimes(1);
    expect(http.style).toHaveBeenCalledTimes(2);
    expect(wrapper.emitted("done")).toBeUndefined();
  });

  it("lists the server's reasons when it refuses the style", async () => {
    const http = fakeStylesHttp();
    http.apply.mockRejectedValueOnce(styleFailure(400, { errors: [{ key: "coins.daily", message: "Too many." }, { key: "", message: "Bad rule." }] }));
    const { wrapper } = await openDialog({ kind: "apply", id: "classic" }, fakeStyles(http));

    await applyButton().trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-style-error]")?.text()).toContain("The server refused it:");
    expect(bodyFindAll("[data-test=rules-style-error] li").map((line) => line.text())).toEqual(["coins.daily: Too many.", "Bad rule."]);
    expect(wrapper.emitted("done")).toBeUndefined();
  });

  it("says the key was refused", async () => {
    const http = fakeStylesHttp();
    http.apply.mockRejectedValueOnce(styleFailure(401));
    await openDialog({ kind: "apply", id: "classic" }, fakeStyles(http));

    await applyButton().trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-style-error]")?.text()).toBe("That key was not accepted");
  });
});

describe("RulesStyleDialog exporting the game as a style", () => {
  const field = (index: number) => bodyFindAll("[data-test=rules-style-dialog] input, [data-test=rules-style-dialog] textarea")[index];

  it("needs an id that can be a file name before it exports", async () => {
    await openDialog({ kind: "export" });

    expect(titleOf()).toBe("Export the current game as a style");
    expect(isDisabled(exportButton())).toBe(true);

    await bodyFind("[data-test=rules-style-id] input")!.setValue("Big Maps");
    expect(isDisabled(exportButton())).toBe(true);
    expect(bodyFind("[data-test=rules-style-id]")!.classes()).toContain("v-input--error");

    await bodyFind("[data-test=rules-style-id] input")!.setValue("refresh");
    expect(isDisabled(exportButton())).toBe(true);

    await bodyFind("[data-test=rules-style-id] input")!.setValue("big-maps");
    expect(isDisabled(exportButton())).toBe(false);
    expect(bodyFind("[data-test=rules-style-id]")!.classes()).not.toContain("v-input--error");
  });

  it("downloads the style file named after the id, with the texts typed, and says it is done", async () => {
    const { wrapper, http, download } = await openDialog({ kind: "export" });

    await bodyFind("[data-test=rules-style-id] input")!.setValue(" weekend ");
    await field(1).setValue("Weekend");
    await field(3).setValue("Fast and loose.");
    await exportButton().trigger("click");
    await settle();

    expect(http.exportStyle).toHaveBeenCalledWith(`${STYLES_URL}/export?id=weekend&nameEn=Weekend&descriptionEn=Fast+and+loose.`, "admin-key");
    expect(download).toHaveBeenCalledWith("weekend.json", '{"id":"weekend"}');
    expect(wrapper.emitted("done")).toEqual([["admin.rules.styles.exported"]]);
  });

  it("lists the server's reasons when it refuses the export, and downloads nothing", async () => {
    const http = fakeStylesHttp();
    http.exportStyle.mockRejectedValueOnce(styleFailure(400, { errors: [{ key: "id", message: "Taken." }] }));
    const { wrapper, download } = await openDialog({ kind: "export" }, fakeStyles(http));

    await bodyFind("[data-test=rules-style-id] input")!.setValue("classic");
    await exportButton().trigger("click");
    await settle();

    expect(bodyFindAll("[data-test=rules-style-error] li").map((line) => line.text())).toEqual(["id: Taken."]);
    expect(download).not.toHaveBeenCalled();
    expect(wrapper.emitted("done")).toBeUndefined();
  });
});
