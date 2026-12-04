import { vi } from "vitest";
import { shallowRef } from "vue";
import type { CheckAnswer, SettingsSchema, SettingsState } from "@/composables/useGameSettings";
import { useGameSettingsTransfer, type GameSettingsTransferHttp, type TransferAnswer } from "@/composables/useGameSettingsTransfer";
import { EXPORT_FORMAT, EXPORT_VERSION } from "@/game/rulesTransfer";

/**
 * Data and fake servers for the specs of the Rules tab (src/components/admin/rules). The transfer fakes stand in for the manager's routes
 * at the composable's `http` option, so it runs as in the site and the specs see what it sends. RulesEditor.spec.ts, whose composables get
 * no options, fakes axios instead (src/test/fakeAxios.ts).
 */

/** Two categories the locale has names for, a setting with a locale label, an owner-only one, and an advanced one. */
export const rulesSchema: SettingsSchema = {
  categories: ["Coins", "Movement"],
  settings: [
    { key: "coins.daily", category: "Coins", label: "Daily coins (server)", type: "integer", min: 0, max: 100, unit: "coins", applies: "live", default: 20 },
    {
      key: "coins.ownerBonus",
      category: "Coins",
      label: "Owner bonus",
      labelPt: "Bônus do dono",
      description: "Only the owner sees this.",
      descriptionPt: "Só o dono vê isto.",
      type: "integer",
      applies: "nextLife",
      default: 0,
    },
    { key: "coins.serverOnly", category: "Coins", label: "Server only label", type: "boolean", applies: "live", default: false },
    { key: "movement.turnRate", category: "Movement", label: "Turn rate", type: "number", min: 1, max: 10, applies: "live", default: 4 },
    { key: "movement.hidden", category: "Movement", label: "Hidden knob", type: "number", applies: "restart", default: 1, advanced: true },
  ],
};

export const rulesState = (values: Record<string, number | boolean | string> = {}, revision = 7): SettingsState => ({
  revision,
  values: { "coins.daily": 20, "coins.ownerBonus": 0, "coins.serverOnly": false, "movement.turnRate": 4, "movement.hidden": 1, ...values },
  defaults: { "coins.daily": 20, "coins.ownerBonus": 0, "coins.serverOnly": false, "movement.turnRate": 4, "movement.hidden": 1 },
});

/** A failed call as the composables' `call` makes it: the HTTP status and the body the server answered with. */
export const failure = (status: number, body: unknown = null) => Object.assign(new Error(`HTTP ${status}`), { status, body });

/** The manager's presets, export and import routes. */
export function fakeTransferHttp(options: { presetValues?: Record<string, unknown>; check?: CheckAnswer } = {}) {
  const saved: TransferAnswer = rulesState({ "coins.daily": 30 }, 8);
  return {
    presets: vi.fn(async () => ({ stored: true, presets: [{ name: "Calm", createdBy: "Ana#0001", createdAt: "2026-11-20T10:00:00Z", settings: 2 }] })),
    preset: vi.fn(async () => ({ values: options.presetValues ?? { "coins.daily": 30, "no.such.key": 1 } })),
    savePreset: vi.fn<Parameters<GameSettingsTransferHttp["savePreset"]>, Promise<unknown>>(async () => ({})),
    deletePreset: vi.fn(async () => undefined),
    applyPreset: vi.fn(async () => saved),
    exportSettings: vi.fn(async () => ({ format: EXPORT_FORMAT, version: EXPORT_VERSION, values: { "coins.daily": 20 } })),
    importSettings: vi.fn(async () => saved),
    check: vi.fn(async () => options.check ?? { errors: [] }),
  } satisfies GameSettingsTransferHttp;
}

/** The settings part a transfer reads and updates, signed in, at the state given. */
export function transferSettings(schema: SettingsSchema = rulesSchema, state: SettingsState = rulesState()) {
  return {
    schema: shallowRef<SettingsSchema | null>(schema),
    values: shallowRef(state.values),
    revision: shallowRef<SettingsState["revision"] | null>(state.revision),
    credential: () => "admin-key",
    accept: vi.fn(),
    poll: vi.fn(async () => {}),
  };
}

/** A real presets, export and import composable on fake routes. */
export function fakeTransfer(http = fakeTransferHttp(), settings = transferSettings()) {
  const download = vi.fn();
  const transfer = useGameSettingsTransfer(settings, { managerUrl: "http://manager.test", http, download });
  return { transfer, http, settings, download };
}

/** The text of an export file of these values. */
export const exportFile = (values: Record<string, unknown>) => JSON.stringify({ format: EXPORT_FORMAT, version: EXPORT_VERSION, values });
