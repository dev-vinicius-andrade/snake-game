import { describe, expect, it } from "vitest";
import type { AdminRoom } from "@/composables/useAdminRooms";
import type { CustomEventRecipe } from "@/game/customEventForm";
import type { AppLocale } from "@/locales/locale";
import { calmSea, callsTo, chooseOption, eventFailure, eventRooms, EVENTS_URL, fakeEvents, fakeEventsHttp, goldRush } from "@/test/eventsFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import StartNowDialog from "./StartNowDialog.vue";

/** Starting a custom event now in a room picked from the open rooms, and what the room answered. */
async function openDialog(recipe: CustomEventRecipe | null, options: { rooms?: AdminRoom[]; http?: ReturnType<typeof fakeEventsHttp>; locale?: AppLocale } = {}) {
  const { events, http } = await fakeEvents(options.http ?? fakeEventsHttp(), false);
  const wrapper = mountAdmin(StartNowDialog, {
    props: { recipe, label: recipe?.nameEn ?? "", rooms: options.rooms ?? eventRooms, events },
    locale: options.locale,
  });
  await settle();
  return { wrapper, http };
}

const dialog = () => bodyFind("[data-test=event-start-dialog]");
const startButton = () => bodyFind("[data-test=event-start]")!;
const result = () => bodyFind("[data-test=event-start-result]");

const pickRoom = (title: string) => chooseOption(bodyFind("[data-test=event-start-room]")!, title);

describe("StartNowDialog", () => {
  it("shows nothing without an event", async () => {
    await openDialog(null);

    expect(dialog()).toBeNull();
  });

  it("names the event and picks the first room with somebody in it", async () => {
    await openDialog(goldRush());

    expect(dialog()?.text()).toContain("Start now: Gold rush");
    expect(bodyFind("[data-test=event-start-room]")?.text()).toContain("Friends (XKCD) · 3 in it");
    expect(bodyFind("[data-test=event-start-dialog] .v-alert")).toBeNull();
  });

  it("speaks Portuguese", async () => {
    await openDialog(goldRush(), { locale: "pt" });

    expect(dialog()?.text()).toContain("Começar agora: Gold rush");
    expect(bodyFind("[data-test=event-start-room]")?.text()).toContain("Friends (XKCD) · 3 nela");
  });

  it("starts the event in the room picked and says it started", async () => {
    const { http } = await openDialog(goldRush());

    await pickRoom("Public room · 0 in it");
    await startButton().trigger("click");
    await settle();

    expect(callsTo(http.post, "/start/room-a")).toEqual([[`${EVENTS_URL}/gold-rush/start/room-a`, "admin-key"]]);
    expect(result()?.text()).toBe("Started.");
    expect(result()!.classes()).toContain("text-success");
  });

  it("says why the room may have said not now", async () => {
    const http = fakeEventsHttp();
    http.post.mockRejectedValueOnce(eventFailure(409));
    await openDialog(goldRush(), { http });

    await startButton().trigger("click");
    await settle();

    expect(result()?.text()).toContain("Not now: switch it on in that room under Configure");
    expect(result()!.classes()).toContain("text-warning");
  });

  it.each([
    [404, "That event or that room no longer exists."],
    [502, "The game server of that room could not be reached."],
    [401, "Your sign-in was refused. Sign in again."],
  ])("says what went wrong (%i)", async (status, text) => {
    const http = fakeEventsHttp();
    http.post.mockRejectedValueOnce(eventFailure(status));
    await openDialog(goldRush(), { http });

    await startButton().trigger("click");
    await settle();

    expect(result()?.text()).toBe(text);
  });

  it("warns that an Off event will not start", async () => {
    await openDialog(calmSea());

    expect(bodyFind("[data-test=event-start-dialog] .v-alert")?.text()).toBe(
      "This event is Off: put it Trial or Live, then switch it on in the room under Configure."
    );
  });

  it("says there is no room open and offers no start", async () => {
    await openDialog(goldRush(), { rooms: [] });

    expect(dialog()?.text()).toContain("There are no rooms open right now.");
    expect(bodyFind("[data-test=event-start-room]")).toBeNull();
    expect(startButton().attributes("disabled")).toBeDefined();
  });

  it("asks to close", async () => {
    const { wrapper } = await openDialog(goldRush());

    await bodyFindAll("[data-test=event-start-dialog] button").find((button) => button.text() === "Close")!.trigger("click");

    expect(wrapper.emitted("close")).toHaveLength(1);
  });

  it("forgets what the last room said when another event is opened", async () => {
    const { wrapper } = await openDialog(goldRush());
    await startButton().trigger("click");
    await settle();
    expect(result()).not.toBeNull();

    await wrapper.setProps({ recipe: calmSea(), label: "Calm sea" });
    await settle();

    expect(result()).toBeNull();
    expect(dialog()?.text()).toContain("Start now: Calm sea");
  });
});
