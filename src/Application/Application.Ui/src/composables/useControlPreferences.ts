import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import type { CameraPreferenceStorage } from "@/input/gaze/cameraPreference";
import type { FaceModePreference } from "@/input/gaze/faceModePreference";
import {
  applyPatch,
  browserPreferencesStorage,
  isDefault,
  loadPreferences,
  newerOf,
  parseRemote,
  savePreferences,
  sameChoices,
  steeringPatch,
  toSynced,
  withRemote,
  type ControlPreferences,
  type Patch,
  type PreferencesStorage,
  type Steering,
  type SyncedPreferences,
} from "@/input/controlPreferences";
import { axiosHttp, readStoredAccountToken, type AccountHttp, type AccountStorage } from "./useAccount";

/** Where the preferences are kept: only on this device (a guest, or the account cannot keep them right now), or also on the account. */
export type PreferencesPlace = "device" | "account";

export interface ControlPreferencesOptions {
  /** Where the preferences live on the device. Defaults to `localStorage`; null for none. */
  storage?: PreferencesStorage | null;
  managerUrl?: string;
  http?: AccountHttp;
  /** Where the device token is kept. Defaults to `localStorage`. */
  accountStorage?: AccountStorage;
  now?: () => number;
  /** How long after the last change the account is told. Changes that come close together are sent once. */
  uploadDelayMs?: number;
}

/**
 * The preferences of how the player plays: the one object, on the device, and for a signed-in player on the account too (docs/ACCOUNTS.md).
 *
 * - A change is saved on the device at once and sent to the account a moment later. The newer change wins, the device's or the account's.
 * - Signing in on a device with nothing of its own takes the account's preferences; a device that changed something later than the account keeps its own
 *   and sends them.
 * - Nothing here ever shows an error: with no account, no network or no table on the manager the preferences are simply the device's.
 */
export function createControlPreferences(options: ControlPreferencesOptions = {}) {
  const storage = options.storage === undefined ? browserPreferencesStorage() : options.storage;
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");
  const now = options.now ?? Date.now;
  const uploadDelayMs = options.uploadDelayMs ?? 800;
  const url = `${base}/accounts/me/preferences`;

  const preferences = shallowRef<ControlPreferences>(loadPreferences(storage).preferences);
  const place = shallowRef<PreferencesPlace>("device");

  let timer: ReturnType<typeof setTimeout> | null = null;
  let running: Promise<void> = Promise.resolve();
  /** The manager answered that it cannot keep them (no table): stop asking until the page is loaded again. */
  let accountDown = false;
  let syncedFor: string | null = null;

  const token = () => readStoredAccountToken(options.accountStorage);

  function keep(next: ControlPreferences) {
    preferences.value = next;
    savePreferences(next, storage);
  }

  /** Puts the account's copy in, when it is not what the device has. */
  function takeRemote(remote: SyncedPreferences) {
    if (!sameChoices(toSynced(preferences.value), remote) || preferences.value.updatedAt !== remote.updatedAt) keep(withRemote(preferences.value, remote));
  }

  /** Sends what the device has. What the manager says it keeps (which may be a newer copy from another device) is taken. */
  async function upload(): Promise<void> {
    const key = token();
    if (!key || accountDown) return;
    const sent = toSynced(preferences.value);
    try {
      const reply = await http.request({ method: "PUT", url, token: key, body: sent });
      if (reply.status >= 500) accountDown = true;
      if (reply.status !== 200) return;
      place.value = "account";
      const kept = parseRemote(reply.data);
      if (kept && kept.updatedAt > sent.updatedAt && kept.updatedAt > preferences.value.updatedAt) takeRemote(kept);
    } catch {
      // No network: the device's copy is the one, and the next change or visit tries again.
    }
  }

  function queue(work: () => Promise<void>): Promise<void> {
    running = running.then(work, work);
    return running;
  }

  function scheduleUpload() {
    if (!token() || accountDown) return;
    if (timer) clearTimeout(timer);
    timer = setTimeout(() => {
      timer = null;
      void queue(upload);
    }, uploadDelayMs);
  }

  /** Sends at once what is waiting to be sent. */
  async function flush(): Promise<void> {
    if (timer) {
      clearTimeout(timer);
      timer = null;
      await queue(upload);
    } else await running;
  }

  /**
   * The player changed something. The date is now, but always after the last one, so two quick changes are never equal. Nothing is done when the patch
   * changes nothing.
   */
  function update(patch: Patch): void {
    const next = applyPatch(preferences.value, patch, Math.max(now(), preferences.value.updatedAt + 1));
    if (sameChoices(toSynced(next), toSynced(preferences.value))) return;
    keep(next);
    scheduleUpload();
  }

  /** Steers this way; the face modes also set the mode. */
  const setSteering = (steering: Steering) => update(steeringPatch(steering));

  /** Something of this device alone (which camera): kept here, never sent, and it is not a change of the choices. */
  function setDevice(device: Partial<ControlPreferences["device"]>): void {
    keep({ ...preferences.value, device: { ...preferences.value.device, ...device } });
  }

  /**
   * Meets the account (once for each sign in, however many places ask): takes its preferences when they are newer than the device's, sends the device's when
   * they are newer, and sends them when the account has none and the device has something of the player's. Never rejects.
   */
  async function sync(): Promise<void> {
    const key = token();
    if (!key) {
      place.value = "device";
      return;
    }
    if (syncedFor === key || accountDown) return;
    syncedFor = key;
    await queue(async () => {
      let remote: SyncedPreferences | null;
      try {
        const reply = await http.request({ method: "GET", url, token: key });
        if (reply.status >= 500) accountDown = true;
        if (reply.status !== 200 && reply.status !== 204) {
          // Not signed in any more, or the manager cannot keep them: the device's copy is the one. Ask again next visit.
          syncedFor = null;
          return;
        }
        remote = reply.status === 200 ? parseRemote(reply.data) : null;
      } catch {
        syncedFor = null;
        return;
      }
      const local = preferences.value;
      const verdict = newerOf(local, remote);
      if (verdict === "remote" && remote) {
        takeRemote(remote);
        place.value = "account";
      } else if (verdict === "same") place.value = "account";
      else if (local.updatedAt > 0 || !isDefault(local)) {
        // The device has something to send. Choices moved over from the old keys have no date yet: the move is the date.
        if (local.updatedAt === 0) keep({ ...local, updatedAt: now() });
        await upload();
      } else place.value = "account";
    });
  }

  return { preferences, place, update, setSteering, setDevice, sync, flush };
}

export type ControlPreferencesStore = ReturnType<typeof createControlPreferences>;

let shared: ControlPreferencesStore | null = null;

/** The preferences of this page: one for everything that asks. */
export function useControlPreferences(): ControlPreferencesStore {
  shared ??= createControlPreferences();
  return shared;
}

/** For tests: forget the shared one, so the next asks reads the storage again. */
export function resetControlPreferences(): void {
  shared = null;
}

/** The face mode as `useEyeControl` asks to keep it, over the preferences. Choosing a mode while steering with the face changes the steering with it. */
export function faceModeOf(store: ControlPreferencesStore): FaceModePreference {
  return {
    load: () => store.preferences.value.faceMode,
    save(mode) {
      const steering = store.preferences.value.steering;
      store.update(steering === "head" || steering === "eyes" ? steeringPatch(mode) : { faceMode: mode });
    },
  };
}

/** The camera the player picked as `useEyeControl` asks to keep it: on this device only. */
export function cameraOf(store: ControlPreferencesStore): CameraPreferenceStorage {
  return {
    load: () => store.preferences.value.device.cameraId,
    save: (cameraId) => store.setDevice({ cameraId }),
  };
}
