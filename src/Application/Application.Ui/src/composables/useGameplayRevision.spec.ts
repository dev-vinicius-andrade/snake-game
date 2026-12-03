import { beforeEach, describe, expect, it, vi } from "vitest";
import { effectScope } from "vue";
import type { HubClientOptions } from "@/services/hub";
import { FakeHubClient } from "@/test/fakeHub";
import { ACCOUNT_CREDENTIAL } from "./adminAuth";
import { ADMIN_KEY_STORAGE_KEY } from "./useAdminRooms";
import { useGameSettings, type GameSettingsHttp, type SettingsSchema, type SettingsState } from "./useGameSettings";
import { GAMEPLAY_REVISION_CHANGED, useGameplayRevision } from "./useGameplayRevision";

class MemoryStorage {
  values = new Map<string, string>();
  getItem = (key: string) => this.values.get(key) ?? null;
  setItem = (key: string, value: string) => void this.values.set(key, value);
  removeItem = (key: string) => void this.values.delete(key);
}

const schema: SettingsSchema = {
  categories: ["Shots"],
  settings: [
    { key: "snakeRules.shotRange", category: "Shots", label: "Shot range", type: "number", applies: "live", default: 400 },
    { key: "snakeRules.shotCostMass", category: "Shots", label: "Shot cost", type: "integer", applies: "live", default: 1 },
  ],
};

const defaults = { "snakeRules.shotRange": 400, "snakeRules.shotCostMass": 1 };
const state = (revision: string, values: Record<string, number> = {}): SettingsState => ({ revision, values: { ...defaults, ...values }, defaults });

let storage: MemoryStorage;
let http: GameSettingsHttp & { settings: ReturnType<typeof vi.fn> };
let client: FakeHubClient;
let created: Array<{ url: string; options?: HubClientOptions }>;

const setup = async (credential = "secret") => {
  storage.setItem(ADMIN_KEY_STORAGE_KEY, credential);
  const scope = effectScope();
  const parts = scope.run(() => {
    const settings = useGameSettings({ managerUrl: "http://manager.test/", http, storage });
    const revision = useGameplayRevision(settings, {
      managerUrl: "http://manager.test/",
      accountToken: () => "device-token",
      createClient: (url, options) => {
        created.push({ url, options });
        return client;
      },
    });
    return { settings, revision };
  })!;
  await parts.settings.load();
  await parts.revision.start();
  return { ...parts, scope };
};

beforeEach(() => {
  storage = new MemoryStorage();
  client = new FakeHubClient();
  created = [];
  http = {
    schema: vi.fn(async () => schema),
    settings: vi.fn(async () => state("1")),
    change: vi.fn(),
    check: vi.fn(async () => ({ errors: [] })),
    reset: vi.fn(),
    evaluate: vi.fn(),
  } as unknown as GameSettingsHttp & { settings: ReturnType<typeof vi.fn> };
});

describe("useGameplayRevision", () => {
  it("connects to the manager hub and asks to be told of new revisions with the admin key", async () => {
    await setup();
    expect(created).toEqual([{ url: "http://manager.test/manager", options: undefined }]);
    expect(client.invocationsOf("WatchGameplay")).toEqual([{ method: "WatchGameplay", args: ["secret"] }]);
    expect(client.handlerCount(GAMEPLAY_REVISION_CHANGED)).toBe(1);
  });

  it("signs in with the account's token when the page uses the account", async () => {
    await setup(ACCOUNT_CREDENTIAL);
    expect(created[0].options?.accessTokenFactory?.()).toBe("device-token");
    expect(client.invocationsOf("WatchGameplay")[0].args).toEqual([null]);
  });

  it("on a new revision updates fields not being edited and keeps a pending edit, marking it changed by someone else", async () => {
    const { settings } = await setup();
    settings.edit("snakeRules.shotRange", 500);

    http.settings.mockResolvedValue(state("2", { "snakeRules.shotRange": 450, "snakeRules.shotCostMass": 3 }));
    client.emit(GAMEPLAY_REVISION_CHANGED, { revision: "2" });
    await vi.waitFor(() => expect(settings.revision.value).toBe("2"));

    expect(settings.values.value["snakeRules.shotCostMass"]).toBe(3);
    expect(settings.valueOf("snakeRules.shotCostMass")).toBe(3);
    expect(settings.valueOf("snakeRules.shotRange")).toBe(500);
    expect(settings.conflictKeys.value.has("snakeRules.shotRange")).toBe(true);
    expect(settings.conflictKeys.value.has("snakeRules.shotCostMass")).toBe(false);
  });

  it("does not read the settings for the revision the page already has", async () => {
    await setup();
    http.settings.mockClear();
    client.emit(GAMEPLAY_REVISION_CHANGED, { revision: "1" });
    await Promise.resolve();
    expect(http.settings).not.toHaveBeenCalled();
  });

  it("asks again after a reconnect, and stops when the tab goes", async () => {
    const { scope } = await setup();
    client.simulateReconnected("conn-2");
    await vi.waitFor(() => expect(client.invocationsOf("WatchGameplay")).toHaveLength(2));

    scope.stop();
    await vi.waitFor(() => expect(client.log).toContain("stop"));
    expect(client.handlerCount(GAMEPLAY_REVISION_CHANGED)).toBe(0);
  });

  it("leaves the poll to notice changes when the hub cannot be reached", async () => {
    client.startError = new Error("down");
    const { revision } = await setup();
    expect(revision.watching.value).toBe(false);
  });
});
