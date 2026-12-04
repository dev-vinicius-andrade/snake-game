import { describe, expect, it } from "vitest";
import type { AppLocale } from "@/locales/locale";
import { COSMETICS_URL, CosmeticPreviewStub, cosmeticsFailure, cosmeticsPayload, fakeAdminCosmetics, fakeCosmeticsHttp } from "@/test/cosmeticsFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import CosmeticsEditor from "./CosmeticsEditor.vue";

/**
 * The Cosmetics tab: the list from the manager with a look of each, putting one in or out of the shop, adding and changing one, removing one,
 * and the samples of what the manager would make. The look is drawn on a canvas, which jsdom has not got: a stub says what it would draw.
 */
async function mountEditor(http = fakeCosmeticsHttp(), locale: AppLocale = "en") {
  const { cosmetics } = fakeAdminCosmetics(http);
  const wrapper = mountAdmin(CosmeticsEditor, { props: { cosmetics }, locale, stubs: { CosmeticPreview: CosmeticPreviewStub } });
  await settle();
  return { wrapper, http, cosmetics };
}

type Editor = Awaited<ReturnType<typeof mountEditor>>["wrapper"];
const rowIds = (wrapper: Editor) => wrapper.findAll("tbody tr").map((row) => row.attributes("data-test")?.replace("cosmetic-", ""));
const cells = (wrapper: Editor, id: string) => wrapper.get(`[data-test=cosmetic-${id}]`).findAll("td").map((cell) => cell.text());
const sortBy = (wrapper: Editor, column: string) => wrapper.get(`button[aria-label="Sort by ${column}"]`).trigger("click");
const form = () => bodyFind("[data-test=cosmetic-form]");

async function pick(selector: string, text: string) {
  await bodyFind(`${selector} .v-field`)!.trigger("click");
  await settle();
  await bodyFindAll(".v-overlay--active .v-list-item")
    .find((item) => item.text() === text)!
    .trigger("click");
  await settle();
}

async function openNew(wrapper: Editor) {
  await wrapper.get("[data-test=cosmetic-add]").trigger("click");
  await settle();
}

async function saveForm() {
  await bodyFind("[data-test=cosmetic-save]")!.trigger("click");
  await settle();
}

describe("CosmeticsEditor", () => {
  it("loads the cosmetics with the admin credential and lists them with their look", async () => {
    const { wrapper, http } = await mountEditor();

    expect(http.get).toHaveBeenCalledWith(COSMETICS_URL, "admin-key");
    expect(rowIds(wrapper)).toEqual(["skin-crimson", "glow-sun", "skin-gold", "drop-comet"]);
    expect(cells(wrapper, "skin-crimson").slice(1, 5)).toEqual(["Crimsonskin-crimson", "Skins", "100", ""]);
    expect(cells(wrapper, "skin-gold").slice(3, 5)).toEqual(["", "first-blood"]);
    expect(cells(wrapper, "drop-comet")[1]).toContain("Made for a day, one copy");
    expect(wrapper.get("[data-test=cosmetic-glow-sun]").classes()).toContain("off");
    expect(wrapper.get("[data-test=cosmetic-skin-gold] [data-test=cosmetic-preview]").attributes()).toMatchObject({ "data-colors": "#ffd700", "data-style": "gradient" });
  });

  it("says how many cosmetics the manager makes a day, or that it makes none", async () => {
    const { wrapper } = await mountEditor();
    expect(wrapper.get("[data-test=cosmetic-drops]").text()).toBe("The manager makes 3 cosmetics a day, in the shop for 48 hours.");

    const off = await mountEditor(fakeCosmeticsHttp(cosmeticsPayload({ drops: { enabled: false, perDay: 0, hours: 0, unique: false } })));
    expect(off.wrapper.get("[data-test=cosmetic-drops]").text()).toContain("The manager makes no cosmetics by itself");

    const older = await mountEditor(fakeCosmeticsHttp(cosmeticsPayload({ drops: undefined })));
    expect(older.wrapper.find("[data-test=cosmetic-drops]").exists()).toBe(false);
  });

  it("says when the cosmetics cannot be changed, and offers no change", async () => {
    const { wrapper } = await mountEditor(fakeCosmeticsHttp(cosmeticsPayload({ writable: false })));

    expect(wrapper.get("[data-test=cosmetics-readonly]").text()).toContain("cannot be changed here");
    expect(wrapper.get("[data-test=cosmetic-add]").attributes("disabled")).toBeDefined();
    expect(wrapper.get("[data-test=cosmetic-edit-glow-sun]").attributes("disabled")).toBeDefined();
    expect(wrapper.get("[data-test=cosmetic-delete-glow-sun]").attributes("disabled")).toBeDefined();
    expect(wrapper.get("[data-test=cosmetic-glow-sun] input[type=checkbox]").attributes("disabled")).toBeDefined();
    expect(wrapper.get("[data-test=cosmetic-samples]").attributes("disabled")).toBeUndefined();
  });

  it("says when the list could not be read", async () => {
    const http = fakeCosmeticsHttp();
    http.get.mockRejectedValueOnce(cosmeticsFailure(500));
    const { wrapper } = await mountEditor(http);

    expect(wrapper.get("[data-test=cosmetics-error]").text()).toBe("The manager did not answer. Try again in a moment.");
  });

  it("sorts by name, kind, price (none for a reward's), what earns it and whether it is in the shop", async () => {
    const { wrapper } = await mountEditor();

    await sortBy(wrapper, "Name");
    expect(rowIds(wrapper)).toEqual(["drop-comet", "skin-crimson", "skin-gold", "glow-sun"]);
    await sortBy(wrapper, "Kind");
    expect(rowIds(wrapper)).toEqual(["glow-sun", "skin-crimson", "skin-gold", "drop-comet"]);
    await sortBy(wrapper, "Price");
    expect(rowIds(wrapper)).toEqual(["skin-crimson", "glow-sun", "drop-comet", "skin-gold"]);
    await sortBy(wrapper, "Price");
    expect(rowIds(wrapper)).toEqual(["drop-comet", "glow-sun", "skin-crimson", "skin-gold"]);
    await sortBy(wrapper, "Earned with");
    expect(rowIds(wrapper)[0]).toBe("skin-gold");
    await sortBy(wrapper, "In the shop");
    expect(rowIds(wrapper)).toEqual(["skin-crimson", "skin-gold", "drop-comet", "glow-sun"]);
  });

  it("puts one in or out of the shop at once, keeping the site's names of a built-in one", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=cosmetic-skin-crimson] input[type=checkbox]").trigger("click");
    await settle();

    expect(http.put).toHaveBeenCalledWith(`${COSMETICS_URL}/skin-crimson`, "admin-key", {
      kind: "skin",
      price: 100,
      colors: ["#cc2233"],
      step: 1,
      enabled: false,
      names: { en: "Crimson", pt: "Carmesim" },
      style: null,
      unlockedBy: null,
    });
    expect(http.get).toHaveBeenCalledTimes(2);
  });

  it("adds a cosmetic from the form, its colours typed in one line", async () => {
    const { wrapper, http } = await mountEditor();
    await openNew(wrapper);

    expect(form()!.text()).toContain("New cosmetic");
    expect((bodyFind("[data-test=cosmetic-colors] input")!.element as HTMLInputElement).value).toBe("#ffffff");
    await bodyFind("[data-test=cosmetic-id] input")!.setValue(" skin-fresh ");
    await bodyFind("[data-test=cosmetic-price] input")!.setValue("40");
    await bodyFind("[data-test=cosmetic-colors] input")!.setValue("FF0000, #00ff00");
    await pick("[data-test=cosmetic-style]", "Gradient: fades from head to tail");
    expect(bodyFind("[data-test=cosmetic-form] [data-test=cosmetic-preview]")!.attributes("data-colors")).toBe("#ff0000,#00ff00");
    const names = bodyFindAll("[data-test=cosmetic-form] input").filter((input) => input.attributes("maxlength") === "40");
    await names[0].setValue("Fresh");
    await saveForm();

    expect(http.put).toHaveBeenCalledWith(`${COSMETICS_URL}/skin-fresh`, "admin-key", {
      kind: "skin",
      price: 40,
      colors: ["#ff0000", "#00ff00"],
      step: 1,
      enabled: true,
      names: { en: "Fresh" },
      style: "gradient",
      unlockedBy: null,
    });
    expect(form()).toBeNull();
  });

  it("does not send a style left over from another kind", async () => {
    const { wrapper, http } = await mountEditor();
    await openNew(wrapper);

    await pick("[data-test=cosmetic-style]", "Flowing: the colours slide along the body");
    await pick("[data-test=cosmetic-kind]", "Glows");
    expect(bodyFind("[data-test=cosmetic-style]")).toBeNull();
    await bodyFind("[data-test=cosmetic-id] input")!.setValue("glow-new");
    await saveForm();

    expect(http.put.mock.calls[0][2]).toMatchObject({ kind: "glow", style: null });
  });

  it("asks a sound for its recipe instead of colours", async () => {
    const { wrapper, http } = await mountEditor();
    await openNew(wrapper);

    await pick("[data-test=cosmetic-kind]", "Music");

    expect(bodyFind("[data-test=cosmetic-colors]")).toBeNull();
    expect(bodyFind("[data-test=cosmetic-style]")!.text()).toContain("Calm track");
    expect(bodyFindAll(".v-overlay--active .v-list-item").some((item) => item.text() === "Plain")).toBe(false);
    await bodyFind("[data-test=cosmetic-id] input")!.setValue("music-new");
    await saveForm();

    expect(http.put.mock.calls[0][2]).toMatchObject({ kind: "music", colors: [], style: "calm" });
  });

  it("gives a cosmetic to an achievement instead of selling it", async () => {
    const { wrapper, http } = await mountEditor();
    await openNew(wrapper);

    await bodyFind("[data-test=cosmetic-id] input")!.setValue("skin-earned");
    await bodyFind("[data-test=cosmetic-unlocked-by] input")!.setValue(" first-blood ");
    await saveForm();

    expect(http.put.mock.calls[0][2]).toMatchObject({ unlockedBy: "first-blood" });
  });

  it("opens one with its id and kind fixed, and leaves out what the manager keeps of a made one", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=cosmetic-edit-drop-comet]").trigger("click");
    await settle();
    expect(form()!.text()).toContain("Change cosmetic");
    expect(bodyFind("[data-test=cosmetic-id] input")!.attributes("disabled")).toBeDefined();
    expect(bodyFind("[data-test=cosmetic-kind]")!.classes()).toContain("v-input--disabled");
    await saveForm();

    const body = http.put.mock.calls[0][2] as Record<string, unknown>;
    expect(body).not.toHaveProperty("until");
    expect(body).not.toHaveProperty("unique");
    expect(body).toMatchObject({ kind: "trail", price: 500, colors: ["#88ccff"], names: { en: "Comet" } });
  });

  it.each([
    ["invalidColors", "The colours are not right for this kind"],
    ["invalidPrice", "The price must be from 0 to 1,000,000."],
    ["invalidUnlock", "The achievement must be an id"],
  ])("keeps the form open and says why the manager refused (%s)", async (code, message) => {
    const http = fakeCosmeticsHttp();
    http.put.mockRejectedValueOnce(cosmeticsFailure(400, code));
    const { wrapper } = await mountEditor(http);

    await wrapper.get("[data-test=cosmetic-edit-glow-sun]").trigger("click");
    await settle();
    await saveForm();

    expect(bodyFind("[data-test=cosmetic-form-error]")!.text()).toContain(message);
    expect(wrapper.find("[data-test=cosmetics-error]").exists()).toBe(false);
  });

  it("removes one after asking", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=cosmetic-delete-glow-sun]").trigger("click");
    await settle();
    expect(bodyFind(".v-overlay--active")!.text()).toContain("Remove this cosmetic?");
    await bodyFind("[data-test=cosmetic-confirm-delete]")!.trigger("click");
    await settle();

    expect(http.delete).toHaveBeenCalledWith(`${COSMETICS_URL}/glow-sun`, "admin-key");
    expect(http.get).toHaveBeenCalledTimes(2);
  });

  it("says why one could not be removed", async () => {
    const http = fakeCosmeticsHttp();
    http.delete.mockRejectedValueOnce(cosmeticsFailure(409, "inUse"));
    const { wrapper } = await mountEditor(http);

    await wrapper.get("[data-test=cosmetic-delete-skin-crimson]").trigger("click");
    await settle();
    await bodyFind("[data-test=cosmetic-confirm-delete]")!.trigger("click");
    await settle();

    expect(wrapper.get("[data-test=cosmetics-error]").text()).toBe("Somebody owns this cosmetic, so it cannot be removed. Take it out of the shop instead.");
  });

  it("does not remove on cancel", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=cosmetic-delete-skin-crimson]").trigger("click");
    await settle();
    await bodyFindAll(".v-overlay--active button")
      .find((button) => button.text() === "Cancel")!
      .trigger("click");
    await settle();

    expect(http.delete).not.toHaveBeenCalled();
  });

  it("shows what the manager would make in the days to come", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=cosmetic-samples]").trigger("click");
    await settle();

    expect(http.get).toHaveBeenCalledWith(`${COSMETICS_URL}/samples?days=7`, "admin-key");
    const list = bodyFind("[data-test=cosmetic-samples-list]")!;
    expect(list.text()).toContain("2026-12-03");
    expect(bodyFind("[data-test=sample-drop-a]")!.text()).toContain("Lime spark");
    expect(bodyFind("[data-test=sample-drop-a]")!.text()).toContain("Glows · 300");
    expect(bodyFind("[data-test=sample-drop-b]")!.text()).toContain("One of a kind");
  });

  it("speaks Portuguese, with the cosmetics' own Portuguese names", async () => {
    const { wrapper } = await mountEditor(fakeCosmeticsHttp(), "pt");

    expect(wrapper.get("[data-test=cosmetic-add]").text()).toBe("Novo cosmético");
    expect(cells(wrapper, "skin-crimson")[1]).toContain("Carmesim");
    expect(cells(wrapper, "glow-sun")[1]).toContain("Sol");
    expect(cells(wrapper, "glow-sun")[2]).toBe("Brilhos");
  });
});
