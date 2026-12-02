import { shallowRef } from "vue";
import { describe, expect, it, vi } from "vitest";
import { FakeHubClient } from "@/test/fakeHub";
import type { JoinAssignment } from "@/types/game";
import { countdownSeconds, isStepAwayKey, parseStepAwayAnswer, parseWaitingLife, type StepAwayAnswer } from "@/game/lifeKeeping";
import { useGameConnection } from "./useGameConnection";
import { useSnakeSession } from "./useSnakeSession";
import { useWaitingLife } from "./useWaitingLife";

const assignment: JoinAssignment = { gameServerUrl: "https://game.example.com/game", roomId: "room-1", nickname: "ana" };

describe("stepping away: what the server says", () => {
  it("reads the answer, and an unknown one is a refusal", () => {
    expect(parseStepAwayAnswer({ started: true, seconds: 10 })).toEqual({ started: true, seconds: 10 });
    expect(parseStepAwayAnswer({ started: false, reason: "wanted" })).toEqual({ started: false, reason: "wanted", seconds: 0 });
    expect(parseStepAwayAnswer({ started: false, reason: "nonsense" }).reason).toBe("notPlaying");
    expect(parseStepAwayAnswer(null).started).toBe(false);
  });

  it("counts down in whole seconds", () => {
    expect(countdownSeconds(6_010)).toBe(7);
    expect(countdownSeconds(0)).toBe(0);
    expect(countdownSeconds(null)).toBeNull();
  });

  it("asks with P, not with a modifier and not while typing", () => {
    expect(isStepAwayKey({ code: "KeyP", repeat: false, ctrlKey: false, metaKey: false, altKey: false })).toBe(true);
    expect(isStepAwayKey({ code: "KeyP", repeat: false, ctrlKey: true, metaKey: false, altKey: false })).toBe(false);
    expect(isStepAwayKey({ code: "KeyP", repeat: false, ctrlKey: false, metaKey: false, altKey: false, target: { tagName: "INPUT" } as unknown as EventTarget })).toBe(false);
  });

  it("reads the life waiting on the lobby", () => {
    const life = parseWaitingLife({ score: 240, perks: 3, kind: "paused", keptUntil: "2026-12-03T14:00:00Z" });

    expect(life).toEqual({ score: 240, perks: 3, kind: "paused", keptUntil: new Date("2026-12-03T14:00:00Z"), room: null });
    expect(parseWaitingLife({ score: 1 })).toBeNull();
  });
});

describe("stepping away through the game connection", () => {
  it("asks the server, keeps the countdown of its own snapshot, and hears when it left", async () => {
    const client = new FakeHubClient();
    client.invoke = vi.fn(async (method: string) => {
      client.invocations.push({ method, args: [] });
      return (method === "StepAway" ? { started: true, seconds: 10 } : undefined) as never;
    });
    const connection = useGameConnection({ createClient: () => client });
    await connection.connect(assignment);

    expect(await connection.stepAway()).toEqual({ started: true, seconds: 10 });
    client.emit("Snapshot", { tick: 1, snakes: [], aw: 7000 });
    expect(connection.stepAwayLeft.value).toBe(7000);
    connection.cancelStepAway();
    expect(client.invocationsOf("CancelStepAway")).toHaveLength(1);
    client.emit("SteppedAway", { kept: true });
    expect(connection.steppedAway.value).toEqual({ kept: true });
    expect(connection.stepAwayLeft.value).toBeNull();
  });
});

describe("stepping away in the session", () => {
  function setup(answer: StepAwayAnswer) {
    const steppedAway = shallowRef<{ kept: boolean } | null>(null);
    const game = {
      death: shallowRef<{ score: number } | null>(null),
      roomClosed: shallowRef(false),
      steppedAway,
      stepAway: vi.fn(async () => answer),
      cancelStepAway: vi.fn(),
      connect: vi.fn(async () => undefined),
      changeDirection: vi.fn(),
      shoot: vi.fn(),
      boost: vi.fn(),
      useAbility: vi.fn(),
      setAutoAbilities: vi.fn(),
      steer: vi.fn(),
      leave: vi.fn(async () => undefined),
    };
    const session = useSnakeSession({
      joiner: { join: vi.fn(async () => assignment), cancel: vi.fn(async () => undefined) },
      game,
      keyboardTarget: { addEventListener: () => undefined, removeEventListener: () => undefined },
    });
    return { session, game, steppedAway };
  }

  it("says plainly why a step away was refused", async () => {
    const { session } = setup({ started: false, reason: "wanted", seconds: 0 });
    await session.start("ana");

    await session.stepAway();

    expect(session.refusal.value).toBe("wanted");
    expect(session.phase.value).toBe("playing");
  });

  it("keeps playing during the countdown, then shows that the snake is waiting", async () => {
    const { session, game, steppedAway } = setup({ started: true, seconds: 10 });
    await session.start("ana");

    await session.stepAway();
    session.handleIntent({ type: "shoot" });
    expect(game.shoot).toHaveBeenCalled();
    steppedAway.value = { kept: true };

    expect(session.phase.value).toBe("away");
    expect(session.away.value).toEqual({ kept: true });
  });

  it("can call it off", async () => {
    const { session, game } = setup({ started: true, seconds: 10 });
    await session.start("ana");

    session.cancelStepAway();

    expect(game.cancelStepAway).toHaveBeenCalledTimes(1);
  });
});

describe("the life waiting on the lobby", () => {
  it("asks as the account when signed in, else as this device, and starts fresh", async () => {
    const http = {
      get: vi.fn(async () => ({ status: 200, data: { score: 240, perks: 3, kind: "paused", keptUntil: "2026-12-03T14:00:00Z" } })),
      delete: vi.fn(async () => ({ status: 204 })),
    };
    const accountStorage = { getItem: () => "token-1", setItem: () => undefined, removeItem: () => undefined };
    const waiting = useWaitingLife({ managerUrl: "http://manager.test", http: http as never, storage: accountStorage as never });

    await waiting.load();
    await waiting.startFresh();

    expect(http.get).toHaveBeenCalledWith("http://manager.test/kept-lives/mine", { headers: { Authorization: "Bearer token-1" } });
    expect(http.delete).toHaveBeenCalledWith("http://manager.test/kept-lives/mine", { headers: { Authorization: "Bearer token-1" } });
    expect(waiting.waiting.value).toBeNull();
  });

  it("shows nothing when the manager cannot say", async () => {
    const http = { get: vi.fn(async () => Promise.reject(new Error("down"))), delete: vi.fn() };
    const waiting = useWaitingLife({ managerUrl: "http://manager.test", http: http as never, storage: { getItem: () => null } as never, keyStorage: { getItem: () => null, setItem: () => undefined } });

    await waiting.load();

    expect(waiting.waiting.value).toBeNull();
  });
});
