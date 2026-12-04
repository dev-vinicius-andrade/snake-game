import { vi } from "vitest";
import { useRuleMechanics, type RuleMechanicsHttp } from "@/composables/useRuleMechanics";

/**
 * Data and a fake manager for the specs of the Mechanics tab (src/components/admin/mechanics). The fake stands in for the routes of
 * `/admin/rule-mechanics` at the composable's `http` option, so `useRuleMechanics` runs as in the site and the specs see what it sends.
 */
export const MECHANICS_URL = "http://manager.test/admin/rule-mechanics";

/** What the manager answers in `options`: three triggers, four effects with their fields, two power-up kinds. */
export const mechanicOptions = {
  triggers: [
    { name: "Eat", inputs: [{ name: "foodValue", min: 0, max: 20 }] },
    { name: "Tick", inputs: [] },
    { name: "Boost", inputs: [{ name: "massSpent", min: 0, max: 100 }] },
  ],
  commonInputs: [{ name: "mass", min: 0, max: 5000 }],
  effects: [
    { name: "GiveMass", fields: ["amount"] },
    { name: "TakeMass", fields: ["amount", "canKill"] },
    { name: "GiveCoins", fields: ["amount"] },
    { name: "PowerUp", fields: ["kind", "seconds"] },
  ],
  targets: ["Self", "Other"],
  statuses: ["Off", "Trial", "Live"],
  powerUpKinds: ["ExtraShots", "BoostSpeed"],
  settingInputs: [],
  limits: { maxRules: 30, minEffects: 1, maxEffects: 2 },
};

/** The rules of the list, as the manager answers them. */
export const mechanicRules = [
  {
    id: "double-food",
    status: "Live",
    version: 3,
    nameEn: "Double food",
    namePt: "Comida dupla",
    trigger: "Eat",
    when: "foodValue > 1",
    chance: 1,
    cooldownSeconds: 0,
    mostPerLife: 100,
    effects: [{ effect: "GiveMass", target: "Self", amount: "foodValue" }],
  },
  {
    id: "tick-bonus",
    status: "Trial",
    version: 1,
    trigger: "Tick",
    everySeconds: 30,
    chance: 0.5,
    cooldownSeconds: 10,
    mostPerLife: 5,
    effects: [
      { effect: "GiveCoins", target: "Self", amount: "1" },
      { effect: "PowerUp", target: "Self", kind: "ExtraShots", seconds: "3" },
    ],
  },
  {
    id: "boost-tax",
    status: "Off",
    version: 2,
    nameEn: "Boost tax",
    trigger: "Boost",
    chance: 1,
    cooldownSeconds: 0,
    mostPerLife: 1000,
    effects: [{ effect: "TakeMass", target: "Self", amount: "massSpent / 2", canKill: false }],
  },
];

/** A failed call as the composable's http makes it: the HTTP status and what the server answered. */
export const mechanicFailure = (status: number, data: unknown = null) => Object.assign(new Error(`HTTP ${status}`), { status, data });

/** The manager's rule mechanics routes: the list, check (no problems unless told), evaluate (always 42), save, status and delete. */
export function fakeMechanicsHttp(rules: unknown[] = mechanicRules, options: unknown = mechanicOptions) {
  const http = {
    get: vi.fn<[string, string], Promise<unknown>>(async () => ({ rules, options })),
    put: vi.fn<[string, string, unknown], Promise<unknown>>(async (url, _credential, body) => (url.endsWith("/status") ? {} : { rule: body })),
    post: vi.fn<[string, string, unknown?], Promise<unknown>>(async (url) => (url.endsWith("/check") ? { problems: [] } : { value: 42 })),
    delete: vi.fn<[string, string], Promise<void>>(async () => undefined),
  };
  return http satisfies RuleMechanicsHttp;
}

/** The requests the fake got at a url that ends with this, oldest first. */
export const callsTo = (fn: ReturnType<typeof vi.fn>, ending: string) => fn.mock.calls.filter(([url]) => String(url).endsWith(ending));

/** A real `useRuleMechanics` on the fake routes, signed in with an admin key. */
export function fakeMechanics(http = fakeMechanicsHttp()) {
  const mechanics = useRuleMechanics({ managerUrl: "http://manager.test", http, storage: { getItem: () => "admin-key", setItem: () => {}, removeItem: () => {} } });
  return { mechanics, http };
}
