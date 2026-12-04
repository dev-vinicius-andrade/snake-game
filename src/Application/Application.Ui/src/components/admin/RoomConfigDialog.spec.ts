import { describe, expect, it } from "vitest";
import type { AdminRoom } from "@/composables/useAdminRooms";
import type { AppLocale } from "@/locales/locale";
import { fakeMechanics, fakeMechanicsHttp, mechanicRules } from "@/test/mechanicsFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import { adminRooms, fakeAdminRooms, fakeGameplay, fakeRoomsHttp, ROOMS_URL, roomsFailure } from "@/test/roomsFixtures";
import RoomConfigDialog from "./RoomConfigDialog.vue";

/**
 * The configuration of one room: what it has of the things the administrator made, the rule mechanics in Trial, saving, and starting a world
 * event there now.
 */
const FRIENDS = adminRooms()[1];

async function mountDialog(options: { target?: AdminRoom | null; http?: ReturnType<typeof fakeRoomsHttp>; mechanicsHttp?: ReturnType<typeof fakeMechanicsHttp>; locale?: AppLocale } = {}) {
  const { admin, http } = await fakeAdminRooms(options.http ?? fakeRoomsHttp());
  const { mechanics, http: mechanicsHttp } = fakeMechanics(options.mechanicsHttp ?? fakeMechanicsHttp());
  const wrapper = mountAdmin(RoomConfigDialog, {
    props: { target: options.target === undefined ? FRIENDS : options.target, admin, gameplay: fakeGameplay(), mechanics },
    locale: options.locale,
  });
  await settle();
  return { wrapper, http, mechanicsHttp, admin };
}

const card = () => bodyFind(".v-overlay--active .v-card");
const button = (text: string) => bodyFindAll(".v-overlay--active .v-card-actions button").find((found) => found.text() === text)!;
const setState = async (item: string, state: "inherit" | "on" | "off") => {
  await bodyFind(`[data-item="${item}"] [data-state=${state}]`)!.trigger("click");
  await settle();
};
const save = () => button("Save");

describe("RoomConfigDialog", () => {
  it("is closed with no room", async () => {
    await mountDialog({ target: null });

    expect(card()).toBeNull();
  });

  it("names the room by its name, else its code, else the start of its id", async () => {
    await mountDialog();
    expect(card()!.text()).toContain("Gameplay of Friends");
  });

  it("names a room with no name by its code", async () => {
    await mountDialog({ target: adminRooms()[2] });
    expect(card()!.text()).toContain("Gameplay of XYZ987");
  });

  it("names a public room by the start of its id", async () => {
    await mountDialog({ target: adminRooms()[0] });
    expect(card()!.text()).toContain("Gameplay of aaaaaaaa");
  });

  it("starts from what the room already chose", async () => {
    await mountDialog();

    expect(bodyFind('[data-item="perk:magnet"] [data-state=off]')!.classes()).toContain("v-btn--active");
    expect(bodyFind('[data-item="prize:gold"] [data-state=inherit]')!.classes()).toContain("v-btn--active");
    expect(bodyFind('[data-feature="lightning"]')!.text()).toContain("Wild");
  });

  it("lists the Trial and Live custom events of the gameplay, not the Off ones", async () => {
    await mountDialog();

    expect(bodyFind('[data-item="event:gold-rush"]')!.text()).toContain("Gold rush");
    expect(bodyFind('[data-item="event:storm"]')!.text()).toContain("Storm");
    expect(bodyFind('[data-item="event:draft"]')).toBeNull();
  });

  it("reads the rule mechanics and lists the ones in Trial", async () => {
    const { mechanicsHttp } = await mountDialog();

    expect(mechanicsHttp.get).toHaveBeenCalledTimes(1);
    const rules = bodyFindAll('[data-section="rule"] [data-toggle-row]');
    expect(rules.map((row) => row.text())).toEqual([expect.stringContaining("tick-bonus")]);
    expect(bodyFind('[data-item="rule:tick-bonus"] [data-state=inherit]')!.classes()).toContain("v-btn--active");
  });

  it("says when no mechanic is in trial", async () => {
    await mountDialog({ mechanicsHttp: fakeMechanicsHttp(mechanicRules.filter((rule) => rule.status !== "Trial")) });

    expect(bodyFind('[data-section="rule"]')!.text()).toContain("No mechanic is in trial.");
  });

  it("saves only once something changed, sending what differs from the default, then closes", async () => {
    const { wrapper, http } = await mountDialog();
    expect(save().attributes("disabled")).toBeDefined();

    await setState("perk:magnet", "on");
    await setState("rule:tick-bonus", "on");
    expect(save().attributes("disabled")).toBeUndefined();
    await save().trigger("click");
    await settle();

    expect(http.put).toHaveBeenCalledWith(`${ROOMS_URL}/${FRIENDS.id}/gameplay`, "admin-key", { lightning: "wild", "perk:magnet": "on", "rule:tick-bonus": "on" });
    expect(http.get).toHaveBeenCalledTimes(2);
    expect(wrapper.emitted("close")).toHaveLength(1);
  });

  it("puts back to the default what is switched back", async () => {
    const { http } = await mountDialog();

    await setState("perk:magnet", "inherit");
    await save().trigger("click");
    await settle();

    expect(http.put.mock.calls[0][2]).toEqual({ lightning: "wild" });
  });

  it.each([
    [502, "The game server of that room could not be reached. It will disappear when it stops answering."],
    [404, "That room is already gone"],
    [500, "The manager could not be reached"],
  ])("stays open and says why the room did not take it (%i)", async (status, message) => {
    const http = fakeRoomsHttp();
    http.put.mockRejectedValueOnce(roomsFailure(status));
    const { wrapper } = await mountDialog({ http });

    await setState("prize:gold", "off");
    await save().trigger("click");
    await settle();

    expect(bodyFind(".v-overlay--active [role=alert]")!.text()).toBe(message);
    expect(wrapper.emitted("close")).toBeUndefined();
  });

  it("starts a world event in the room now and says it started", async () => {
    const { http } = await mountDialog();

    await bodyFind("[data-trigger=fruitshower]")!.trigger("click");
    await settle();

    expect(http.post).toHaveBeenCalledWith(`${ROOMS_URL}/${FRIENDS.id}/events/fruitshower`, "admin-key");
    expect(bodyFind(".v-overlay--active [role=status]")!.text()).toBe("Fruit shower: Started.");
  });

  it("starts a custom event by its own name", async () => {
    const { http } = await mountDialog();

    expect(bodyFind('[data-trigger="custom:draft"]')).toBeNull();
    await bodyFind('[data-trigger="custom:gold-rush"]')!.trigger("click");
    await settle();

    expect(http.post).toHaveBeenCalledWith(`${ROOMS_URL}/${FRIENDS.id}/events/custom:gold-rush`, "admin-key");
    expect(bodyFind(".v-overlay--active [role=status]")!.text()).toBe("Gold rush: Started.");
  });

  it.each([
    [409, "Lightning storms: Not now: it is off in this room, nobody is in it, or it is already going."],
    [404, "Lightning storms: That room is already gone"],
    [502, "Lightning storms: The game server of that room could not be reached. It will disappear when it stops answering."],
  ])("says why an event did not start (%i)", async (status, message) => {
    const http = fakeRoomsHttp();
    http.post.mockRejectedValueOnce(roomsFailure(status));
    await mountDialog({ http });

    await bodyFind("[data-trigger=lightning]")!.trigger("click");
    await settle();

    expect(bodyFind(".v-overlay--active [role=status]")!.text()).toBe(message);
  });

  it("closes without saving", async () => {
    const { wrapper, http } = await mountDialog();

    await setState("perk:magnet", "on");
    await button("Close").trigger("click");

    expect(wrapper.emitted("close")).toHaveLength(1);
    expect(http.put).not.toHaveBeenCalled();
  });

  it("never marks bots in the room's data", async () => {
    await mountDialog();

    expect(card()!.text().toLowerCase()).not.toContain("bot");
  });

  it("speaks Portuguese, with the custom event's own Portuguese name", async () => {
    await mountDialog({ locale: "pt" });

    expect(card()!.text()).toContain("Jogabilidade de Friends");
    expect(bodyFind('[data-trigger="custom:gold-rush"]')!.text()).toContain("Corrida do ouro");
  });
});
