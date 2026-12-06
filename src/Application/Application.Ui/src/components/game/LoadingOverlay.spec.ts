import { describe, expect, it } from "vitest";
import { mountAdmin, settle } from "@/test/mountAdmin";
import LoadingOverlay from "./LoadingOverlay.vue";

/**
 * The loading screen shown while the game connects to the server: nine green blocks pulse in a wave above the
 * "LOADING" label on the dark cabinet background. It hides when the connection is established or idle.
 */
async function mountOverlay(status: string) {
  const wrapper = mountAdmin(LoadingOverlay, { props: { status } });
  await settle();
  return wrapper;
}

describe("LoadingOverlay", () => {
  it("shows the loading indicator and label while connecting", async () => {
    const wrapper = await mountOverlay("connecting");

    expect(wrapper.find("[data-test=loading-overlay]").exists()).toBe(true);
    expect(wrapper.findAll(".loading-block")).toHaveLength(9);
    expect(wrapper.get(".loading-label").text()).toBe("LOADING");
  });

  it("shows the reconnecting label while reconnecting", async () => {
    const wrapper = await mountOverlay("reconnecting");

    expect(wrapper.find("[data-test=loading-overlay]").exists()).toBe(true);
    expect(wrapper.get(".loading-label").text()).toBe("Reconnecting...");
  });

  it("hides when connected", async () => {
    const wrapper = await mountOverlay("connected");

    expect(wrapper.find("[data-test=loading-overlay]").exists()).toBe(false);
  });

  it("hides when idle", async () => {
    const wrapper = await mountOverlay("idle");

    expect(wrapper.find("[data-test=loading-overlay]").exists()).toBe(false);
  });

  it("hides when closed", async () => {
    const wrapper = await mountOverlay("closed");

    expect(wrapper.find("[data-test=loading-overlay]").exists()).toBe(false);
  });

  it("has role=status for screen readers", async () => {
    const wrapper = await mountOverlay("connecting");

    expect(wrapper.get("[data-test=loading-overlay]").attributes("role")).toBe("status");
    expect(wrapper.get("[data-test=loading-overlay]").attributes("aria-live")).toBe("polite");
  });
});