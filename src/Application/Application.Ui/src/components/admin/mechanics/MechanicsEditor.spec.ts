import { describe, expect, it } from "vitest";
import type { AppLocale } from "@/locales/locale";
import { callsTo, fakeMechanics, fakeMechanicsHttp, mechanicFailure, MECHANICS_URL, mechanicOptions, mechanicRules } from "@/test/mechanicsFixtures";
import { bodyFind, mountAdmin, settle } from "@/test/mountAdmin";
import MechanicsEditor from "./MechanicsEditor.vue";

/** The Mechanics tab: the list from the manager, picking a rule or making a new one, and its status changed from the list. */
async function mountEditor(http = fakeMechanicsHttp(), locale: AppLocale = "en") {
  const { mechanics } = fakeMechanics(http);
  const wrapper = mountAdmin(MechanicsEditor, { props: { mechanics }, locale });
  await settle();
  return { wrapper, http, mechanics };
}

const rowIds = (wrapper: Awaited<ReturnType<typeof mountEditor>>["wrapper"]) =>
  wrapper.findAll("[data-test=mechanic-list] tbody tr").map((row) => row.attributes("data-test")?.replace("mechanic-row-", ""));

describe("MechanicsEditor", () => {
  it("loads the rules with the admin credential and lists them", async () => {
    const { wrapper, http } = await mountEditor();

    expect(http.get).toHaveBeenCalledWith(MECHANICS_URL, "admin-key");
    expect(rowIds(wrapper)).toEqual(["double-food", "tick-bonus", "boost-tax"]);
    expect(wrapper.text()).toContain("Pick a mechanic from the list, or make a new one.");
    expect(wrapper.find("[data-test=mechanic-form]").exists()).toBe(false);
  });

  it("names the rules in the language shown", async () => {
    const { wrapper } = await mountEditor(fakeMechanicsHttp(), "pt");

    expect(wrapper.get("[data-test=mechanic-row-double-food]").text()).toContain("Comida dupla");
    expect(wrapper.get("[data-test=mechanic-row-boost-tax]").text()).toContain("Boost tax");
  });

  it("says when there are no rules yet", async () => {
    const { wrapper } = await mountEditor(fakeMechanicsHttp([]));

    expect(wrapper.text()).toContain("No mechanics yet.");
    expect(wrapper.find("[data-test=mechanic-list]").exists()).toBe(false);
  });

  it.each([
    [500, "Could not reach the server. Try again."],
    [502, "The game server could not be reached. Try again."],
  ])("says why the rules could not be loaded (%i)", async (status, text) => {
    const http = fakeMechanicsHttp();
    http.get.mockRejectedValueOnce(mechanicFailure(status));
    const { wrapper } = await mountEditor(http);

    expect(wrapper.get("[data-test=mechanics-error]").text()).toBe(text);
  });

  it("says nothing of an error when the sign-in was refused: the page signs out", async () => {
    const http = fakeMechanicsHttp();
    http.get.mockRejectedValueOnce(mechanicFailure(401));
    const { wrapper, mechanics } = await mountEditor(http);

    expect(mechanics.status.value).toBe("signedOut");
    expect(wrapper.find("[data-test=mechanics-error]").exists()).toBe(false);
  });

  it("opens the picked rule in the editor", async () => {
    const { wrapper } = await mountEditor();

    await wrapper.get("[data-test=mechanic-row-tick-bonus]").trigger("click");

    const form = wrapper.get("[data-test=mechanic-form]");
    expect(form.text()).toContain("Edit mechanic");
    expect((form.get("[data-test=mechanic-id] input").element as HTMLInputElement).value).toBe("tick-bonus");
    expect(wrapper.get("[data-test=mechanic-row-tick-bonus]").attributes("aria-selected")).toBe("true");
  });

  it("starts a new rule, Off, with a free id, and closes it on cancel", async () => {
    const { wrapper } = await mountEditor(fakeMechanicsHttp([...mechanicRules, { ...mechanicRules[2], id: "rule" }]));

    await wrapper.get("[data-test=mechanic-add]").trigger("click");

    const form = wrapper.get("[data-test=mechanic-form]");
    expect(form.text()).toContain("New mechanic");
    expect((form.get("[data-test=mechanic-id] input").element as HTMLInputElement).value).toBe("rule-2");
    expect(form.get("[data-test=mechanic-status]").attributes("data-status")).toBe("Off");

    await form.findAll("button").find((button) => button.text() === "Cancel")!.trigger("click");

    expect(wrapper.find("[data-test=mechanic-form]").exists()).toBe(false);
  });

  it("offers no new rule when the list is full, and says so", async () => {
    const http = fakeMechanicsHttp(mechanicRules, { ...mechanicOptions, limits: { ...mechanicOptions.limits, maxRules: 3 } });
    const { wrapper } = await mountEditor(http);

    expect(wrapper.get("[data-test=mechanic-add]").attributes("disabled")).toBeDefined();
    expect(wrapper.text()).toContain("At most 3 mechanics.");
  });

  it("changes a rule's status from the list, then reads the list again", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=mechanic-row-boost-tax] [data-test=mechanic-status]").trigger("click");
    await settle();
    await bodyFind("[data-test=mechanic-status-Live]")!.trigger("click");
    await settle();

    expect(callsTo(http.put, "/boost-tax/status")).toEqual([[`${MECHANICS_URL}/boost-tax/status`, "admin-key", { status: "Live" }]]);
    expect(http.get).toHaveBeenCalledTimes(2);
  });

  it("says why a status could not be changed", async () => {
    const http = fakeMechanicsHttp();
    http.put.mockRejectedValueOnce(mechanicFailure(404));
    const { wrapper } = await mountEditor(http);

    await wrapper.get("[data-test=mechanic-row-boost-tax] [data-test=mechanic-status]").trigger("click");
    await settle();
    await bodyFind("[data-test=mechanic-status-Live]")!.trigger("click");
    await settle();

    expect(wrapper.get("[data-test=mechanics-error]").text()).toBe("That mechanic is gone. Reload the list.");
  });
});
