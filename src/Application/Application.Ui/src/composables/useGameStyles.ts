import axios from "axios";
import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { styleFileName, stylesListOf, styleViewOf, type StyleExportRequest, type StylesList, type StyleView } from "@/game/gameStyles";
import { adminHeaders, isRejected } from "./adminAuth";
import { call, errorsOf, type Failure, type SettingsRevision } from "./useGameSettings";
import type { TransferAnswer, TransferSettings } from "./useGameSettingsTransfer";

/** What applying a style answers when saved: the settings as a PATCH answers, and one line per rule mechanic added, changed or removed. */
export type StyleApplyAnswer = TransferAnswer & { ruleMechanics?: string[] };

/** The routes of the game styles (Controllers/AdminGameStylesController.cs). A failure carries `status` and `body`. */
export interface GameStylesHttp {
  list(url: string, credential: string): Promise<unknown>;
  refresh(url: string, credential: string): Promise<unknown>;
  style(url: string, credential: string): Promise<unknown>;
  apply(url: string, credential: string, body: { expectedRevision: SettingsRevision | null; sha: string | null }): Promise<StyleApplyAnswer>;
  /** The style file's text, exactly as the manager wrote it. */
  exportStyle(url: string, credential: string): Promise<string>;
}

const axiosHttp: GameStylesHttp = {
  list: (url, credential) => call(() => axios.get(url, { headers: adminHeaders(credential) })),
  refresh: (url, credential) => call(() => axios.post(url, null, { headers: adminHeaders(credential) })),
  style: (url, credential) => call(() => axios.get(url, { headers: adminHeaders(credential) })),
  apply: (url, credential, body) => call(() => axios.post<StyleApplyAnswer>(url, body, { headers: adminHeaders(credential) })),
  exportStyle: (url, credential) =>
    call(() => axios.get<string>(url, { headers: adminHeaders(credential), responseType: "text", transformResponse: [(data: unknown) => data] })),
};

/** Hands the browser a text file to save. */
function browserDownload(name: string, text: string) {
  const url = URL.createObjectURL(new Blob([text], { type: "application/json" }));
  const link = document.createElement("a");
  link.href = url;
  link.download = name;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}

export interface UseGameStylesOptions {
  managerUrl?: string;
  http?: GameStylesHttp;
  download?: (name: string, text: string) => void;
}

/**
 * `unavailable`, `invalidKey`, `revisionChanged` (someone else saved first: the settings are read again), `unknownStyle`, `styleChanged` (the file changed on
 * GitHub since it was shown: the list is read again), or `invalid` (the server refused the style or the export; its reasons in `messages`).
 */
export type StyleError = "unavailable" | "invalidKey" | "revisionChanged" | "unknownStyle" | "styleChanged" | "invalid";

/** What applying a style did to the rule mechanics, one line each. */
export interface StyleApplied {
  ruleMechanics: string[];
}

/**
 * The game styles of the Rules tab (docs/GAME_STYLES.md): the list the manager read from GitHub (stale when GitHub did not answer since), one style with what
 * applying it would change, applying it as one change on the revision the page has (with the sha of the file shown, so a file changed since is refused),
 * reading the folder again, and the config in force downloaded as `<id>.json` to commit as a new style.
 */
export function useGameStyles(settings: TransferSettings, options: UseGameStylesOptions = {}) {
  const base = `${(options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "")}/admin/gameplay/styles`;
  const http = options.http ?? axiosHttp;
  const download = options.download ?? browserDownload;

  const list = shallowRef<StylesList | null>(null);
  const busy = shallowRef(false);
  const error = shallowRef<StyleError | null>(null);
  /** The server's reasons for `invalid`. */
  const messages = shallowRef<string[]>([]);

  const styleUrl = (id: string) => `${base}/${encodeURIComponent(id)}`;

  function clear() {
    error.value = null;
    messages.value = [];
  }

  /** Notes why a call failed; a 409 reads the settings (revision) or the list (file) again. */
  async function failWith(failure: unknown) {
    const { status, body } = failure as Failure;
    const code = (body as { error?: unknown } | null)?.error;
    if (isRejected(status)) error.value = "invalidKey";
    else if (status === 409 && code === "revisionChanged") {
      error.value = "revisionChanged";
      await settings.poll();
    } else if (status === 409 && code === "styleChanged") {
      error.value = "styleChanged";
      await load(true);
    } else if (status === 404) error.value = "unknownStyle";
    else if (status === 400) {
      error.value = "invalid";
      messages.value = errorsOf(body).map((entry) => (entry.key ? `${entry.key}: ${entry.message}` : entry.message));
    } else error.value = "unavailable";
  }

  /** Runs a call with the credential, noting a failure. Null when there is no credential or it failed. */
  async function run<T>(request: (who: string) => Promise<T>, keepError = false): Promise<T | null> {
    const who = settings.credential();
    if (!who) return null;
    busy.value = true;
    if (!keepError) clear();
    try {
      return await request(who);
    } catch (failure) {
      await failWith(failure);
      return null;
    } finally {
      busy.value = false;
    }
  }

  /** Reads the list (the manager's cache, or GitHub when it is old). With `keepError`, the error of the call that asked for it stays shown. */
  async function load(keepError = false): Promise<void> {
    const answer = await run((who) => http.list(base, who), keepError);
    if (answer !== null) list.value = stylesListOf(answer);
  }

  /** Reads the folder on GitHub again now. */
  async function refresh(): Promise<void> {
    const answer = await run((who) => http.refresh(`${base}/refresh`, who));
    if (answer !== null) list.value = stylesListOf(answer);
  }

  /** The style with what applying it would change; null when it could not be read. */
  async function show(id: string, keepError = false): Promise<StyleView | null> {
    const answer = await run((who) => http.style(styleUrl(id), who), keepError);
    return answer === null ? null : styleViewOf(answer);
  }

  /** Applies the style shown (its `sha`) as one change on the revision the page has. */
  async function apply(id: string, sha: string | null): Promise<StyleApplied | null> {
    const answer = await run((who) => http.apply(`${styleUrl(id)}/apply`, who, { expectedRevision: settings.revision.value, sha }));
    if (!answer) return null;
    settings.accept(answer);
    return { ruleMechanics: Array.isArray(answer.ruleMechanics) ? answer.ruleMechanics.filter((line) => typeof line === "string") : [] };
  }

  /** Downloads the config in force as the style file `<id>.json`. */
  async function exportStyle(request: StyleExportRequest): Promise<boolean> {
    const query = new URLSearchParams();
    query.set("id", request.id.trim());
    for (const key of ["nameEn", "namePt", "descriptionEn", "descriptionPt"] as const) if (request[key].trim()) query.set(key, request[key].trim());
    const text = await run((who) => http.exportStyle(`${base}/export?${query.toString()}`, who));
    if (text === null) return false;
    download(styleFileName(request.id.trim()), text);
    return true;
  }

  return { list, busy, error, messages, clear, load, refresh, show, apply, exportStyle };
}

export type GameStyles = ReturnType<typeof useGameStyles>;
