import { describe, expect, it } from "vitest";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import AdminKeyPrompt from "./AdminKeyPrompt.vue";

/** For an admin in with an account: a button that asks for the site admin key, hands it up, and keeps nothing. */
const FAKE_ADMIN_KEY = "fake-site-admin-key-for-specs";

async function mountPrompt(props: { busy?: boolean; error?: string } = {}, locale: "en" | "pt" = "en") {
  const wrapper = mountAdmin(AdminKeyPrompt, { props: { busy: false, error: "", ...props }, locale });
  await wrapper.get("[data-test=admin-use-key]").trigger("click");
  await settle();
  return wrapper;
}

const input = () => bodyFind("[data-test=admin-use-key-input] input")!;
const submit = () => bodyFind("[data-test=admin-use-key-submit]")!;

describe("AdminKeyPrompt", () => {
  it("opens a dialog that asks for the key as a password, and says what it is for", async () => {
    const wrapper = await mountPrompt();

    expect(wrapper.emitted("open")).toHaveLength(1);
    expect(input().attributes("type")).toBe("password");
    expect(input().attributes("autocomplete")).toBe("off");
    expect(bodyFind(".v-overlay--active .v-card")!.text()).toContain("making and revoking MCP keys, and putting an event Live");
  });

  it("cannot be sent empty or blank", async () => {
    const wrapper = await mountPrompt();
    expect(submit().attributes("disabled")).toBeDefined();

    await input().setValue("   ");
    expect(submit().attributes("disabled")).toBeDefined();
    await input().trigger("keyup", { key: "Enter" });

    expect(wrapper.emitted("submit")).toBeUndefined();
  });

  it("hands the key up on the button or Enter", async () => {
    const wrapper = await mountPrompt();

    await input().setValue(FAKE_ADMIN_KEY);
    await submit().trigger("click");
    await input().trigger("keyup", { key: "Enter" });

    expect(wrapper.emitted("submit")).toEqual([[FAKE_ADMIN_KEY], [FAKE_ADMIN_KEY]]);
  });

  it("shows the error it is given and a busy button", async () => {
    await mountPrompt({ busy: true, error: "That key was not accepted" });

    expect(bodyFind("[data-test=admin-use-key-error]")!.text()).toBe("That key was not accepted");
    expect(submit().classes()).toContain("v-btn--loading");
  });

  it("forgets what was typed when it is closed and opened again", async () => {
    const wrapper = await mountPrompt();
    await input().setValue(FAKE_ADMIN_KEY);

    (wrapper.vm as unknown as { close(): void }).close();
    await settle();
    expect(document.body.innerHTML).not.toContain(FAKE_ADMIN_KEY);

    await wrapper.get("[data-test=admin-use-key]").trigger("click");
    await settle();
    expect((input().element as HTMLInputElement).value).toBe("");
  });

  it("forgets what was typed on cancel", async () => {
    const wrapper = await mountPrompt();
    await input().setValue(FAKE_ADMIN_KEY);

    await bodyFindAll(".v-overlay--active button")
      .find((button) => button.text() === "Cancel")!
      .trigger("click");
    await settle();
    await wrapper.get("[data-test=admin-use-key]").trigger("click");
    await settle();

    expect((input().element as HTMLInputElement).value).toBe("");
    expect(wrapper.emitted("submit")).toBeUndefined();
  });

  it("speaks Portuguese", async () => {
    const wrapper = await mountPrompt({}, "pt");

    expect(wrapper.get("[data-test=admin-use-key]").text()).toBe("Usar a chave de admin");
    expect(submit().text()).toBe("Entrar");
  });
});
