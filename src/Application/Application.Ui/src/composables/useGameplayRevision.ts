import { getCurrentScope, onScopeDispose, shallowRef, type Ref } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { createHubClient, type HubClient, type HubClientFactory } from "@/services/hub";
import { ACCOUNT_CREDENTIAL } from "./adminAuth";
import { readStoredAccountToken } from "./useAccount";
import type { SettingsRevision } from "./useGameSettings";

/** What the manager hub sends the admin pages watching the gameplay config when its revision moves on: `{ revision }`. */
export const GAMEPLAY_REVISION_CHANGED = "GameplayRevisionChanged";
const WATCH_GAMEPLAY = "WatchGameplay";

/** The part of the Rules tab's settings a new revision reads again. */
export interface RevisionSettings {
  revision: Ref<SettingsRevision | null>;
  credential(): string | null;
  /** Reads the settings: fields not edited take the new values, edited ones keep the edit and are marked changed by someone else. */
  poll(): Promise<void>;
}

export interface UseGameplayRevisionOptions {
  managerUrl?: string;
  createClient?: HubClientFactory;
  /** The signed in account's token, for a page that uses the account rather than a key. */
  accountToken?: () => string | null;
}

/**
 * Tells the Rules tab at once when the game settings change elsewhere (MCP, another admin): the manager's hub sends `GameplayRevisionChanged`
 * to the pages that called `WatchGameplay` (docs/GAME_SETTINGS.md, Delivery). The settings are then read again. Without the hub, the poll of
 * the tab still notices changes, only later.
 */
export function useGameplayRevision(settings: RevisionSettings, options: UseGameplayRevisionOptions = {}) {
  const managerUrl = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");
  const createClient = options.createClient ?? createHubClient;
  const accountToken = options.accountToken ?? (() => readStoredAccountToken());

  /** True while the hub has the page in its list of watchers. */
  const watching = shallowRef(false);
  let client: HubClient | null = null;
  let adminKey: string | null = null;

  function onChanged(message: { revision?: SettingsRevision } | undefined) {
    const revision = message?.revision;
    if (revision !== undefined && revision !== null && String(revision) === String(settings.revision.value)) return;
    void settings.poll();
  }

  async function watch() {
    if (!client) return;
    try {
      watching.value = (await client.invoke<boolean>(WATCH_GAMEPLAY, adminKey)) === true;
    } catch {
      watching.value = false;
    }
  }

  async function start(): Promise<void> {
    const who = settings.credential();
    if (!who || client) return;
    const account = who === ACCOUNT_CREDENTIAL;
    adminKey = account ? null : who;
    const current = createClient(`${managerUrl}/manager`, account ? { accessTokenFactory: () => accountToken() ?? "" } : undefined);
    client = current;
    current.on(GAMEPLAY_REVISION_CHANGED, onChanged);
    // A reconnected connection is a new one: the hub has forgotten it watched.
    current.onReconnected(() => void watch());
    current.onClose(() => (watching.value = false));
    try {
      await current.start();
      await watch();
    } catch {
      watching.value = false;
    }
  }

  async function stop(): Promise<void> {
    const current = client;
    client = null;
    watching.value = false;
    if (!current) return;
    current.off(GAMEPLAY_REVISION_CHANGED, onChanged);
    try {
      await current.stop();
    } catch {
      // Already gone.
    }
  }

  if (getCurrentScope()) onScopeDispose(() => void stop());

  return { watching, start, stop };
}
