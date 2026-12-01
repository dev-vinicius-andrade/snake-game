import { effectScope, shallowRef } from "vue";
import { describe, expect, it, vi } from "vitest";
import { FakeHubClient } from "@/test/fakeHub";
import { FakeSoundEngine } from "@/test/fakeAudio";
import { beginLook, noLooks, type EventLooks } from "@/game/customEvents";
import type { FloatingDamage, GameSnapshot } from "@/types/game";
import { useGameConnection } from "./useGameConnection";
import { useGameSounds } from "./useGameSounds";

const assignment = { gameServerUrl: "https://game.example.com/game", roomId: "room", nickname: "ana" };
const goldRush = { i: 7, n: { en: "Gold rush" }, ic: "game-icons:two-coins", col: "#ffd23f", snd: "shower", cmp: true };

async function connected() {
  const client = new FakeHubClient("game");
  client.nextConnectionId = "connection-1";
  const connection = useGameConnection({ createClient: vi.fn(() => client) });
  await connection.connect(assignment);
  return { client, connection };
}

describe("custom events on the game hub", () => {
  it("registers EventBegin and EventEnd before starting", async () => {
    const { client } = await connected();
    const start = client.log.indexOf("start");
    for (const event of ["EventBegin", "EventEnd"]) {
      expect(client.log.indexOf(`on:${event}`)).toBeGreaterThanOrEqual(0);
      expect(client.log.indexOf(`on:${event}`)).toBeLessThan(start);
    }
  });

  it("keeps a look from EventBegin until EventEnd, ignoring what is not one", async () => {
    const { client, connection } = await connected();
    client.emit("EventBegin", goldRush);
    client.emit("EventBegin", { nonsense: true });
    expect([...connection.eventLooks.value.keys()]).toEqual([7]);
    expect(connection.eventLooks.value.get(7)?.color).toBe("#ffd23f");

    client.emit("EventEnd", { i: 99 });
    client.emit("EventEnd", "nope");
    expect(connection.eventLooks.value.size).toBe(1);
    client.emit("EventEnd", { i: 7 });
    expect(connection.eventLooks.value.size).toBe(0);
  });

  it("forgets the looks when it joins a room again", async () => {
    const { client, connection } = await connected();
    client.emit("EventBegin", goldRush);
    await connection.connect(assignment);
    expect(connection.eventLooks.value.size).toBe(0);
  });
});

describe("custom event sounds", () => {
  it("plays a look's sound once, when it arrives", () => {
    const engine = new FakeSoundEngine();
    const eventLooks = shallowRef<EventLooks>(noLooks());
    const scope = effectScope();
    scope.run(() =>
      useGameSounds({
        engine,
        storage: null,
        unlockTarget: null,
        snapshot: shallowRef<GameSnapshot | null>(null),
        damage: shallowRef<FloatingDamage[]>([]),
        death: shallowRef(null),
        selfGuid: () => "me",
        eventLooks,
      })
    );
    const look = { id: 7, name: { en: "Gold rush" }, color: "#ffd23f", compass: false, sound: "shower" as const };
    eventLooks.value = beginLook(eventLooks.value, look);
    eventLooks.value = beginLook(eventLooks.value, look);
    eventLooks.value = beginLook(eventLooks.value, { ...look, id: 8, sound: undefined });
    expect(engine.played).toEqual(["shower"]);
    scope.stop();
  });
});
