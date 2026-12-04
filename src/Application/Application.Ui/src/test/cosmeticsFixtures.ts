import { vi } from "vitest";
import { defineComponent, h, type PropType } from "vue";
import { useAdminCosmetics, type AdminCosmetic, type CosmeticsHttp, type CosmeticsPayload, type SampleDay } from "@/composables/useAdminCosmetics";
import type { Cosmetic } from "@/render/cosmetics";

/**
 * Data and a fake manager for the specs of the Cosmetics tab (CosmeticsEditor). `fakeCosmeticsHttp` stands in for the `/admin/cosmetics` routes
 * at the composable's `http` option.
 */
export const COSMETICS_URL = "http://manager.test/admin/cosmetics";

/**
 * Four cosmetics: a built-in skin with the site's name, a glow an admin made (out of the shop), a skin an achievement gives, and a trail the
 * manager made for a day, with one copy.
 */
export function adminCosmetics(): AdminCosmetic[] {
  return [
    { id: "skin-crimson", kind: "skin", price: 100, colors: ["#cc2233"], step: 1, enabled: true, names: {} },
    { id: "glow-sun", kind: "glow", price: 250, colors: ["#ffcc00", "#ff8800"], step: 1, enabled: false, names: { en: "Sun", pt: "Sol" } },
    { id: "skin-gold", kind: "skin", price: 0, colors: ["#ffd700"], step: 2, enabled: true, names: { en: "Gold" }, unlockedBy: "first-blood", style: "gradient" },
    { id: "drop-comet", kind: "trail", price: 500, colors: ["#88ccff"], step: 1, enabled: true, names: { en: "Comet" }, until: "2026-12-05T00:00:00Z", unique: true },
  ];
}

/** What the manager would make on the days asked for. */
export const sampleDays: SampleDay[] = [
  {
    day: "2026-12-03",
    cosmetics: [
      { id: "drop-a", kind: "glow", price: 300, colors: ["#aaff00"], step: 1, enabled: true, names: { en: "Lime spark" } },
      { id: "drop-b", kind: "skin", price: 900, colors: ["#ff00aa"], step: 1, enabled: true, names: { en: "Neon" }, unique: true },
    ],
  },
];

/** What `GET /admin/cosmetics` answers: the list, the kinds, their styles, the daily drops on, writable. */
export function cosmeticsPayload(overrides: Partial<CosmeticsPayload> = {}): CosmeticsPayload {
  return {
    cosmetics: adminCosmetics(),
    kinds: ["skin", "glow", "background", "eyes", "trail", "burst", "music"],
    styles: { skin: ["flow", "gradient"], music: ["calm", "playful"] },
    drops: { enabled: true, perDay: 3, hours: 48, unique: true },
    writable: true,
    ...overrides,
  };
}

/** A failed call as the composable's http makes it: the HTTP status and the manager's error code. */
export const cosmeticsFailure = (status: number, serverMessage?: string) => Object.assign(new Error(`HTTP ${status}`), { status, serverMessage });

/** The cosmetics routes: the list, the samples, save and remove. */
export function fakeCosmeticsHttp(payload: CosmeticsPayload = cosmeticsPayload()) {
  const http = {
    get: vi.fn<[string, string], Promise<CosmeticsPayload>>(async (url) => (url.includes("/samples") ? ({ days: sampleDays } as unknown as CosmeticsPayload) : payload)),
    put: vi.fn<[string, string, unknown], Promise<void>>(async () => undefined),
    delete: vi.fn<[string, string], Promise<void>>(async () => undefined),
  };
  return http satisfies CosmeticsHttp;
}

/** A real `useAdminCosmetics` on the fake routes, signed in with an admin key. */
export function fakeAdminCosmetics(http = fakeCosmeticsHttp()) {
  const cosmetics = useAdminCosmetics({ managerUrl: "http://manager.test", http, storage: { getItem: () => "admin-key", setItem: () => {}, removeItem: () => {} } });
  return { cosmetics, http };
}

/** Stands in for CosmeticPreview, which draws on a canvas jsdom has not got: says which cosmetic it would draw, with its colours and style. */
export const CosmeticPreviewStub = defineComponent({
  name: "CosmeticPreview",
  props: { cosmetic: { type: Object as PropType<Cosmetic>, required: true } },
  setup: (props) => () =>
    h("div", { "data-test": "cosmetic-preview", "data-id": props.cosmetic.id, "data-colors": props.cosmetic.colors.join(","), "data-style": props.cosmetic.style ?? "" }),
});
