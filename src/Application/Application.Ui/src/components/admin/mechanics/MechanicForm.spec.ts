import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { PREVIEW_DELAY_MS } from "@/composables/useFormulaPreview";
import { RULE_CHECK_DELAY_MS } from "@/composables/useRuleMechanics";
import { newRule, ruleFrom, type RuleMechanic } from "@/game/ruleMechanics";
import { callsTo, fakeMechanics, fakeMechanicsHttp, mechanicFailure, MECHANICS_URL, mechanicRules } from "@/test/mechanicsFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import MechanicForm from "./MechanicForm.vue";

/**
 * The editor of one rule mechanic: its sections, the server's check a moment after each change with every problem on its field, save,
 * delete, and the calculator of its condition. Timers are faked so the check and the calculator run when the spec says.
 */
const rule = (id: string) => ruleFrom(mechanicRules.find((entry) => entry.id === id)) as RuleMechanic;

async function mountForm(options: { rule?: RuleMechanic; isNew?: boolean; http?: ReturnType<typeof fakeMechanicsHttp> } = {}) {
  const { mechanics, http } = fakeMechanics(options.http);
  await mechanics.load();
  const edited = options.rule ?? rule("double-food");
  const wrapper = mountAdmin(MechanicForm, {
    props: { rule: edited, isNew: options.isNew ?? false, takenIds: mechanicRules.map((entry) => entry.id), mechanics },
  });
  return { wrapper, http, mechanics };
}

type Form = Awaited<ReturnType<typeof mountForm>>["wrapper"];

const runCheck = () => vi.advanceTimersByTimeAsync(RULE_CHECK_DELAY_MS);
const saveButton = (wrapper: Form) => wrapper.get("[data-test=mechanic-save]");
const canSave = (wrapper: Form) => saveButton(wrapper).attributes("disabled") === undefined;
const inputOf = (wrapper: Form, label: string) => wrapper.findAll(".v-input").find((input) => input.find("label").exists() && input.get("label").text() === label)!;
const button = (wrapper: Form, text: string) => wrapper.findAll("button").find((entry) => entry.text() === text)!;

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
});

afterEach(() => {
  vi.useRealTimers();
});

describe("MechanicForm showing a rule", () => {
  it("shows the rule in its sections, the id fixed once made", async () => {
    const { wrapper } = await mountForm();

    expect(wrapper.text()).toContain("Edit mechanic");
    expect(wrapper.findAll("[data-section]").map((section) => section.attributes("data-section"))).toEqual(["identity", "trigger", "condition", "effects", "pace"]);
    const id = wrapper.get("[data-test=mechanic-id] input").element as HTMLInputElement;
    expect([id.value, id.disabled]).toEqual(["double-food", true]);
    expect((inputOf(wrapper, "Name (English)").get("input").element as HTMLInputElement).value).toBe("Double food");
    expect(wrapper.get("[data-test=mechanic-trigger]").text()).toContain("Eats food");
    expect(wrapper.get("[data-test=condition-expression-text]").text()).toBe("foodValue > 1");
    expect(wrapper.findAll("[data-test^=mechanic-effect-]").filter((row) => row.attributes("data-effect"))).toHaveLength(1);
    expect(wrapper.find("[data-test=mechanic-every]").exists()).toBe(false);
    expect(wrapper.find("[data-test=mechanic-delete]").exists()).toBe(true);
  });

  it("asks every few seconds of a Tick rule", async () => {
    const { wrapper } = await mountForm({ rule: rule("tick-bonus") });

    expect((wrapper.get("[data-test=mechanic-every] input").element as HTMLInputElement).value).toBe("30");
  });

  it("asks to close on cancel", async () => {
    const { wrapper } = await mountForm();

    await button(wrapper, "Cancel").trigger("click");

    expect(wrapper.emitted("close")).toHaveLength(1);
  });
});

describe("MechanicForm check", () => {
  it("asks the server what is wrong a moment after a change, and opens Save when nothing is", async () => {
    const { wrapper, http } = await mountForm();
    expect(wrapper.get("[data-test=mechanic-check]").text()).toBe("Checking…");

    await inputOf(wrapper, "Name (English)").get("input").setValue("Twice the food");
    await runCheck();

    const checks = callsTo(http.post, "/check");
    expect(checks).toHaveLength(1);
    expect(checks[0][2]).toMatchObject({ id: "double-food", nameEn: "Twice the food", trigger: "Eat", when: "foodValue > 1" });
    expect(wrapper.get("[data-test=mechanic-check]").text()).toBe("No problems found.");
    expect(canSave(wrapper)).toBe(true);
  });

  it("shows each problem on its field, the others in a list, and keeps Save closed", async () => {
    const http = fakeMechanicsHttp();
    http.post.mockImplementation(async (url) =>
      url.endsWith("/check") ? { problems: ["nameEn: Too long.", "effects[0].amount: Unknown name 'x'.", "Something odd."] } : { value: 42 }
    );
    const { wrapper } = await mountForm({ http });

    await runCheck();

    expect(inputOf(wrapper, "Name (English)").get(".v-messages").text()).toBe("Too long.");
    expect(wrapper.get("[data-test=mechanic-effect-0] [data-field=amount] .v-messages").text()).toBe("Unknown name 'x'.");
    expect(wrapper.get("[data-test=mechanic-other-problems]").text()).toBe("Something odd.");
    expect(wrapper.get("[data-test=mechanic-check]").text()).toContain("Fix these before saving:");
    expect(canSave(wrapper)).toBe(false);
  });
});

describe("MechanicForm save", () => {
  it("saves the rule as the manager takes it, and says which was saved", async () => {
    const { wrapper, http } = await mountForm();
    await inputOf(wrapper, "Name (Portuguese)").get("input").setValue("Comida em dobro");
    await runCheck();

    await saveButton(wrapper).trigger("click");
    await settle();

    const [[url, credential, body]] = callsTo(http.put, "/double-food");
    expect([url, credential]).toEqual([`${MECHANICS_URL}/double-food`, "admin-key"]);
    expect(body).toMatchObject({ id: "double-food", version: 3, nameEn: "Double food", namePt: "Comida em dobro", effects: [{ effect: "GiveMass", target: "Self", amount: "foodValue" }] });
    expect((wrapper.emitted("saved")?.[0]?.[0] as RuleMechanic).namePt).toBe("Comida em dobro");
  });

  it("shows the problems of a refused save on their fields", async () => {
    const http = fakeMechanicsHttp();
    http.put.mockRejectedValueOnce(mechanicFailure(400, { problems: ["chance: Must be 0 to 1."] }));
    const { wrapper } = await mountForm({ http });
    await runCheck();

    await saveButton(wrapper).trigger("click");
    await settle();

    expect(wrapper.get("[data-test=mechanic-outcome]").text()).toBe("The server found problems.");
    expect(wrapper.get("[data-test=mechanic-chance]").text()).toContain("Must be 0 to 1.");
    expect(wrapper.emitted("saved")).toBeUndefined();
  });

  it("says someone else changed it first, and offers to reload it", async () => {
    const http = fakeMechanicsHttp();
    http.put.mockRejectedValueOnce(mechanicFailure(409));
    const { wrapper } = await mountForm({ http });
    await runCheck();

    await saveButton(wrapper).trigger("click");
    await settle();

    expect(wrapper.get("[data-test=mechanic-outcome]").text()).toContain("Changed by someone else.");
    await wrapper.get("[data-test=mechanic-reload]").trigger("click");
    expect(wrapper.emitted("reload")).toHaveLength(1);
  });

  it("offers no reload for an outcome a reload does not mend", async () => {
    const http = fakeMechanicsHttp();
    http.put.mockRejectedValueOnce(mechanicFailure(500));
    const { wrapper } = await mountForm({ http });
    await runCheck();

    await saveButton(wrapper).trigger("click");
    await settle();

    expect(wrapper.get("[data-test=mechanic-outcome]").text()).toBe("Could not reach the server. Try again.");
    expect(wrapper.find("[data-test=mechanic-reload]").exists()).toBe(false);
  });
});

describe("MechanicForm delete", () => {
  it("asks first, then deletes the rule", async () => {
    const { wrapper, http } = await mountForm();

    await wrapper.get("[data-test=mechanic-delete]").trigger("click");
    await settle();
    expect(bodyFind(".v-dialog")?.text()).toContain('Remove the mechanic "Double food"? This cannot be undone.');
    expect(http.delete).not.toHaveBeenCalled();

    await bodyFind("[data-test=mechanic-confirm-delete]")!.trigger("click");
    await settle();

    expect(http.delete).toHaveBeenCalledWith(`${MECHANICS_URL}/double-food`, "admin-key");
    expect(wrapper.emitted("deleted")).toHaveLength(1);
  });

  it("says when the rule to delete is gone", async () => {
    const http = fakeMechanicsHttp();
    http.delete.mockRejectedValueOnce(mechanicFailure(404));
    const { wrapper } = await mountForm({ http });

    await wrapper.get("[data-test=mechanic-delete]").trigger("click");
    await settle();
    await bodyFind("[data-test=mechanic-confirm-delete]")!.trigger("click");
    await settle();

    expect(wrapper.get("[data-test=mechanic-outcome]").text()).toContain("That mechanic is gone.");
    expect(wrapper.emitted("deleted")).toBeUndefined();
  });
});

describe("MechanicForm for a new rule", () => {
  const fresh = async () => {
    const { mechanics } = fakeMechanics();
    await mechanics.load();
    return mountForm({ rule: newRule("rule", mechanics.options.value), isNew: true });
  };

  it("lets the id be typed, has nothing to delete, and starts with one effect", async () => {
    const { wrapper } = await fresh();

    expect(wrapper.text()).toContain("New mechanic");
    expect((wrapper.get("[data-test=mechanic-id] input").element as HTMLInputElement).disabled).toBe(false);
    expect(wrapper.find("[data-test=mechanic-delete]").exists()).toBe(false);
    expect(wrapper.get("[data-test=mechanic-effect-0]").attributes("data-effect")).toBe("GiveMass");
  });

  it.each([
    ["X!", "Use 2 to 40 small letters, digits or dashes."],
    ["boost-tax", "Another mechanic already has this id."],
  ])("refuses the id %s, and keeps Save closed", async (id, message) => {
    const { wrapper } = await fresh();
    await runCheck();

    await wrapper.get("[data-test=mechanic-id] input").setValue(id);
    await runCheck();

    expect(wrapper.get("[data-test=mechanic-id] .v-messages").text()).toBe(message);
    expect(canSave(wrapper)).toBe(false);
  });

  it("adds effects up to the most a rule takes, and removes them down to the fewest", async () => {
    const { wrapper } = await fresh();
    expect(wrapper.get("[data-test=mechanic-effect-remove-0]").attributes("disabled")).toBeDefined();

    await wrapper.get("[data-test=mechanic-add-effect]").trigger("click");

    expect(wrapper.find("[data-test=mechanic-effect-1]").exists()).toBe(true);
    expect(wrapper.get("[data-test=mechanic-add-effect]").attributes("disabled")).toBeDefined();
    await wrapper.get("[data-test=mechanic-effect-remove-1]").trigger("click");
    expect(wrapper.find("[data-test=mechanic-effect-1]").exists()).toBe(false);
  });

  it("asks every few seconds once the trigger is Tick", async () => {
    const { wrapper } = await fresh();
    expect(wrapper.find("[data-test=mechanic-every]").exists()).toBe(false);

    await wrapper.get("[data-test=mechanic-trigger] .v-field").trigger("click");
    await settle();
    const tick = bodyFindAll(".v-list-item").find((item) => item.text() === "Every few seconds")!;
    await tick.trigger("click");

    expect((wrapper.get("[data-test=mechanic-every] input").element as HTMLInputElement).value).toBe("30");
  });
});

describe("MechanicForm condition calculator", () => {
  it("runs the condition, edited as an expression, on the server with the trigger's inputs and shows the result", async () => {
    const { wrapper, http } = await mountForm();
    await wrapper.get("[data-test=condition-edit-as-expression]").trigger("click");
    await settle();

    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);
    await settle();

    const runs = callsTo(http.post, "/evaluate");
    expect(runs.length).toBeGreaterThan(0);
    expect(runs[0][2]).toMatchObject({ trigger: "Eat", expression: "foodValue > 1" });
    expect(wrapper.get("[data-test=condition-expression] [data-test=formula-output]").text()).toBe("Result42");
  });
});
