import { describe, expect, it } from "vitest";
import type { CustomEventStatus } from "@/game/customEventForm";
import type { AppLocale } from "@/locales/locale";
import { bodyFind, mountAdmin, settle } from "@/test/mountAdmin";
import CustomEventStatusMenu from "./CustomEventStatusMenu.vue";

/** The status chip of a custom event and its menu: Off, Trial, Live, with Live for the owner only. */
async function mountMenu(props: { status: CustomEventStatus; isOwner: boolean; disabled?: boolean }, locale: AppLocale = "en") {
  const wrapper = mountAdmin(CustomEventStatusMenu, { props, locale });
  await settle();
  return wrapper;
}

async function open(wrapper: Awaited<ReturnType<typeof mountMenu>>) {
  await wrapper.get("[data-test=event-status]").trigger("click");
  await settle();
}

const choice = (status: CustomEventStatus) => bodyFind(`[data-test=event-status-${status}]`);
const isDisabled = (status: CustomEventStatus) => choice(status)!.classes().includes("v-list-item--disabled");

describe("CustomEventStatusMenu", () => {
  it("shows the status as a chip, in English and Portuguese", async () => {
    const english = await mountMenu({ status: "Trial", isOwner: true });
    expect(english.get("[data-test=event-status]").text()).toContain("Trial");
    expect(english.get("[data-test=event-status]").attributes("data-status")).toBe("Trial");
    english.unmount();

    const portuguese = await mountMenu({ status: "Live", isOwner: true }, "pt");
    expect(portuguese.get("[data-test=event-status]").text()).toContain("Ao vivo");
  });

  it("offers the three statuses, each with what it means, the one in force marked", async () => {
    const wrapper = await mountMenu({ status: "Off", isOwner: true });
    await open(wrapper);

    expect(choice("Off")?.text()).toContain("Saved, never runs.");
    expect(choice("Trial")?.text()).toContain("Runs only in rooms where an admin switched it on under Configure.");
    expect(choice("Live")?.text()).toContain("Runs by its schedule in every room that does not switch it off.");
    expect(choice("Off")!.classes()).toContain("v-list-item--active");
    expect(isDisabled("Live")).toBe(false);
  });

  it("asks for the status picked, and nothing for the one it has", async () => {
    const wrapper = await mountMenu({ status: "Off", isOwner: true });
    await open(wrapper);

    await choice("Off")!.trigger("click");
    await open(wrapper);
    await choice("Live")!.trigger("click");

    expect(wrapper.emitted("change")).toEqual([["Live"]]);
  });

  it("keeps Live for the owner: an admin who is not sees it greyed out with why, and cannot pick it", async () => {
    const wrapper = await mountMenu({ status: "Off", isOwner: false });
    await open(wrapper);

    expect(isDisabled("Live")).toBe(true);
    expect(choice("Live")?.text()).toContain("Only the owner can put an event Live: sign in with the admin key.");
    await choice("Live")!.trigger("click");
    expect(wrapper.emitted("change")).toBeUndefined();

    await choice("Trial")!.trigger("click");
    expect(wrapper.emitted("change")).toEqual([["Trial"]]);
  });

  it("lets an admin who is not the owner take an event off Live", async () => {
    const wrapper = await mountMenu({ status: "Live", isOwner: false });
    await open(wrapper);

    await choice("Off")!.trigger("click");

    expect(wrapper.emitted("change")).toEqual([["Off"]]);
  });

  it("opens no menu while disabled", async () => {
    const wrapper = await mountMenu({ status: "Off", isOwner: true, disabled: true });
    await open(wrapper);

    expect(choice("Trial")).toBeNull();
  });
});
