import { describe, expect, it } from "vitest";
import { FakeHubClient } from "@/test/fakeHub";
import { useGameConnection } from "./useGameConnection";

const assignment = { gameServerUrl: "https://game.example.com/game", roomId: "room-1", nickname: "ana" };
const KEY = "Abc_def-0123456789ABCDEFGHIJKLMNOPQRSTUVWXY";

describe("useGameConnection keeping lives", () => {
  it("sends the key of the device with the join and with the take-over after a lost link", async () => {
    const client = new FakeHubClient();
    const connection = useGameConnection({ createClient: () => client, keepKey: () => KEY });
    await connection.connect(assignment);

    client.simulateReconnected("conn-2");

    const joins = client.invocationsOf("JoinRoom").map((join) => join.args[0] as Record<string, unknown>);
    expect(joins.map((join) => join.keepKey)).toEqual([KEY, KEY]);
  });

  it("sends no key when the device has none, as an older page", async () => {
    const client = new FakeHubClient();
    const connection = useGameConnection({ createClient: () => client });
    await connection.connect(assignment);

    expect(client.invocationsOf("JoinRoom")[0].args[0]).not.toHaveProperty("keepKey");
  });

  it("keeps what the server says about the life, and forgets it on the next game", async () => {
    const client = new FakeHubClient();
    const connection = useGameConnection({ createClient: () => client });
    await connection.connect(assignment);

    client.emit("ServerRestarting", { kept: true });
    client.emit("LifeResumed", { score: 240, perks: 3 });
    client.emit("NotInRoom", {});

    expect(connection.restarting.value).toEqual({ kept: true });
    expect(connection.resumed.value).toEqual({ score: 240, perks: 3 });
    expect(connection.notInRoom.value).toBe(true);
    await connection.connect(assignment);
    expect([connection.restarting.value, connection.resumed.value, connection.notInRoom.value]).toEqual([null, null, false]);
  });
});
