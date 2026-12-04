import { vi } from "vitest";
import { useGameStyles, type GameStylesHttp, type StyleApplyAnswer } from "@/composables/useGameStyles";
import { stylesListOf } from "@/game/gameStyles";
import { rulesState, transferSettings } from "./rulesFixtures";

/**
 * Data and fake servers for the specs of the game styles of the Rules tab (RulesStyles, RulesStylesMenu, RulesStyleDialog; docs/GAME_STYLES.md).
 * The fakes stand in for the manager's styles routes at the composable's `http` option, so `useGameStyles` runs as in the site.
 */
export const STYLES_URL = "http://manager.test/admin/gameplay/styles";

/** One valid style with texts in both languages, one valid with English only, one the manager could not read. */
export const stylesListBody = {
  source: "owner/repo@main:game-styles",
  fetchedAt: "2026-12-03T12:00:00Z",
  stale: false,
  note: null,
  styles: [
    { id: "classic", name: { en: "Classic", pt: "Clássico" }, description: { en: "As it comes.", pt: "Como vem." }, valid: true, errors: [], sha: "s1" },
    { id: "big-maps", name: { en: "Big maps", pt: "" }, description: { en: "Rooms twice as wide.", pt: "" }, valid: true, errors: [], sha: "s2" },
    { id: "broken", name: { en: "", pt: "" }, description: { en: "", pt: "" }, valid: false, errors: [{ key: "", message: "The file is not JSON." }], sha: "s3" },
  ],
};

/** What showing `classic` answers: one setting changes, one rule mechanic goes, and the owner-only settings stay (the reader is no owner). */
export const classicView = (diff: Record<string, unknown> = {}) => ({
  style: stylesListBody.styles[0],
  diff: {
    revision: 7,
    settingsChanged: 1,
    settings: [{ key: "coins.daily", old: 20, new: 30 }],
    rulesAdded: ["double-food"],
    rulesRemoved: ["boost-tax"],
    rulesChanged: [],
    errors: [],
    ownerOnlyKept: false,
    ...diff,
  },
});

/** What showing `broken` answers. */
export const brokenView = () => ({
  style: stylesListBody.styles[2],
  diff: { revision: 7, settingsChanged: 0, settings: [], rulesAdded: [], rulesRemoved: [], rulesChanged: [], errors: [], ownerOnlyKept: false },
});

/** A failed call as `call` makes it: the HTTP status and the body the server answered with. */
export const styleFailure = (status: number, body: unknown = null) => Object.assign(new Error(`HTTP ${status}`), { status, body });

/** The manager's styles routes: the list, reading it again, one style (classic unless the id is broken), apply, export. */
export function fakeStylesHttp(list: unknown = stylesListBody) {
  const applied: StyleApplyAnswer = { ...rulesState({ "coins.daily": 30 }, 8), ruleMechanics: ["added double-food"] };
  return {
    list: vi.fn<[string, string], Promise<unknown>>(async () => list),
    refresh: vi.fn<[string, string], Promise<unknown>>(async () => list),
    style: vi.fn<[string, string], Promise<unknown>>(async (url) => (url.endsWith("/broken") ? brokenView() : classicView())),
    apply: vi.fn<Parameters<GameStylesHttp["apply"]>, Promise<StyleApplyAnswer>>(async () => applied),
    exportStyle: vi.fn<[string, string], Promise<string>>(async () => '{"id":"weekend"}'),
  } satisfies GameStylesHttp;
}

/** A real `useGameStyles` on the fake routes, with the settings of the Rules fixtures (revision 7, signed in). */
export function fakeStyles(http = fakeStylesHttp(), settings = transferSettings()) {
  const download = vi.fn();
  const styles = useGameStyles(settings, { managerUrl: "http://manager.test", http, download });
  return { styles, http, settings, download };
}

/** The list as the menu takes it. */
export const stylesList = (body: unknown = stylesListBody) => stylesListOf(body);
