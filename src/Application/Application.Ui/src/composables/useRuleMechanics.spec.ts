import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { RuleMechanic } from "@/game/ruleMechanics";
import { ADMIN_KEY_STORAGE_KEY } from "./useAdminRooms";
import { RULE_CHECK_DELAY_MS, ruleOutcomeOf, useRuleCheck, useRuleMechanics, type RuleMechanicsHttp } from "./useRuleMechanics";

const BASE = "http://manager.test/admin/rule-mechanics";

const failure = (status: number, data?: unknown) => Object.assign(new Error("failed"), { status, data });

const rule = (): RuleMechanic => ({
  id: "giant-slayer",
  status: "Trial",
  version: 1,
  nameEn: "Giant slayer",
  trigger: "Kill",
  when: "otherMass >= 2 * mass",
  chance: 1,
  cooldownSeconds: 10,
  mostPerLife: 1000,
  everySeconds: null,
  effects: [{ effect: "PowerUp", target: "Self", kind: "BoostSpeed", seconds: "3", amount: "2", canKill: false, headsToo: false }],
});

const options = {
  triggers: [{ name: "Kill", inputs: [{ name: "otherMass", min: 0, max: 100000 }] }],
  commonInputs: [{ name: "mass", min: 0, max: 100000 }],
  effects: [{ name: "PowerUp", fields: ["kind", "seconds", "amount"] }],
  targets: ["Self", "Other"],
  statuses: ["Off", "Trial", "Live"],
  powerUpKinds: ["BoostSpeed"],
  settingInputs: ["shotCostMass"],
  limits: { maxEffects: 4 },
};

let http: { get: ReturnType<typeof vi.fn>; put: ReturnType<typeof vi.fn>; post: ReturnType<typeof vi.fn>; delete: ReturnType<typeof vi.fn> };
let stored: Record<string, string>;

function make() {
  const storage = {
    getItem: (key: string) => stored[key] ?? null,
    setItem: (key: string, value: string) => void (stored[key] = value),
    removeItem: (key: string) => void delete stored[key],
  };
  return useRuleMechanics({ managerUrl: "http://manager.test/", http: http as unknown as RuleMechanicsHttp, storage });
}

beforeEach(() => {
  stored = { [ADMIN_KEY_STORAGE_KEY]: "secret" };
  http = {
    get: vi.fn(async () => ({ rules: [rule(), { id: "broken" }], options })),
    put: vi.fn(async (_url: string, _key: string, body: unknown) => ({ rule: body })),
    post: vi.fn(async () => ({ problems: [] })),
    delete: vi.fn(async () => undefined),
  };
});

describe("useRuleMechanics", () => {
  it("loads the rules and the options, skipping what is not a rule", async () => {
    const mechanics = make();
    await mechanics.load();

    expect(http.get).toHaveBeenCalledWith(BASE, "secret");
    expect(mechanics.status.value).toBe("ready");
    expect(mechanics.rules.value.map((entry) => entry.id)).toEqual(["giant-slayer"]);
    expect(mechanics.options.value.triggers[0].name).toBe("Kill");
    expect(mechanics.options.value.settingInputs).toEqual(["shotCostMass"]);
  });

  it("does nothing without a key, and signs out when the key is refused", async () => {
    stored = {};
    await make().load();
    expect(http.get).not.toHaveBeenCalled();

    stored = { [ADMIN_KEY_STORAGE_KEY]: "secret" };
    http.get.mockRejectedValue(failure(401));
    const mechanics = make();
    await mechanics.load();
    expect(mechanics.status.value).toBe("signedOut");
  });

  it("checks a rule without saving it", async () => {
    http.post.mockResolvedValue({ problems: ["when: unknown name 'foo'", 3] });
    const mechanics = make();
    await mechanics.load();
    const answer = await mechanics.check(rule());

    expect(http.post).toHaveBeenCalledWith(`${BASE}/check`, "secret", expect.objectContaining({ id: "giant-slayer", trigger: "Kill" }));
    expect(answer).toEqual({ outcome: "done", problems: ["when: unknown name 'foo'"] });
    expect(http.put).not.toHaveBeenCalled();
  });

  it("saves to the rule's id and loads the list again", async () => {
    const mechanics = make();
    await mechanics.load();
    const result = await mechanics.save(rule());

    expect(http.put).toHaveBeenCalledWith(`${BASE}/giant-slayer`, "secret", expect.objectContaining({ id: "giant-slayer", version: 1 }));
    expect(result.outcome).toBe("done");
    expect(result.rule?.id).toBe("giant-slayer");
    expect(http.get).toHaveBeenCalledTimes(2);
  });

  it("gives the problems of a refused save, and says when someone else changed it first (409)", async () => {
    const mechanics = make();
    http.put.mockRejectedValueOnce(failure(400, { problems: ["effects[0].seconds: at most 120"] }));
    expect(await mechanics.save(rule())).toEqual({ outcome: "invalid", problems: ["effects[0].seconds: at most 120"] });

    http.put.mockRejectedValueOnce(failure(409, { problems: ["version: stale"] }));
    expect(await mechanics.save(rule())).toEqual({ outcome: "stale", problems: ["version: stale"] });
    expect(http.get).not.toHaveBeenCalled();
  });

  it("puts a rule Off, Trial or Live, and removes one", async () => {
    const mechanics = make();
    expect((await mechanics.setStatus("giant-slayer", "Live")).outcome).toBe("done");
    expect(http.put).toHaveBeenCalledWith(`${BASE}/giant-slayer/status`, "secret", { status: "Live" });

    expect((await mechanics.remove("giant-slayer")).outcome).toBe("done");
    expect(http.delete).toHaveBeenCalledWith(`${BASE}/giant-slayer`, "secret");

    http.delete.mockRejectedValueOnce(failure(404));
    expect((await mechanics.remove("giant-slayer")).outcome).toBe("notFound");
    expect(mechanics.error.value).toBe("notFound");
  });

  it("runs an expression for the calculator with the rule's trigger", async () => {
    http.post.mockResolvedValue({ value: 12 });
    const answer = await make().evaluate("Kill", { key: "when", expression: "otherMass / 2", inputs: { otherMass: 24 } });

    expect(http.post).toHaveBeenCalledWith(`${BASE}/evaluate`, "secret", { trigger: "Kill", expression: "otherMass / 2", inputs: { otherMass: 24 } });
    expect(answer).toEqual({ errors: [], outputs: [{ inputs: { otherMass: 24 }, output: 12 }] });
  });

  it("runs a sweep once per point, and gives a refused expression's problems as errors of the field", async () => {
    http.post.mockImplementation(async (_url: string, _key: string, body: { inputs: { mass: number } }) => ({ value: body.inputs.mass * 2 }));
    const swept = await make().evaluate("Eat", { key: "when", expression: "mass * 2", inputs: {}, sweep: { input: "mass", from: 0, to: 10, points: 3 } });
    expect(swept?.outputs.map((point) => point.output)).toEqual([0, 10, 20]);

    http.post.mockRejectedValue(failure(400, { problems: ["when: unknown name 'foo'"] }));
    const refused = await make().evaluate("Eat", { key: "when", expression: "foo", inputs: {} });
    expect(refused).toEqual({ errors: [{ key: "when", message: "when: unknown name 'foo'" }], outputs: [] });
  });

  it("escapes the id in the address", async () => {
    await make().remove("a/b");
    expect(http.delete).toHaveBeenCalledWith(`${BASE}/a%2Fb`, "secret");
  });
});

describe("ruleOutcomeOf", () => {
  it("reads what a failure means", () => {
    expect(ruleOutcomeOf(failure(401)).outcome).toBe("signedOut");
    expect(ruleOutcomeOf(failure(403)).outcome).toBe("signedOut");
    expect(ruleOutcomeOf(failure(400, { error: "bad body" }))).toEqual({ outcome: "invalid", problems: ["bad body"] });
    expect(ruleOutcomeOf(failure(404)).outcome).toBe("notFound");
    expect(ruleOutcomeOf(failure(409)).outcome).toBe("stale");
    expect(ruleOutcomeOf(failure(502)).outcome).toBe("serverUnreachable");
    expect(ruleOutcomeOf(new Error("network")).outcome).toBe("unavailable");
  });
});

describe("useRuleCheck", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it("checks a moment after the last change, once, and keeps the problems", async () => {
    const check = vi.fn(async () => ({ outcome: "done" as const, problems: ["when: bad"] }));
    const checker = useRuleCheck(check);

    checker.schedule(rule());
    checker.schedule({ ...rule(), when: "mass > 1" });
    expect(checker.checking.value).toBe(true);
    await vi.advanceTimersByTimeAsync(RULE_CHECK_DELAY_MS - 1);
    expect(check).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1);

    expect(check).toHaveBeenCalledTimes(1);
    expect(check).toHaveBeenCalledWith(expect.objectContaining({ when: "mass > 1" }));
    expect(checker.problems.value).toEqual(["when: bad"]);
    expect(checker.checking.value).toBe(false);
  });

  it("drops an answer a newer check overtook", async () => {
    let answer: (value: { outcome: "done"; problems: string[] }) => void = () => undefined;
    const check = vi
      .fn()
      .mockImplementationOnce(() => new Promise((resolve) => (answer = resolve)))
      .mockResolvedValueOnce({ outcome: "done", problems: [] });
    const checker = useRuleCheck(check);

    checker.schedule(rule());
    await vi.advanceTimersByTimeAsync(RULE_CHECK_DELAY_MS);
    checker.schedule({ ...rule(), when: "" });
    await vi.advanceTimersByTimeAsync(RULE_CHECK_DELAY_MS);
    answer({ outcome: "done", problems: ["when: old"] });
    await vi.advanceTimersByTimeAsync(0);

    expect(checker.problems.value).toEqual([]);
  });

  it("can be given the problems of a refused save", () => {
    const checker = useRuleCheck(vi.fn());
    checker.set(["effects[0].amount: too much"]);
    expect(checker.problems.value).toEqual(["effects[0].amount: too much"]);
  });
});
