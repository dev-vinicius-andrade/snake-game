import { describe, expect, it } from "vitest";
import type { AppLocale } from "@/locales/locale";
import { callsTo, eventFailure, eventRooms, EVENTS_URL, fakeEvents, fakeEventsHttp } from "@/test/eventsFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import CustomEventsEditor from "./CustomEventsEditor.vue";

/** The Events tab: the custom events from the manager in a sortable table, made, edited, put Off/Trial/Live, removed and started from here. */
async function mountEditor(http = fakeEventsHttp(), locale: AppLocale = "en") {
  const { events } = await fakeEvents(http, false);
  const wrapper = mountAdmin(CustomEventsEditor, { props: { events, rooms: eventRooms }, locale });
  await settle();
  return { wrapper, http };
}

type Editor = Awaited<ReturnType<typeof mountEditor>>["wrapper"];
const rowIds = (wrapper: Editor) => wrapper.findAll("tbody tr").map((row) => row.attributes("data-test")?.replace("event-row-", ""));
const header = (wrapper: Editor, label: string) => wrapper.findAll("th").find((cell) => cell.text().startsWith(label))!;
const sortBy = async (wrapper: Editor, label: string) => {
  await header(wrapper, label).get("button").trigger("click");
  await settle();
};
const form = () => bodyFind("[data-test=event-form]");
const button = (wrapper: Editor, text: string) => wrapper.findAll("button").find((entry) => entry.text() === text)!;

describe("CustomEventsEditor", () => {
  it("loads the events with the admin credential and lists them with their cost", async () => {
    const { wrapper, http } = await mountEditor();

    expect(http.get).toHaveBeenCalledWith(EVENTS_URL, "admin-key");
    expect(rowIds(wrapper)).toEqual(["gold-rush", "hailstorm", "calm-sea"]);
    const row = wrapper.get("[data-test=event-row-hailstorm]");
    expect(row.text()).toContain("Hailstorm");
    expect(row.text()).toContain("9 objects, 465 bytes a snapshot, danger 300");
    expect(row.get("[data-test=event-status]").attributes("data-status")).toBe("Live");
    expect(wrapper.find("[data-test=event-dangerous-hailstorm]").exists()).toBe(true);
    expect(wrapper.find("[data-test=event-dangerous-gold-rush]").exists()).toBe(false);
  });

  it("names the events in Portuguese, in English where one has no Portuguese name", async () => {
    const { wrapper } = await mountEditor(fakeEventsHttp(), "pt");

    expect(wrapper.get("[data-test=event-row-gold-rush]").text()).toContain("Corrida do ouro");
    expect(wrapper.get("[data-test=event-row-calm-sea]").text()).toContain("Calm sea");
    expect(wrapper.get("[data-test=event-add]").text()).toBe("Adicionar evento");
  });

  it("says when there are no events yet", async () => {
    const { wrapper } = await mountEditor(fakeEventsHttp({ events: [] }));

    expect(wrapper.text()).toContain("No custom events yet.");
    expect(wrapper.find("table").exists()).toBe(false);
  });

  it.each([
    [500, "The server could not be reached. Try again."],
    [502, "The game server could not be reached."],
  ])("says why the events could not be loaded (%i)", async (status, text) => {
    const http = fakeEventsHttp();
    http.get.mockRejectedValueOnce(eventFailure(status));
    const { wrapper } = await mountEditor(http);

    expect(wrapper.get("[data-test=events-error]").text()).toBe(text);
  });

  it("loads the list again on refresh", async () => {
    const { wrapper, http } = await mountEditor();

    await button(wrapper, "Refresh").trigger("click");
    await settle();

    expect(http.get).toHaveBeenCalledTimes(2);
  });
});

describe("CustomEventsEditor and the owner", () => {
  it("tells an admin who is not the owner what they may do, and offers the admin key", async () => {
    const { wrapper } = await mountEditor(fakeEventsHttp({ isOwner: false }));

    expect(wrapper.get("[data-test=events-not-owner]").text()).toContain("Putting an event Live, or changing a Live one, is for the owner.");
    await wrapper.get("[data-test=events-use-admin-key]").trigger("click");
    expect(wrapper.emitted("askKey")).toHaveLength(1);
  });

  it("greys out Live in the list for an admin who is not the owner", async () => {
    const { wrapper } = await mountEditor(fakeEventsHttp({ isOwner: false }));

    await wrapper.get("[data-test=event-row-gold-rush] [data-test=event-status]").trigger("click");
    await settle();

    expect(bodyFind("[data-test=event-status-Live]")!.classes()).toContain("v-list-item--disabled");
  });

  it("says nothing of it to the owner, and lets the owner put an event Live", async () => {
    const { wrapper } = await mountEditor();

    expect(wrapper.find("[data-test=events-not-owner]").exists()).toBe(false);
    await wrapper.get("[data-test=event-row-gold-rush] [data-test=event-status]").trigger("click");
    await settle();

    expect(bodyFind("[data-test=event-status-Live]")!.classes()).not.toContain("v-list-item--disabled");
  });
});

describe("CustomEventsEditor sorting", () => {
  it("sorts by name ascending, then descending, then puts the list's own order back", async () => {
    const { wrapper } = await mountEditor();

    await sortBy(wrapper, "Event");
    expect(rowIds(wrapper)).toEqual(["calm-sea", "gold-rush", "hailstorm"]);
    expect(header(wrapper, "Event").attributes("aria-sort")).toBe("ascending");

    await sortBy(wrapper, "Event");
    expect(rowIds(wrapper)).toEqual(["hailstorm", "gold-rush", "calm-sea"]);
    expect(header(wrapper, "Event").attributes("aria-sort")).toBe("descending");

    await sortBy(wrapper, "Event");
    expect(rowIds(wrapper)).toEqual(["gold-rush", "hailstorm", "calm-sea"]);
    expect(header(wrapper, "Event").attributes("aria-sort")).toBe("none");
  });

  it("sorts the status in the menu's order, Off, Trial, Live", async () => {
    const { wrapper } = await mountEditor();

    await sortBy(wrapper, "Status");

    expect(rowIds(wrapper)).toEqual(["calm-sea", "gold-rush", "hailstorm"]);
    expect(header(wrapper, "Event").attributes("aria-sort")).toBe("none");
  });

  it("sorts by cost, the cheapest first, then the dearest", async () => {
    const { wrapper } = await mountEditor();

    await sortBy(wrapper, "Cost");
    expect(rowIds(wrapper)).toEqual(["calm-sea", "gold-rush", "hailstorm"]);

    await sortBy(wrapper, "Cost");
    expect(rowIds(wrapper)).toEqual(["hailstorm", "gold-rush", "calm-sea"]);
  });
});

describe("CustomEventsEditor making and changing events", () => {
  it("opens a new event with a free id", async () => {
    const { wrapper } = await mountEditor();

    await wrapper.get("[data-test=event-add]").trigger("click");
    await settle();

    expect(form()?.text()).toContain("New event");
    expect((bodyFind("[data-test=event-id] input")!.element as HTMLInputElement).value).toBe("event");
  });

  it("starts from the gold rush example under a free id", async () => {
    const { wrapper } = await mountEditor();

    await wrapper.get("[data-test=event-gold-rush]").trigger("click");
    await settle();

    expect((bodyFind("[data-test=event-id] input")!.element as HTMLInputElement).value).toBe("gold-rush-2");
    expect((bodyFind("[data-test=event-name-en] input")!.element as HTMLInputElement).value).toBe("Gold rush");
  });

  it("edits an event, and closes the form once it is saved", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=event-edit-calm-sea]").trigger("click");
    await settle();
    expect(form()?.text()).toContain("Edit event");
    expect((bodyFind("[data-test=event-id] input")!.element as HTMLInputElement).value).toBe("calm-sea");

    await bodyFind("[data-test=event-save]")!.trigger("click");
    await settle();

    expect(callsTo(http.put, "/calm-sea")).toHaveLength(1);
    expect(form()).toBeNull();
    expect(wrapper.emitted("changed")).toHaveLength(1);
  });

  it("closes the form on cancel, with nothing sent", async () => {
    const { wrapper, http } = await mountEditor();
    await wrapper.get("[data-test=event-add]").trigger("click");
    await settle();

    await bodyFindAll("[data-test=event-form] button").find((entry) => entry.text() === "Cancel")!.trigger("click");
    await settle();

    expect(form()).toBeNull();
    expect(http.put).not.toHaveBeenCalled();
  });

  it("changes an event's status from the list, then reads the list again", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=event-row-hailstorm] [data-test=event-status]").trigger("click");
    await settle();
    await bodyFind("[data-test=event-status-Off]")!.trigger("click");
    await settle();

    expect(callsTo(http.put, "/hailstorm/status")).toEqual([[`${EVENTS_URL}/hailstorm/status`, "admin-key", { status: "Off" }]]);
    expect(http.get).toHaveBeenCalledTimes(2);
    expect(wrapper.emitted("changed")).toHaveLength(1);
  });

  it("says why a status could not be changed", async () => {
    const http = fakeEventsHttp();
    http.put.mockRejectedValueOnce(eventFailure(403, { error: "ownerOnly" }));
    const { wrapper } = await mountEditor(http);

    await wrapper.get("[data-test=event-row-gold-rush] [data-test=event-status]").trigger("click");
    await settle();
    await bodyFind("[data-test=event-status-Live]")!.trigger("click");
    await settle();

    expect(wrapper.get("[data-test=events-error]").text()).toBe(
      "Only the owner can do this: sign in with the admin key to put an event Live or change a Live one."
    );
    expect(wrapper.emitted("changed")).toBeUndefined();
  });

  it("asks before removing an event, then removes it", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=event-delete-hailstorm]").trigger("click");
    await settle();
    expect(document.body.textContent).toContain('Remove the event "Hailstorm"? This cannot be undone.');

    await bodyFind("[data-test=event-confirm-delete]")!.trigger("click");
    await settle();

    expect(http.delete).toHaveBeenCalledWith(`${EVENTS_URL}/hailstorm`, "admin-key");
    expect(wrapper.emitted("changed")).toHaveLength(1);
  });

  it("removes nothing when the removal is cancelled", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=event-delete-hailstorm]").trigger("click");
    await settle();
    await bodyFindAll(".v-overlay--active button").find((entry) => entry.text() === "Cancel")!.trigger("click");
    await settle();

    expect(http.delete).not.toHaveBeenCalled();
  });

  it("opens Start now for an event", async () => {
    const { wrapper } = await mountEditor();

    await wrapper.get("[data-test=event-start-gold-rush]").trigger("click");
    await settle();

    expect(bodyFind("[data-test=event-start-dialog]")?.text()).toContain("Start now: Gold rush");
  });
});
