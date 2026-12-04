import { describe, expect, it } from "vitest";
import { mountAdmin } from "@/test/mountAdmin";
import LegacyRooms from "./LegacyRooms.vue";

/** The old room lists a perk, prize or event may still carry: said, and offered to be forgotten. */
describe("LegacyRooms", () => {
  it("shows nothing for an item with no old list", () => {
    const wrapper = mountAdmin(LegacyRooms, { props: { item: { rooms: [], excludedRooms: [] } } });

    expect(wrapper.find("[data-legacy-rooms]").exists()).toBe(false);
  });

  it("names the rooms it is only in and the rooms it is not in", () => {
    const wrapper = mountAdmin(LegacyRooms, { props: { item: { rooms: ["ABC234", "XYZ987"], excludedRooms: ["QQQ111"] } } });

    const text = wrapper.get("[data-legacy-rooms]").text();
    expect(text).toContain("This still has an old list of rooms");
    expect(text).toContain("only in ABC234, XYZ987.");
    expect(text).toContain("not in QQQ111.");
  });

  it("says only what is there", () => {
    const wrapper = mountAdmin(LegacyRooms, { props: { item: { rooms: [], excludedRooms: ["QQQ111"] } } });

    expect(wrapper.text()).not.toContain("only in");
    expect(wrapper.text()).toContain("not in QQQ111.");
  });

  it("asks to forget the lists", async () => {
    const wrapper = mountAdmin(LegacyRooms, { props: { item: { rooms: ["ABC234"], excludedRooms: [] } } });

    await wrapper.get("button").trigger("click");

    expect(wrapper.get("button").text()).toBe("Forget the old room lists");
    expect(wrapper.emitted("clear")).toHaveLength(1);
  });

  it("speaks Portuguese", () => {
    const wrapper = mountAdmin(LegacyRooms, { props: { item: { rooms: ["ABC234"], excludedRooms: [] } }, locale: "pt" });

    expect(wrapper.text()).toContain("só em ABC234.");
    expect(wrapper.get("button").text()).toBe("Esquecer as listas antigas de salas");
  });
});
