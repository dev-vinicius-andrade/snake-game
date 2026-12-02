import { shallowRef } from "vue";
import { describe, expect, it, vi } from "vitest";
import type { GameConnectionStatus, JoinAssignment } from "@/types/game";
import type { ResumedLife } from "@/game/lifeKeeping";
import { useSnakeSession } from "./useSnakeSession";

const first: JoinAssignment = { gameServerUrl: "https://game.example.com/game", roomId: "room-1", nickname: "ana" };
const second: JoinAssignment = { gameServerUrl: "https://game.example.com/game", roomId: "room-2", nickname: "ana" };

function setup(join: (nickname: string, target?: unknown) => Promise<JoinAssignment> = async () => first) {
  const clock = { now: 0 };
  const waits: number[] = [];
  const status = shallowRef<GameConnectionStatus>("idle");
  const restarting = shallowRef<{ kept: boolean } | null>(null);
  const resumed = shallowRef<ResumedLife | null>(null);
  const notInRoom = shallowRef(false);
  const joiner = { join: vi.fn(join), cancel: vi.fn(async () => undefined) };
  const game = {
    death: shallowRef<{ score: number } | null>(null),
    roomClosed: shallowRef(false),
    status,
    restarting,
    resumed,
    notInRoom,
    connect: vi.fn(async () => {
      status.value = "connected";
    }),
    changeDirection: vi.fn(),
    shoot: vi.fn(),
    boost: vi.fn(),
    useAbility: vi.fn(),
    setAutoAbilities: vi.fn(),
    steer: vi.fn(),
    leave: vi.fn(async () => undefined),
  };
  const session = useSnakeSession({
    joiner,
    game,
    keyboardTarget: { addEventListener: () => undefined, removeEventListener: () => undefined },
    now: () => clock.now,
    wait: async (ms) => {
      waits.push(ms);
      clock.now += ms;
    },
  });
  return { session, joiner, game, clock, waits, status, restarting, resumed, notInRoom };
}

const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

describe("useSnakeSession getting back in", () => {
  it("joins again by itself when the server restarts, and says what came back", async () => {
    const context = setup();
    await context.session.start("ana");
    context.game.connect.mockImplementation(async () => {
      context.resumed.value = { score: 240, perks: 3 };
      context.status.value = "connected";
    });

    context.restarting.value = { kept: true };
    await settle();

    expect(context.joiner.join).toHaveBeenLastCalledWith("ana", "room-1");
    expect(context.waits[0]).toBe(5_000);
    expect(context.session.phase.value).toBe("playing");
    expect(context.session.notice.value).toEqual({ kind: "back", score: 240, perks: 3 });
  });

  it("says once that the snake could not come back, and the player starts fresh", async () => {
    const context = setup();
    await context.session.start("ana");

    context.notInRoom.value = true;
    await settle();

    expect(context.session.phase.value).toBe("playing");
    expect(context.session.notice.value).toEqual({ kind: "fresh" });
  });

  it("backs off between tries and stops after a few minutes with a button", async () => {
    let calls = 0;
    const context = setup(async () => {
      calls += 1;
      if (calls === 1) return first;
      throw new Error("No game server is free right now");
    });
    await context.session.start("ana");

    context.status.value = "error";
    await settle();

    expect(context.session.phase.value).toBe("error");
    expect(context.session.error.value).toMatch(/try again/i);
    expect(context.waits.length).toBeGreaterThan(3);
    expect(context.waits.length).toBeLessThan(20);
    expect(context.waits[context.waits.length - 1]).toBeGreaterThan(context.waits[0]);
  });

  it("goes to any open room when the room it was in is gone", async () => {
    let calls = 0;
    const context = setup(async (_nickname, target) => {
      calls += 1;
      if (calls === 1) return first;
      if (target === "room-1") throw new Error("That room does not exist anymore");
      return second;
    });
    await context.session.start("ana");

    context.status.value = "error";
    await settle();

    expect(context.joiner.join).toHaveBeenLastCalledWith("ana", undefined);
    expect(context.session.phase.value).toBe("playing");
  });

  it("does nothing after the player left, or died", async () => {
    const context = setup();
    await context.session.start("ana");
    context.game.death.value = { score: 10 };

    context.status.value = "closed";
    context.restarting.value = { kept: false };
    await settle();

    expect(context.joiner.join).toHaveBeenCalledTimes(1);
    expect(context.session.phase.value).toBe("dead");
  });
});
