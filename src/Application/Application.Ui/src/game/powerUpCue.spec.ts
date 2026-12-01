import { describe, expect, it } from "vitest";
import { gainedPowerUps } from "./powerUpCue";

describe("gainedPowerUps", () => {
  it("is empty while the snake has none, or they only run down", () => {
    expect(gainedPowerUps(undefined, undefined)).toEqual([]);
    expect(gainedPowerUps([{ effect: "Magnet", msLeft: 5000 }], [{ effect: "Magnet", msLeft: 4950 }])).toEqual([]);
    expect(gainedPowerUps([{ effect: "Magnet", msLeft: 5000 }], undefined)).toEqual([]);
  });

  it("names a power-up that came, with the seconds it was given for", () => {
    const [gained] = gainedPowerUps(undefined, [{ effect: "Invulnerable", msLeft: 5000 }]);

    expect(gained).toMatchObject({ effect: "Invulnerable", seconds: 5, nameKey: "game.powerUpInvulnerable" });
  });

  it("counts one that was given again while it was on, as it starts over", () => {
    const before = [{ effect: "BoostSpeed", msLeft: 3000 }];

    expect(gainedPowerUps(before, [{ effect: "BoostSpeed", msLeft: 12000 }]).map((powerUp) => powerUp.effect)).toEqual(["BoostSpeed"]);
  });

  it("names only the new one when another was already on", () => {
    const before = [{ effect: "Magnet", msLeft: 4000 }];
    const now = [{ effect: "Magnet", msLeft: 3950 }, { effect: "FasterReload", msLeft: 15000 }];

    expect(gainedPowerUps(before, now).map((powerUp) => powerUp.effect)).toEqual(["FasterReload"]);
  });

  it("ignores one with no time left", () => {
    expect(gainedPowerUps(undefined, [{ effect: "Magnet", msLeft: 0 }])).toEqual([]);
  });
});
