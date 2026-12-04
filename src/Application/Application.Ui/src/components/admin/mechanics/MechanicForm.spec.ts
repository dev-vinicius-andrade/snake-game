import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { DOMWrapper } from "@vue/test-utils";
import { PREVIEW_DELAY_MS } from "@/composables/useFormulaPreview";
import { RULE_CHECK_DELAY_MS } from "@/composables/useRuleMechanics";
import { newRule, ruleFrom, type RuleMechanic } from "@/game/ruleMechanics";
import type { AppLocale } from "@/locales/locale";
import { callsTo, fakeMechanics, fakeMechanicsHttp, mechanicFailure, MECHANICS_URL, mechanicRules } from "@/test/mechanicsFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import MechanicForm from "./MechanicForm.vue";

/**
 * The editor of one rule mechanic: its identity on one line, the rule as a chain of boxes each opening its settings in a dialog, the server's
 * check a moment after each change with every problem on its field and its box, save, delete, and the calculator of its condition. Timers are
 * faked so the check and the calculator run when the spec says.
 */
const rule = (id: string) => ruleFrom(mechanicRules.find((entry) => entry.id === id)) as RuleMechanic;

async function mountForm(options: { rule?: RuleMechanic; isNew?: boolean; http?: ReturnType<typeof fakeMechanicsHttp>; locale?: AppLocale } = {}) {
  const { mechanics, http } = fakeMechanics(options.http);
  await mechanics.load();
  const edited = options.rule ?? rule("double-food");
  const wrapper = mountAdmin(MechanicForm, {
    props: { rule: edited, isNew: options.isNew ?? false, takenIds: mechanicRules.map((entry) => entry.id), mechanics },
    locale: options.locale,
  });
  await settle();
  return { wrapper, http, mechanics };
}

type Form = Awaited<ReturnType<typeof mountForm>>["wrapper"];

const runCheck = () => vi.advanceTimersByTimeAsync(RULE_CHECK_DELAY_MS);
const saveButton = (wrapper: Form) => wrapper.get("[data-test=mechanic-save]");
const canSave = (wrapper: Form) => saveButton(wrapper).attributes("disabled") === undefined;
const boxes = (wrapper: Form) => wrapper.findAll("[data-test^=chain-box-]");
const box = (wrapper: Form, part: string) => wrapper.get(`[data-test=chain-box-${part}]`);
const summaryOf = (wrapper: Form, part: string) => box(wrapper, part).get("[data-test=box-summary]").text();
const isMarked = (wrapper: Form, part: string) => box(wrapper, part).attributes("data-problem") === "true";
/** The dialog of a part, when it is shown. */
const dialog = (key: string): DOMWrapper<Element> | null => {
  const found = bodyFind(`[data-test=chain-dialog-${key}]`);
  return found && found.isVisible() ? found : null;
};
const inDialog = (key: string, selector: string) => dialog(key)!.find(selector);
const inputIn = (key: string, label: string) => dialog(key)!.findAll(".v-input").find((input) => input.find("label").exists() && input.get("label").text() === label)!;

async function open(wrapper: Form, part: string) {
  await box(wrapper, part).trigger("click");
  await settle();
}

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
});

afterEach(() => {
  vi.useRealTimers();
});

describe("MechanicForm showing a rule", () => {
  it("shows the identity on one line and the rule as a chain of boxes, in order, each with its summary", async () => {
    const { wrapper } = await mountForm();

    expect(wrapper.text()).toContain("Edit mechanic");
    expect(wrapper.get("[data-test=mechanic-header-id]").text()).toBe("double-food");
    expect(wrapper.get("[data-test=mechanic-header-name]").text()).toBe("Double food");
    expect(wrapper.get("[data-section=identity] [data-test=mechanic-status]").attributes("data-status")).toBe("Live");
    expect(boxes(wrapper).map((entry) => entry.attributes("data-test"))).toEqual(["chain-box-when", "chain-box-onlyIf", "chain-box-then-0", "chain-box-pace"]);
    expect(boxes(wrapper).map((entry) => entry.find("span").text())).toEqual(["when", "only if", "then 1", "pace"]);
    expect(summaryOf(wrapper, "when")).toBe("Eats food");
    expect(summaryOf(wrapper, "onlyIf")).toBe("Food value > 1");
    expect(summaryOf(wrapper, "then-0")).toBe("Give mass · Food value");
    expect(summaryOf(wrapper, "pace")).toBe("100% · wait 0s · 100 per life");
    expect(wrapper.get("[data-test=mechanic-add-effect]").attributes("disabled")).toBeUndefined();
    expect(wrapper.find("[data-test=mechanic-delete]").exists()).toBe(true);
    expect(bodyFindAll("[data-test^=chain-dialog-]").filter((entry) => entry.isVisible())).toHaveLength(0);
  });

  it("sums up each effect and how often a Tick rule runs", async () => {
    const { wrapper } = await mountForm({ rule: rule("tick-bonus") });

    expect(wrapper.get("[data-test=mechanic-header-name]").text()).toBe("(no name)");
    expect(summaryOf(wrapper, "onlyIf")).toBe("Always");
    expect(summaryOf(wrapper, "then-0")).toBe("Give coins · 1");
    expect(summaryOf(wrapper, "then-1")).toBe("Power-up · Extra shots · 3");
    expect(summaryOf(wrapper, "pace")).toBe("50% · wait 10s · 5 per life · every 30s");

    await open(wrapper, "pace");
    expect((inDialog("pace", "[data-test=mechanic-every] input").element as HTMLInputElement).value).toBe("30");
  });

  it("speaks Portuguese", async () => {
    const { wrapper } = await mountForm({ locale: "pt" });

    expect(wrapper.text()).toContain("Editar mecânica");
    expect(boxes(wrapper).map((entry) => entry.find("span").text())).toEqual(["quando", "só se", "então 1", "ritmo"]);
    expect(summaryOf(wrapper, "when")).toBe("Come comida");
    expect(summaryOf(wrapper, "onlyIf")).toBe("Valor da comida > 1");
    expect(summaryOf(wrapper, "then-0")).toBe("Dar massa · Valor da comida");
    expect(summaryOf(wrapper, "pace")).toBe("100% · espera 0s · 100 por vida");

    await open(wrapper, "then-0");
    expect(dialog("then")!.text()).toContain("Então 1");
  });

  it.each([
    ["when", "when", "[data-test=mechanic-trigger]", "When"],
    ["onlyIf", "onlyIf", "[data-test=mechanic-condition]", "Only if"],
    ["then-0", "then", "[data-test=mechanic-effect-0]", "Then 1"],
    ["pace", "pace", "[data-test=mechanic-chance]", "Pace"],
  ])("opens the %s box's settings in a dialog on a click, and closes it on Done", async (part, key, field, title) => {
    const { wrapper } = await mountForm();

    await open(wrapper, part);

    expect(dialog(key)!.find(".v-card-title").text()).toBe(title);
    expect(inDialog(key, field).exists()).toBe(true);
    expect(box(wrapper, part).classes()).toContain("chain-box--selected");

    await bodyFind(`[data-test=chain-done-${key}]`)!.trigger("click");
    await settle();

    expect(box(wrapper, part).classes()).not.toContain("chain-box--selected");
  });

  it.each([
    ["when", "when"],
    ["onlyIf", "onlyIf"],
    ["then-0", "then"],
    ["pace", "pace"],
  ])("opens the %s box on Enter", async (part, key) => {
    const { wrapper } = await mountForm();

    await box(wrapper, part).trigger("keydown", { key: "Enter" });
    await settle();

    expect(dialog(key)).not.toBeNull();
  });

  it("shows the trigger with its note, and the condition's builder with its expression", async () => {
    const { wrapper } = await mountForm();

    await open(wrapper, "when");
    expect(inDialog("when", "[data-test=mechanic-trigger]").text()).toContain("Eats food");
    expect(inDialog("when", "[data-test=mechanic-trigger-note]").text()).toContain("set in Pace");

    await open(wrapper, "onlyIf");
    expect(inDialog("onlyIf", "[data-test=condition-expression-text]").text()).toBe("foodValue > 1");
    expect(inDialog("onlyIf", "[data-test=mechanic-condition]").attributes("data-mode")).toBe("builder");
  });

  it("opens the id, names and description from the pencil, the id fixed once made", async () => {
    const { wrapper } = await mountForm();

    await wrapper.get("[data-test=mechanic-edit-identity]").trigger("click");
    await settle();

    const id = inDialog("identity", "[data-test=mechanic-id] input").element as HTMLInputElement;
    expect([id.value, id.disabled]).toEqual(["double-food", true]);
    expect((inputIn("identity", "Name (English)").get("input").element as HTMLInputElement).value).toBe("Double food");
    expect((inputIn("identity", "Name (Portuguese)").get("input").element as HTMLInputElement).value).toBe("Comida dupla");
  });

  it("asks to close on cancel", async () => {
    const { wrapper } = await mountForm();

    await wrapper.get("[data-test=mechanic-cancel]").trigger("click");

    expect(wrapper.emitted("close")).toHaveLength(1);
  });
});

describe("MechanicForm check", () => {
  it("asks the server what is wrong a moment after a change, and opens Save when nothing is", async () => {
    const { wrapper, http } = await mountForm();
    expect(wrapper.get("[data-test=mechanic-check]").text()).toBe("Checking…");
    await wrapper.get("[data-test=mechanic-edit-identity]").trigger("click");
    await settle();

    await inputIn("identity", "Name (English)").get("input").setValue("Twice the food");
    await runCheck();

    const checks = callsTo(http.post, "/check");
    expect(checks).toHaveLength(1);
    expect(checks[0][2]).toMatchObject({ id: "double-food", nameEn: "Twice the food", trigger: "Eat", when: "foodValue > 1" });
    expect(wrapper.get("[data-test=mechanic-header-name]").text()).toBe("Twice the food");
    expect(wrapper.get("[data-test=mechanic-check]").text()).toBe("No problems found.");
    expect(canSave(wrapper)).toBe(true);
  });

  it("marks the box of each problem and shows it in its dialog, the others under the chain, and keeps Save closed", async () => {
    const http = fakeMechanicsHttp();
    http.post.mockImplementation(async (url) =>
      url.endsWith("/check") ? { problems: ["nameEn: Too long.", "effects[0].amount: Unknown name 'x'.", "effects: Too many.", "Something odd."] } : { value: 42 }
    );
    const { wrapper } = await mountForm({ http });

    await runCheck();

    expect(["when", "onlyIf", "then-0", "pace"].map((part) => isMarked(wrapper, part))).toEqual([false, false, true, false]);
    expect(box(wrapper, "then-0").text()).toContain("!");
    expect(wrapper.get("[data-test=mechanic-edit-identity]").attributes("data-problem")).toBe("true");
    expect(wrapper.get("[data-test=mechanic-other-problems]").text()).toBe("effects: Too many.Something odd.");
    expect(wrapper.get("[data-test=mechanic-check]").text()).toContain("Fix these before saving:");
    expect(canSave(wrapper)).toBe(false);

    await open(wrapper, "then-0");
    expect(inDialog("then", "[data-test=mechanic-effect-0] [data-field=amount] .v-messages").text()).toBe("Unknown name 'x'.");

    await wrapper.get("[data-test=mechanic-edit-identity]").trigger("click");
    await settle();
    expect(inputIn("identity", "Name (English)").get(".v-messages").text()).toBe("Too long.");
  });

  it("asks before Cancel when the draft has unsaved changes, and closes freely when clean", async () => {
    const http = fakeMechanicsHttp();
    const { wrapper } = await mountForm({ http });

    await wrapper.get("[data-test=mechanic-cancel]").trigger("click");
    await settle();
    expect(bodyFind("[data-test=mechanic-close-dialog]")).toBeNull();
    expect(wrapper.emitted("close")).toBeTruthy();

    await wrapper.get("[data-test=mechanic-edit-identity]").trigger("click");
    await settle();
    await inputIn("identity", "Name (English)").get("input").setValue("A different name");
    await settle();

    await wrapper.get("[data-test=mechanic-cancel]").trigger("click");
    await settle();
    expect(bodyFind("[data-test=mechanic-close-dialog]")).not.toBeNull();
    expect(wrapper.emitted("close")).toHaveLength(1);

    await bodyFind("[data-test=mechanic-cancel-discard]")!.trigger("click");
    await settle();
    expect(wrapper.emitted("close")).toHaveLength(2);
  });

  it("marks the When and Only if boxes for problems of the trigger and the condition", async () => {
    const http = fakeMechanicsHttp();
    http.post.mockImplementation(async (url) => (url.endsWith("/check") ? { problems: ["trigger: Unknown.", "when: Unknown name 'foodValue'."] } : { value: 42 }));
    const { wrapper } = await mountForm({ http });

    await runCheck();

    expect(["when", "onlyIf", "then-0", "pace"].map((part) => isMarked(wrapper, part))).toEqual([true, true, false, false]);
    await open(wrapper, "when");
    expect(inDialog("when", "[data-test=mechanic-trigger] .v-messages").text()).toBe("Unknown.");
  });
});

describe("MechanicForm save", () => {
  it("saves the rule as the manager takes it, and says which was saved", async () => {
    const { wrapper, http } = await mountForm();
    await wrapper.get("[data-test=mechanic-edit-identity]").trigger("click");
    await settle();
    await inputIn("identity", "Name (Portuguese)").get("input").setValue("Comida em dobro");
    await runCheck();

    await saveButton(wrapper).trigger("click");
    await settle();

    const [[url, credential, body]] = callsTo(http.put, "/double-food");
    expect([url, credential]).toEqual([`${MECHANICS_URL}/double-food`, "admin-key"]);
    expect(body).toMatchObject({ id: "double-food", version: 3, nameEn: "Double food", namePt: "Comida em dobro", effects: [{ effect: "GiveMass", target: "Self", amount: "foodValue" }] });
    expect((wrapper.emitted("saved")?.[0]?.[0] as RuleMechanic).namePt).toBe("Comida em dobro");
  });

  it("shows the problems of a refused save on their box and field", async () => {
    const http = fakeMechanicsHttp();
    http.put.mockRejectedValueOnce(mechanicFailure(400, { problems: ["chance: Must be 0 to 1."] }));
    const { wrapper } = await mountForm({ http });
    await runCheck();

    await saveButton(wrapper).trigger("click");
    await settle();

    expect(wrapper.get("[data-test=mechanic-outcome]").text()).toBe("The server found problems.");
    expect(isMarked(wrapper, "pace")).toBe(true);
    await open(wrapper, "pace");
    expect(inDialog("pace", "[data-test=mechanic-chance]").text()).toContain("Must be 0 to 1.");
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
    expect(bodyFind("[data-test=mechanic-delete-dialog]")?.text()).toContain('Remove the mechanic "Double food"? It is Live now and stops wherever it runs. This cannot be undone.');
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

  it("opens the identity first with the id to type, has nothing to delete, and starts with one effect", async () => {
    const { wrapper } = await fresh();

    expect(wrapper.text()).toContain("New mechanic");
    expect(dialog("identity")!.find(".v-card-title").text()).toBe("Name and description");
    expect((inDialog("identity", "[data-test=mechanic-id] input").element as HTMLInputElement).disabled).toBe(false);
    expect(wrapper.find("[data-test=mechanic-delete]").exists()).toBe(false);
    expect(summaryOf(wrapper, "then-0")).toBe("Give mass · 1");
    expect(wrapper.get("[data-test=mechanic-header-id]").text()).toBe("rule");
  });

  it.each([
    ["X!", "Use 2 to 40 small letters, digits or dashes."],
    ["boost-tax", "Another mechanic already has this id."],
  ])("refuses the id %s, marks the identity, and keeps Save closed", async (id, message) => {
    const { wrapper } = await fresh();
    await runCheck();

    await inDialog("identity", "[data-test=mechanic-id] input").setValue(id);
    await runCheck();

    expect(inDialog("identity", "[data-test=mechanic-id] .v-messages").text()).toBe(message);
    expect(wrapper.get("[data-test=mechanic-edit-identity]").attributes("data-problem")).toBe("true");
    expect(canSave(wrapper)).toBe(false);
  });

  it("adds an effect with +, opens it, and stops at the most a rule takes", async () => {
    const { wrapper } = await fresh();
    await bodyFind("[data-test=chain-done-identity]")!.trigger("click");
    await settle();

    await wrapper.get("[data-test=mechanic-add-effect]").trigger("click");
    await settle();

    expect(boxes(wrapper).map((entry) => entry.attributes("data-test"))).toEqual(["chain-box-when", "chain-box-onlyIf", "chain-box-then-0", "chain-box-then-1", "chain-box-pace"]);
    expect(dialog("then")!.find(".v-card-title").text()).toBe("Then 2");
    expect(inDialog("then", "[data-test=mechanic-effect-1]").exists()).toBe(true);
    expect(wrapper.get("[data-test=mechanic-add-effect]").attributes("disabled")).toBeDefined();
  });

  it("removes an effect from its dialog, closing it, down to the fewest", async () => {
    const { wrapper } = await fresh();
    await bodyFind("[data-test=chain-done-identity]")!.trigger("click");
    await settle();
    await open(wrapper, "then-0");
    expect(inDialog("then", "[data-test=mechanic-effect-remove-0]").attributes("disabled")).toBeDefined();
    await bodyFind("[data-test=chain-done-then]")!.trigger("click");
    await settle();

    await wrapper.get("[data-test=mechanic-add-effect]").trigger("click");
    await settle();
    await inDialog("then", "[data-test=mechanic-effect-remove-1]").trigger("click");
    await settle();

    expect(wrapper.find("[data-test=chain-box-then-1]").exists()).toBe(false);
    expect(dialog("then")).toBeNull();
    expect(wrapper.get("[data-test=mechanic-add-effect]").attributes("disabled")).toBeUndefined();
  });

  it("asks every few seconds, in Pace, once the trigger is Tick", async () => {
    const { wrapper } = await fresh();
    await bodyFind("[data-test=chain-done-identity]")!.trigger("click");
    await settle();

    await open(wrapper, "when");
    await inDialog("when", "[data-test=mechanic-trigger] .v-field").trigger("click");
    await settle();
    const tick = bodyFindAll(".v-list-item").find((item) => item.text() === "Every few seconds")!;
    await tick.trigger("click");
    await settle();

    expect(summaryOf(wrapper, "when")).toBe("Every few seconds");
    expect(summaryOf(wrapper, "pace")).toContain("every 30s");
    await open(wrapper, "pace");
    expect((inDialog("pace", "[data-test=mechanic-every] input").element as HTMLInputElement).value).toBe("30");
  });
});

describe("MechanicForm condition calculator", () => {
  it("runs the condition, edited as an expression, on the server with the trigger's inputs and shows the result", async () => {
    const { wrapper, http } = await mountForm();
    await open(wrapper, "onlyIf");
    await inDialog("onlyIf", "[data-test=condition-edit-as-expression]").trigger("click");
    await settle();

    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);
    await settle();

    const runs = callsTo(http.post, "/evaluate");
    expect(runs.length).toBeGreaterThan(0);
    expect(runs[0][2]).toMatchObject({ trigger: "Eat", expression: "foodValue > 1" });
    expect(inDialog("onlyIf", "[data-test=condition-expression] [data-test=formula-output]").text()).toBe("Result42");
  });

  it("sums up a condition the builder cannot show as the expression itself", async () => {
    const { wrapper } = await mountForm({ rule: { ...rule("double-food"), when: "foodValue / 2 > 1" } });

    expect(summaryOf(wrapper, "onlyIf")).toBe("foodValue / 2 > 1");
  });
});
