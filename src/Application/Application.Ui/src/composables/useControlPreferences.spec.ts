import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ACCOUNT_TOKEN_STORAGE_KEY, type AccountCall, type AccountReply, type AccountStorage } from "./useAccount";
import { cameraOf, createControlPreferences, faceModeOf } from "./useControlPreferences";
import { LEGACY_KEYS, PREFERENCES_KEY, defaultPreferences, applyPatch, toSynced, type PreferencesStorage } from "@/input/controlPreferences";

function memory(initial: Record<string, string> = {}): PreferencesStorage & AccountStorage & { data: Record<string, string> } {
  const data = { ...initial };
  return {
    data,
    getItem: (key) => data[key] ?? null,
    setItem: (key, value) => {
      data[key] = value;
    },
    removeItem: (key) => {
      delete data[key];
    },
  };
}

const remoteDoc = (steering: string, updatedAt: number, extra: Record<string, unknown> = {}) => ({
  version: 1,
  updatedAt,
  steering,
  faceMode: steering === "eyes" ? "eyes" : "head",
  sound: { muted: false, volume: 0.5 },
  hud: { details: false, minimap: true },
  ...extra,
});

/** A manager that keeps one document and answers as the real one does. */
function manager(initial: unknown = null) {
  let kept: unknown = initial;
  const calls: AccountCall[] = [];
  const request = vi.fn(async (call: AccountCall): Promise<AccountReply> => {
    calls.push(call);
    if (call.method === "GET") return kept === null ? { status: 204 } : { status: 200, data: kept };
    const sent = call.body as { updatedAt: number };
    const have = kept as { updatedAt: number } | null;
    if (!have || have.updatedAt <= sent.updatedAt) kept = call.body;
    return { status: 200, data: kept };
  });
  return { request, calls, kept: () => kept };
}

function setup(options: { signedIn?: boolean; device?: Record<string, string>; http?: { request: (call: AccountCall) => Promise<AccountReply> } } = {}) {
  const device = memory(options.device ?? {});
  const accountStorage = memory(options.signedIn === false ? {} : { [ACCOUNT_TOKEN_STORAGE_KEY]: "tok-1" });
  const server = manager();
  const http = options.http ?? server;
  let clock = 1_000;
  const store = createControlPreferences({
    storage: device,
    http,
    managerUrl: "http://manager.test/",
    accountStorage,
    now: () => (clock += 1_000),
    uploadDelayMs: 0,
  });
  return { store, device, server, accountStorage };
}

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
});

describe("on this device", () => {
  it("starts from the old keys once, and then reads only the one object", () => {
    const { store, device } = setup({ signedIn: false, device: { [LEGACY_KEYS.mouseAim]: "true", [LEGACY_KEYS.hudDetails]: "true" } });

    expect(store.preferences.value).toMatchObject({ steering: "mouse", hud: { details: true }, updatedAt: 0 });
    expect(JSON.parse(device.data[PREFERENCES_KEY]).steering).toBe("mouse");
  });

  it("saves a change at once, dated after the last one, and a change that changes nothing is not one", () => {
    const { store, device } = setup({ signedIn: false });

    store.update({ sound: { volume: 0.9 } });
    const first = store.preferences.value.updatedAt;
    store.update({ sound: { volume: 0.9 } });
    store.update({ hud: { details: true } });

    expect(first).toBeGreaterThan(0);
    expect(store.preferences.value.updatedAt).toBeGreaterThan(first);
    expect(JSON.parse(device.data[PREFERENCES_KEY])).toMatchObject({ sound: { volume: 0.9 }, hud: { details: true } });
  });

  it("never calls the manager as a guest", async () => {
    const { store, server } = setup({ signedIn: false });

    store.setSteering("mouse");
    await store.flush();
    await store.sync();

    expect(server.request).not.toHaveBeenCalled();
    expect(store.place.value).toBe("device");
  });

  it("steers with the face mode it is given, and keeps the face mode while steering another way", () => {
    const { store } = setup({ signedIn: false });

    store.setSteering("eyes");
    expect(store.preferences.value).toMatchObject({ steering: "eyes", faceMode: "eyes" });
    store.setSteering("mouse");
    expect(store.preferences.value).toMatchObject({ steering: "mouse", faceMode: "eyes" });
  });

  it("keeps the camera on the device only, and not as a change of the choices", () => {
    const { store } = setup({ signedIn: false });

    store.setDevice({ cameraId: "cam-1" });

    expect(store.preferences.value.device.cameraId).toBe("cam-1");
    expect(store.preferences.value.updatedAt).toBe(0);
  });
});

describe("the adapters for face control", () => {
  it("keep the mode in the preferences and move the steering with it only while the face steers", () => {
    const { store } = setup({ signedIn: false });
    const mode = faceModeOf(store);

    expect(mode.load()).toBe("head");
    mode.save("eyes");
    expect(store.preferences.value).toMatchObject({ steering: "keyboard", faceMode: "eyes" });
    store.setSteering("eyes");
    mode.save("head");
    expect(store.preferences.value).toMatchObject({ steering: "head", faceMode: "head" });
  });

  it("keep the camera on the device", () => {
    const { store } = setup({ signedIn: false });
    const camera = cameraOf(store);

    camera.save("cam-2");
    expect(camera.load()).toBe("cam-2");
    camera.save(null);
    expect(camera.load()).toBeNull();
  });
});

describe("with an account", () => {
  it("sends a change a moment later, without the camera", async () => {
    const { store, server } = setup();
    store.setDevice({ cameraId: "cam-1" });

    store.setSteering("head");
    await store.flush();

    const put = server.calls.find((call) => call.method === "PUT")!;
    expect(put.url).toBe("http://manager.test/accounts/me/preferences");
    expect(put.token).toBe("tok-1");
    expect(put.body).toMatchObject({ steering: "head", faceMode: "head" });
    expect(JSON.stringify(put.body)).not.toContain("cam-1");
    expect(put.body).not.toHaveProperty("device");
    expect(store.place.value).toBe("account");
  });

  it("sends changes that come close together once", async () => {
    const { store, server } = setup();
    store.setSteering("mouse");
    await store.sync();
    server.request.mockClear();

    store.update({ sound: { volume: 0.1 } });
    store.update({ sound: { volume: 0.2 } });
    store.update({ sound: { volume: 0.3 } });
    await store.flush();

    expect(server.request.mock.calls.filter(([call]) => call.method === "PUT")).toHaveLength(1);
  });

  it("applies the account's preferences on a fresh device, and keeps the camera it has", async () => {
    const { store, server } = setup({ device: { [PREFERENCES_KEY]: JSON.stringify({ ...defaultPreferences(), device: { cameraId: "cam-here" } }) } });
    server.request.mockImplementation(async () => ({ status: 200, data: remoteDoc("eyes", 5_000_000, { sound: { muted: true, volume: 0.1 } }) }));

    await store.sync();

    expect(store.preferences.value).toMatchObject({ steering: "eyes", faceMode: "eyes", sound: { muted: true, volume: 0.1 }, updatedAt: 5_000_000, device: { cameraId: "cam-here" } });
    expect(store.place.value).toBe("account");
  });

  it("keeps and sends the device's change when it is newer than the account's", async () => {
    const device = { [PREFERENCES_KEY]: JSON.stringify(applyPatch(defaultPreferences(), { steering: "mouse" }, 9_000_000)) };
    const { store, server } = setup({ device });
    server.request.mockImplementation(async (call) => (call.method === "GET" ? { status: 200, data: remoteDoc("eyes", 8_000_000) } : { status: 200, data: call.body }));

    await store.sync();

    expect(store.preferences.value.steering).toBe("mouse");
    expect(server.request).toHaveBeenLastCalledWith(expect.objectContaining({ method: "PUT", body: expect.objectContaining({ steering: "mouse", updatedAt: 9_000_000 }) }));
  });

  it("takes the account's preferences when they are newer than the device's (the most recent change wins)", async () => {
    const device = { [PREFERENCES_KEY]: JSON.stringify(applyPatch(defaultPreferences(), { steering: "mouse" }, 7_000_000)) };
    const { store, server } = setup({ device });
    server.request.mockImplementation(async () => ({ status: 200, data: remoteDoc("head", 8_000_000) }));

    await store.sync();

    expect(store.preferences.value).toMatchObject({ steering: "head", updatedAt: 8_000_000 });
    expect(server.request).toHaveBeenCalledTimes(1);
  });

  it("takes what the manager says it kept, when another device was newer than this upload", async () => {
    const { store, server } = setup();
    server.request.mockImplementation(async (call) => (call.method === "GET" ? { status: 204 } : { status: 200, data: remoteDoc("eyes", 99_000_000_000_000) }));

    store.setSteering("mouse");
    await store.flush();

    expect(store.preferences.value).toMatchObject({ steering: "eyes", updatedAt: 99_000_000_000_000 });
  });

  it("sends what the old keys gave when the account has nothing, and dates it now", async () => {
    const { store, server } = setup({ device: { [LEGACY_KEYS.mouseAim]: "true" } });

    await store.sync();

    expect(store.preferences.value.updatedAt).toBeGreaterThan(0);
    expect(server.kept()).toMatchObject({ steering: "mouse" });
  });

  it("lets the account's preferences win over what only the old keys said", async () => {
    const { store, server } = setup({ device: { [LEGACY_KEYS.mouseAim]: "true" } });
    server.request.mockImplementation(async () => ({ status: 200, data: remoteDoc("head", 3_000_000) }));

    await store.sync();

    expect(store.preferences.value.steering).toBe("head");
  });

  it("sends nothing when both have only the defaults", async () => {
    const { store, server } = setup();

    await store.sync();

    expect(server.calls.map((call) => call.method)).toEqual(["GET"]);
  });

  it("meets the account once for one sign in, however many places ask", async () => {
    const { store, server } = setup();

    await Promise.all([store.sync(), store.sync()]);
    await store.sync();

    expect(server.calls.filter((call) => call.method === "GET")).toHaveLength(1);
  });

  it("reads an odd answer from the account as nothing, and keeps the device's", async () => {
    const { store, server } = setup({ device: { [PREFERENCES_KEY]: JSON.stringify(applyPatch(defaultPreferences(), { steering: "mouse" }, 4_000_000)) } });
    server.request.mockImplementation(async (call) => (call.method === "GET" ? { status: 200, data: "<html>oops</html>" } : { status: 200, data: call.body }));

    await store.sync();

    expect(store.preferences.value.steering).toBe("mouse");
  });
});

describe("when the account cannot keep them", () => {
  it("shows no error and keeps the device's, when the manager has no table (503), and stops asking", async () => {
    const { store, server } = setup();
    server.request.mockImplementation(async (call) => (call.method === "GET" ? { status: 204 } : { status: 503, data: { error: "preferencesUnavailable" } }));

    store.setSteering("mouse");
    await store.flush();
    store.setSteering("keyboard");
    await store.flush();

    expect(store.preferences.value.steering).toBe("keyboard");
    expect(store.place.value).toBe("device");
    expect(server.request.mock.calls.filter(([call]) => call.method === "PUT")).toHaveLength(1);
  });

  it("does not reject, and keeps the device's, when the network fails", async () => {
    const { store } = setup({
      http: {
        request: async () => {
          throw new Error("network down");
        },
      },
    });

    store.setSteering("eyes");
    await expect(store.flush()).resolves.toBeUndefined();
    await expect(store.sync()).resolves.toBeUndefined();

    expect(store.preferences.value.steering).toBe("eyes");
    expect(store.place.value).toBe("device");
  });

  it("asks again at the next visit when the token was refused", async () => {
    const { store, server } = setup();
    server.request.mockImplementation(async () => ({ status: 401, data: { error: "invalidToken" } }));

    await store.sync();
    await store.sync();

    expect(server.request).toHaveBeenCalledTimes(2);
    expect(store.place.value).toBe("device");
  });
});

describe("what the account is sent", () => {
  it("is exactly the synced part", async () => {
    const { store, server } = setup();
    store.setSteering("head");
    await store.flush();

    const put = server.calls.find((call) => call.method === "PUT")!;
    expect(put.body).toEqual(toSynced(store.preferences.value));
  });
});
