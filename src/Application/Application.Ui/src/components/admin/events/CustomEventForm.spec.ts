import { describe, expect, it } from "vitest";
import { newRecipe, toRequestBody, type CustomEventRecipe } from "@/game/customEventForm";
import type { AppLocale } from "@/locales/locale";
import { callsTo, chooseOption, eventFailure, EVENTS_URL, fakeEvents, fakeEventsHttp, fieldByLabel, goldRush, hailstorm } from "@/test/eventsFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import CustomEventForm from "./CustomEventForm.vue";

/** The form of one custom event: its sections, the cost worked out as it changes, Check, Save (twice for a dangerous one), and the owner's Live. */
async function mountForm(
  recipe: CustomEventRecipe = newRecipe("event"),
  options: { isNew?: boolean; http?: ReturnType<typeof fakeEventsHttp>; locale?: AppLocale; takenIds?: string[] } = {}
) {
  const { events, http } = await fakeEvents(options.http ?? fakeEventsHttp());
  http.get.mockClear();
  const wrapper = mountAdmin(CustomEventForm, {
    props: { recipe, isNew: options.isNew ?? true, takenIds: options.takenIds ?? ["gold-rush", "hailstorm", "calm-sea"], events },
    locale: options.locale,
  });
  await settle();
  return { wrapper, http };
}

type Form = Awaited<ReturnType<typeof mountForm>>["wrapper"];
const button = (wrapper: Form, text: string) => wrapper.findAll("button").find((entry) => entry.text() === text)!;
const saveButton = (wrapper: Form) => wrapper.get("[data-test=event-save]");
const idMessage = (wrapper: Form) => wrapper.get("[data-test=event-id] .v-messages").text();
const effectBlocks = (wrapper: Form) => wrapper.findAll("[data-block]").map((card) => card.attributes("data-block"));

async function addBlock(wrapper: Form, name: string) {
  await wrapper.get("[data-test=event-add-effect]").trigger("click");
  await settle();
  await bodyFind(`[data-test=event-add-${name}]`)!.trigger("click");
  await settle();
}

describe("CustomEventForm", () => {
  it("shows a new event in its sections, with its cost worked out here", async () => {
    const { wrapper } = await mountForm();

    expect(wrapper.text()).toContain("New event");
    expect(wrapper.findAll("[data-section]").map((section) => section.attributes("data-section"))).toEqual(["look", "when", "where", "what", "cost"]);
    expect(wrapper.get("[data-test=event-cost]").text()).toContain("0 objects, 60 bytes a snapshot, danger 0");
    expect(effectBlocks(wrapper)).toEqual(["FoodRain"]);
    expect(wrapper.find("[data-test=event-dangerous]").exists()).toBe(false);
  });

  it("speaks Portuguese", async () => {
    const { wrapper } = await mountForm(goldRush(), { isNew: false, locale: "pt" });

    expect(wrapper.text()).toContain("Editar evento");
    expect(wrapper.text()).toContain("Teste");
  });

  it.each([
    ["Big Event", "Use 2 to 40 small letters, digits or dashes."],
    ["lightning", "That is the name of a built-in event."],
    ["gold-rush", "Another event already has this id."],
  ])("refuses the id %s, and offers no save", async (id, message) => {
    const { wrapper } = await mountForm();

    await wrapper.get("[data-test=event-id] input").setValue(id);

    expect(idMessage(wrapper)).toBe(message);
    expect(saveButton(wrapper).attributes("disabled")).toBeDefined();
  });

  it("takes a free id", async () => {
    const { wrapper } = await mountForm();

    await wrapper.get("[data-test=event-id] input").setValue("night-rain");

    expect(idMessage(wrapper)).toBe("2 to 40 small letters, digits or dashes. Cannot be changed later.");
    expect(saveButton(wrapper).attributes("disabled")).toBeUndefined();
  });

  it("keeps the id of an event that exists", async () => {
    const { wrapper } = await mountForm(goldRush(), { isNew: false });

    expect(wrapper.text()).toContain("Edit event");
    expect(wrapper.get("[data-test=event-id] input").attributes("disabled")).toBeDefined();
    expect(saveButton(wrapper).attributes("disabled")).toBeUndefined();
  });

  it("adds blocks up to the most the server allows, and works out the cost again", async () => {
    const { wrapper } = await mountForm();

    await addBlock(wrapper, "Strikes");
    expect(effectBlocks(wrapper)).toEqual(["FoodRain", "Strikes"]);
    expect(wrapper.get("[data-test=event-cost]").text()).toContain("1 objects, 105 bytes a snapshot, danger 12");

    await addBlock(wrapper, "AreaEffect");
    expect(effectBlocks(wrapper)).toEqual(["FoodRain", "Strikes", "AreaEffect"]);
    expect(wrapper.get("[data-test=event-add-effect]").attributes("disabled")).toBeDefined();
    expect(wrapper.text()).toContain("Up to 3 blocks, each on for part of the event or all of it.");
  });

  it("says an event needs a block when the last is removed", async () => {
    const { wrapper } = await mountForm();

    await wrapper.get("[data-test=event-effect-remove-0]").trigger("click");

    expect(effectBlocks(wrapper)).toEqual([]);
    expect(wrapper.text()).toContain("An event needs at least one block.");
  });

  it("asks for no radius when the event covers the whole map", async () => {
    const { wrapper } = await mountForm();
    expect(fieldByLabel("Circle radius").get("input").attributes("disabled")).toBeUndefined();

    await chooseOption(fieldByLabel("Where"), "The whole map");

    expect(fieldByLabel("Circle radius").get("input").attributes("disabled")).toBeDefined();
  });

  it("offers the tint colour and strength only with the tint on", async () => {
    const { wrapper } = await mountForm();
    expect(wrapper.text()).not.toContain("Tint colour");

    await fieldByLabel("Screen tint").get("input").setValue(true);

    expect(fieldByLabel("Tint colour")).toBeDefined();
    expect(wrapper.text()).toContain("Tint strength");
  });

  it("asks to close on cancel", async () => {
    const { wrapper } = await mountForm();

    await button(wrapper, "Cancel").trigger("click");

    expect(wrapper.emitted("close")).toHaveLength(1);
  });
});

describe("CustomEventForm checking", () => {
  it("asks the server about the event as it would be sent, and says it would accept it, with its cost", async () => {
    const { wrapper, http } = await mountForm(goldRush(), { isNew: false });

    await wrapper.get("[data-test=event-check]").trigger("click");
    await settle();

    expect(callsTo(http.post, "/check")).toEqual([[`${EVENTS_URL}/check`, "admin-key", toRequestBody(goldRush())]]);
    expect(wrapper.get("[data-test=event-problems]").text()).toContain("The server would accept this event.");
    expect(wrapper.get("[data-test=event-problems]").text()).toContain("Server's cost: 5 objects, 285 bytes a snapshot, danger 20");
    expect(http.put).not.toHaveBeenCalled();
  });

  it("lists what the server would refuse", async () => {
    const http = fakeEventsHttp();
    http.post.mockResolvedValueOnce({ problems: ["The name is too long.", "Too many strikes."], cost: null });
    const { wrapper } = await mountForm(goldRush(), { isNew: false, http });

    await wrapper.get("[data-test=event-check]").trigger("click");
    await settle();

    expect(wrapper.get("[data-test=event-problems]").text()).toContain("The server would refuse it:");
    expect(wrapper.findAll("[data-test=event-problems] li").map((item) => item.text())).toEqual(["The name is too long.", "Too many strikes."]);
  });

  it("says when the server could not be reached", async () => {
    const http = fakeEventsHttp();
    http.post.mockRejectedValueOnce(eventFailure(500));
    const { wrapper } = await mountForm(goldRush(), { isNew: false, http });

    await wrapper.get("[data-test=event-check]").trigger("click");
    await settle();

    expect(wrapper.get("[data-test=event-outcome]").text()).toBe("The server could not be reached. Try again.");
  });
});

describe("CustomEventForm saving", () => {
  it("saves the event as typed, reads the list again and says it is saved", async () => {
    const { wrapper, http } = await mountForm();
    await wrapper.get("[data-test=event-id] input").setValue("night-rain");
    await wrapper.get("[data-test=event-name-en] input").setValue("  Night rain ");

    await saveButton(wrapper).trigger("click");
    await settle();

    const [url, credential, body] = http.put.mock.calls[0];
    expect([url, credential]).toEqual([`${EVENTS_URL}/night-rain`, "admin-key"]);
    expect(body).toMatchObject({ id: "night-rain", nameEn: "Night rain", status: "Off" });
    expect(body).not.toHaveProperty("namePt");
    expect(http.get).toHaveBeenCalledTimes(1);
    expect(wrapper.emitted("saved")).toHaveLength(1);
  });

  it("lists why the server refused it, and stays open", async () => {
    const http = fakeEventsHttp();
    http.put.mockRejectedValueOnce(eventFailure(400, { problems: ["The colour must be #rrggbb."] }));
    const { wrapper } = await mountForm(goldRush(), { isNew: false, http });

    await saveButton(wrapper).trigger("click");
    await settle();

    expect(wrapper.findAll("[data-test=event-problems] li").map((item) => item.text())).toEqual(["The colour must be #rrggbb."]);
    expect(wrapper.emitted("saved")).toBeUndefined();
  });

  it("says a Live event is the owner's to change", async () => {
    const http = fakeEventsHttp({ isOwner: false });
    http.put.mockRejectedValueOnce(eventFailure(403, { error: "ownerOnly" }));
    const { wrapper } = await mountForm(hailstorm(), { isNew: false, http });

    await saveButton(wrapper).trigger("click");
    await bodyFind("[data-test=event-danger-save]")!.trigger("click");
    await settle();

    expect(wrapper.get("[data-test=event-outcome]").text()).toBe(
      "Only the owner can do this: sign in with the admin key to put an event Live or change a Live one."
    );
    expect(wrapper.emitted("saved")).toBeUndefined();
  });

  it("flags an event whose strikes hit heads, and saves it only when asked again", async () => {
    const { wrapper, http } = await mountForm(hailstorm(), { isNew: false });
    expect(wrapper.get("[data-test=event-dangerous]").text()).toBe("Its strikes hit heads too, so they can kill a snake. Saving asks you to confirm.");

    await saveButton(wrapper).trigger("click");
    await settle();
    expect(bodyFind("[data-test=event-danger-confirm]")?.text()).toContain("This event has strikes that hit heads, so it can kill snakes. Save it anyway?");
    expect(http.put).not.toHaveBeenCalled();

    await bodyFindAll("[data-test=event-danger-confirm] button").find((entry) => entry.text() === "Cancel")!.trigger("click");
    await settle();
    expect(http.put).not.toHaveBeenCalled();

    await saveButton(wrapper).trigger("click");
    await settle();
    await bodyFind("[data-test=event-danger-save]")!.trigger("click");
    await settle();

    expect(callsTo(http.put, "/hailstorm")).toHaveLength(1);
    expect(wrapper.emitted("saved")).toHaveLength(1);
  });
});

describe("CustomEventForm and the owner's Live", () => {
  async function openStatus(wrapper: Form) {
    await wrapper.get("[data-test=event-status]").trigger("click");
    await settle();
  }

  it("lets the owner put the event Live, and saves it so", async () => {
    const { wrapper, http } = await mountForm(goldRush(), { isNew: false });
    await openStatus(wrapper);

    await bodyFind("[data-test=event-status-Live]")!.trigger("click");
    await settle();
    await saveButton(wrapper).trigger("click");
    await settle();

    expect(wrapper.get("[data-test=event-status]").attributes("data-status")).toBe("Live");
    expect(http.put.mock.calls[0][2]).toMatchObject({ status: "Live" });
  });

  it("does not let an admin who is not the owner put it Live", async () => {
    const { wrapper } = await mountForm(goldRush(), { isNew: false, http: fakeEventsHttp({ isOwner: false }) });
    await openStatus(wrapper);

    expect(bodyFind("[data-test=event-status-Live]")!.classes()).toContain("v-list-item--disabled");
    await bodyFind("[data-test=event-status-Live]")!.trigger("click");
    await settle();

    expect(wrapper.get("[data-test=event-status]").attributes("data-status")).toBe("Trial");
  });
});
