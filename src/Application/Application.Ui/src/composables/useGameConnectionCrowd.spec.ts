import { describe, expect, it, vi } from "vitest";
import fixture from "@/game/__fixtures__/gameState.json";
import { FakeHubClient } from "@/test/fakeHub";
import { useGameConnection } from "./useGameConnection";

const assignment = {
  gameServerUrl: "https://game.example.com/game",
  roomId: "55555555-5555-5555-5555-555555555555",
  nickname: "ana",
};

async function connected() {
  const client = new FakeHubClient("game");
  client.nextConnectionId = "connection-1";
  let clock = 1000;
  const connection = useGameConnection({ createClient: vi.fn(() => client), now: () => clock });
  await connection.connect(assignment);
  return { client, connection, at: (ms: number) => (clock = ms) };
}

describe("useGameConnection, the heads for the minimap", () => {
  it("has none before a snapshot says them", async () => {
    const { client, connection } = await connected();

    client.emit("Snapshot", fixture);

    expect(connection.crowd.value).toBeNull();
  });

  it("keeps the heads of the snapshot that has them, with the time they came", async () => {
    const { client, connection } = await connected();

    client.emit("Snapshot", { ...fixture, mm: [64, 5, 3] });

    expect(connection.crowd.value).toEqual({ grid: { columns: 64, cells: [5, 8] }, at: 1000 });
  });

  it("keeps them over the snapshots that come without, which are most", async () => {
    const { client, connection, at } = await connected();
    client.emit("Snapshot", { ...fixture, mm: [64, 5, 3] });

    at(1033);
    client.emit("Snapshot", fixture);

    expect(connection.crowd.value?.grid.cells).toEqual([5, 8]);
    expect(connection.crowd.value?.at).toBe(1000);
  });

  it("takes the newer heads in place of the old", async () => {
    const { client, connection, at } = await connected();
    client.emit("Snapshot", { ...fixture, mm: [64, 5] });

    at(1500);
    client.emit("Snapshot", { ...fixture, mm: [64, 9] });

    expect(connection.crowd.value).toEqual({ grid: { columns: 64, cells: [9] }, at: 1500 });
  });

  it("does not keep a list that is not one", async () => {
    const { client, connection } = await connected();

    client.emit("Snapshot", { ...fixture, mm: ["x"] });

    expect(connection.crowd.value).toBeNull();
  });
});
