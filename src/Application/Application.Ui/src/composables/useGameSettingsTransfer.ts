import axios from "axios";
import { shallowRef, type Ref } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { exportFileName, planOf, presetsOf, readExport, type ExportReadError, type PresetSummary, type TransferPlan } from "@/game/rulesTransfer";
import { adminHeaders, isRejected } from "./adminAuth";
import { call, errorsOf, type CheckAnswer, type Failure, type SettingChange, type SettingError, type SettingsRevision, type SettingsSchema, type SettingsState, type SettingValue } from "./useGameSettings";

/** What a preset apply or an import answers when saved: the settings as a PATCH answers, and the keys left out. */
export type TransferAnswer = SettingsState & { skipped?: SettingError[] };

/** The routes of presets, export and import (Controllers/AdminGameSettingsTransferController.cs). A failure carries `status` and `body`. */
export interface GameSettingsTransferHttp {
  presets(url: string, credential: string): Promise<unknown>;
  preset(url: string, credential: string): Promise<{ values?: Record<string, unknown> }>;
  savePreset(url: string, credential: string, body: { name: string; replace: boolean }): Promise<unknown>;
  deletePreset(url: string, credential: string): Promise<unknown>;
  applyPreset(url: string, credential: string, body: { expectedRevision: SettingsRevision | null }): Promise<TransferAnswer>;
  exportSettings(url: string, credential: string): Promise<unknown>;
  importSettings(url: string, credential: string, body: Record<string, unknown>): Promise<TransferAnswer>;
  check(url: string, credential: string, body: { changes: SettingChange[] }): Promise<CheckAnswer>;
}

const axiosHttp: GameSettingsTransferHttp = {
  presets: (url, credential) => call(() => axios.get(url, { headers: adminHeaders(credential) })),
  preset: (url, credential) => call(() => axios.get(url, { headers: adminHeaders(credential) })),
  savePreset: (url, credential, body) => call(() => axios.post(url, body, { headers: adminHeaders(credential) })),
  deletePreset: (url, credential) => call(() => axios.delete(url, { headers: adminHeaders(credential) })),
  applyPreset: (url, credential, body) => call(() => axios.post<TransferAnswer>(url, body, { headers: adminHeaders(credential) })),
  exportSettings: (url, credential) => call(() => axios.get(url, { headers: adminHeaders(credential) })),
  importSettings: (url, credential, body) => call(() => axios.post<TransferAnswer>(url, body, { headers: adminHeaders(credential) })),
  check: (url, credential, body) => call(() => axios.post<CheckAnswer>(url, body, { headers: adminHeaders(credential) })),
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

/** The part of the Rules tab's settings that presets, export and import read and update. */
export interface TransferSettings {
  schema: Ref<SettingsSchema | null>;
  values: Ref<Record<string, SettingValue>>;
  revision: Ref<SettingsRevision | null>;
  credential(): string | null;
  /** Takes the settings a preset apply or an import saved. */
  accept(state: SettingsState): void;
  /** Reads the settings again (someone else saved first). */
  poll(): Promise<void>;
}

export interface UseGameSettingsTransferOptions {
  managerUrl?: string;
  http?: GameSettingsTransferHttp;
  download?: (name: string, text: string) => void;
  now?: () => Date;
}

/**
 * `unavailable`, `invalidKey`, `revisionChanged` (someone else saved first), `presetsNotKept`, `unknownPreset`, or `invalid` (the server refused the
 * values or the name; its reasons in `messages`).
 */
export type TransferError = "unavailable" | "invalidKey" | "ownerOnly" | "revisionChanged" | "presetsNotKept" | "unknownPreset" | "invalid";

export type SaveOutcome = "saved" | "exists" | "invalid" | "failed";

/** What a preset apply or an import did: the keys the server left out. */
export interface TransferDone {
  skipped: string[];
}

const keysOf = (skipped: SettingError[] | undefined) => (Array.isArray(skipped) ? skipped.map((entry) => entry.key) : []);
const withKeys = (errors: SettingError[]) => errors.map((entry) => (entry.key ? `${entry.key}: ${entry.message}` : entry.message));

/**
 * Presets, export and import of the game settings for the Rules tab (docs/GAME_SETTINGS.md). A preset apply and an import are planned first
 * (what changes, from the preset's values or the file, checked by the server's check route; keys that are no setting are skipped) and then
 * sent as one change on the revision the page has, as a save is.
 */
export function useGameSettingsTransfer(settings: TransferSettings, options: UseGameSettingsTransferOptions = {}) {
  const base = `${(options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "")}/admin/gameplay`;
  const http = options.http ?? axiosHttp;
  const download = options.download ?? browserDownload;
  const now = options.now ?? (() => new Date());

  const presets = shallowRef<PresetSummary[]>([]);
  /** False when the manager keeps no presets (no table), with its reason in `note`. */
  const stored = shallowRef(true);
  const note = shallowRef<string | null>(null);
  const busy = shallowRef(false);
  const error = shallowRef<TransferError | null>(null);
  /** The server's reasons for `invalid`. */
  const messages = shallowRef<string[]>([]);
  /** The file read by the last import plan, sent as it is when imported. */
  let importDocument: Record<string, unknown> | null = null;

  const presetUrl = (name: string) => `${base}/presets/${encodeURIComponent(name)}`;

  function clear() {
    error.value = null;
    messages.value = [];
  }

  /** Notes why a call failed; a 409 on a revision reads the settings again. */
  async function failWith(failure: unknown) {
    const { status, body } = failure as Failure;
    const code = (body as { error?: unknown } | null)?.error;
    if (status === 403 && code === "ownerOnly") error.value = "ownerOnly";
    else if (isRejected(status)) error.value = "invalidKey";
    else if (status === 409 && code === "revisionChanged") {
      error.value = "revisionChanged";
      await settings.poll();
    } else if (status === 404) error.value = "unknownPreset";
    else if (status === 503) error.value = "presetsNotKept";
    else if (status === 400) {
      error.value = "invalid";
      messages.value = withKeys(errorsOf(body));
    } else error.value = "unavailable";
  }

  /** Runs a call with the credential, noting a failure. Null when there is no credential or it failed. */
  async function run<T>(request: (who: string) => Promise<T>): Promise<T | null> {
    const who = settings.credential();
    if (!who) return null;
    busy.value = true;
    clear();
    try {
      return await request(who);
    } catch (failure) {
      await failWith(failure);
      return null;
    } finally {
      busy.value = false;
    }
  }

  async function loadPresets(): Promise<void> {
    const answer = await run((who) => http.presets(`${base}/presets`, who));
    if (answer === null) return;
    const body = answer as { stored?: unknown; note?: unknown };
    stored.value = body.stored !== false;
    note.value = typeof body.note === "string" ? body.note : null;
    presets.value = presetsOf(answer);
  }

  /** The plan of a set of values, with what the server's check says of the values that change. */
  async function plan(values: Record<string, unknown>, who: string): Promise<TransferPlan> {
    const planned = planOf(values, settings.schema.value?.settings ?? [], settings.values.value);
    if (planned.changes.length === 0) return planned;
    const changes = planned.changes.map((change) => ({ key: change.key, value: change.to as SettingValue }));
    try {
      return { ...planned, errors: errorsOf(await http.check(`${base}/settings/check`, who, { changes })) };
    } catch (failure) {
      if ((failure as Failure).status === 400) return { ...planned, errors: errorsOf((failure as Failure).body) };
      throw failure;
    }
  }

  /** What applying the preset would change; null when it could not be read. */
  const planPreset = (name: string): Promise<TransferPlan | null> =>
    run(async (who) => plan((await http.preset(presetUrl(name), who)).values ?? {}, who));

  function done(answer: TransferAnswer | null): TransferDone | null {
    if (!answer) return null;
    settings.accept(answer);
    return { skipped: keysOf(answer.skipped) };
  }

  /** Applies the preset as one change on the revision the page has. */
  const applyPreset = async (name: string): Promise<TransferDone | null> =>
    done(await run((who) => http.applyPreset(`${presetUrl(name)}/apply`, who, { expectedRevision: settings.revision.value })));

  /** Saves the values in force as a preset; `exists` when one has that name and `replace` is not set. */
  async function savePreset(name: string, replace: boolean): Promise<SaveOutcome> {
    let outcome: SaveOutcome = "failed";
    const answer = await run(async (who) => {
      try {
        return await http.savePreset(`${base}/presets`, who, { name: name.trim(), replace });
      } catch (failure) {
        const { status, body } = failure as Failure;
        if (status === 409) {
          outcome = "exists";
          return null;
        }
        if (status === 400) {
          outcome = "invalid";
          error.value = "invalid";
          messages.value = errorsOf(body).map((entry) => entry.message);
          return null;
        }
        throw failure;
      }
    });
    if (answer === null) return outcome;
    await loadPresets();
    return "saved";
  }

  async function deletePreset(name: string): Promise<boolean> {
    const answer = await run(async (who) => {
      await http.deletePreset(presetUrl(name), who);
      return true;
    });
    if (answer) await loadPresets();
    return answer === true;
  }

  /** Downloads every value the reader may see as `game-settings-<date>.json`. */
  async function exportSettings(): Promise<boolean> {
    const answer = await run((who) => http.exportSettings(`${base}/export`, who));
    if (answer === null) return false;
    download(exportFileName(now()), JSON.stringify(answer, null, 2));
    return true;
  }

  /** Reads a file and plans its import; what is wrong with the file when it is no export. */
  async function planImport(text: string): Promise<TransferPlan | { error: ExportReadError } | null> {
    importDocument = null;
    clear();
    const read = readExport(text);
    if ("error" in read) return read;
    const planned = await run((who) => plan(read.values, who));
    if (planned) importDocument = read.document;
    return planned;
  }

  /** Imports the file last planned as one change on the revision the page has. */
  async function applyImport(): Promise<TransferDone | null> {
    const document = importDocument;
    if (!document) return null;
    const answer = done(await run((who) => http.importSettings(`${base}/import`, who, { ...document, expectedRevision: settings.revision.value })));
    if (answer) importDocument = null;
    return answer;
  }

  return { presets, stored, note, busy, error, messages, clear, loadPresets, planPreset, applyPreset, savePreset, deletePreset, exportSettings, planImport, applyImport };
}

export type GameSettingsTransfer = ReturnType<typeof useGameSettingsTransfer>;
