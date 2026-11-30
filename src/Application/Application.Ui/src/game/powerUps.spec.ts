import { describe, expect, it } from "vitest";
import { POWER_UP_EFFECTS, powerUpAmountRule, powerUpIcon, powerUpNameKey, powerUpsKey, powerUpsShown } from "./powerUps";
import { perkIcon } from "./perkInfo";
import en from "@/locales/messages/en";

const lookup = (key: string): unknown => key.split(".").reduce<unknown>((node, part) => (node as Record<string, unknown> | undefined)?.[part], en);

describe("power-up effects", () => {
  it("each has a name in the language files", () => {
    for (const effect of POWER_UP_EFFECTS) expect(typeof lookup(powerUpNameKey(effect)), effect).toBe("string");
  });

  it("are drawn with the icon of the perk effect they work like, the invulnerable one with the shield burst's", () => {
    expect(powerUpIcon("Magnet")).toBe(perkIcon("Magnet"));
    expect(powerUpIcon("Invulnerable")).toBe(perkIcon("ShieldBurst"));
  });

  it("say what their amount must be: a share, a strength, or nothing for a switch", () => {
    expect(powerUpAmountRule("Armor")).toBe("share");
    expect(powerUpAmountRule("Magnet")).toBe("strength");
    expect(powerUpAmountRule("AutoFire")).toBe("switch");
    expect(powerUpAmountRule("Invulnerable")).toBe("switch");
  });
});

describe("powerUpsShown", () => {
  it("shows each power-up with its icon, its name and the whole seconds left, rounded up", () => {
    expect(powerUpsShown([{ effect: "Magnet", msLeft: 12001 }, { effect: "Invulnerable", msLeft: 400 }])).toEqual([
      { effect: "Magnet", icon: perkIcon("Magnet"), nameKey: "perkEffects.Magnet.name", seconds: 13 },
      { effect: "Invulnerable", icon: perkIcon("ShieldBurst"), nameKey: "game.powerUpInvulnerable", seconds: 1 },
    ]);
  });

  it("shows an effect this client does not know by its name as it came, with a plain icon", () => {
    expect(powerUpsShown([{ effect: "Teleport", msLeft: 2000 }])).toEqual([{ effect: "Teleport", icon: perkIcon("Teleport"), nameKey: null, seconds: 2 }]);
  });

  it("shows nothing for none, or for one with no time left", () => {
    expect(powerUpsShown(undefined)).toEqual([]);
    expect(powerUpsShown([{ effect: "Magnet", msLeft: 0 }])).toEqual([]);
  });
});

describe("powerUpsKey", () => {
  it("does not change while the time left moves inside the same second", () => {
    expect(powerUpsKey([{ effect: "Magnet", msLeft: 4100 }])).toBe(powerUpsKey([{ effect: "Magnet", msLeft: 4020 }]));
  });

  it("changes when a second goes by, or a power-up comes or goes", () => {
    const before = powerUpsKey([{ effect: "Magnet", msLeft: 4100 }]);

    expect(powerUpsKey([{ effect: "Magnet", msLeft: 3900 }])).not.toBe(before);
    expect(powerUpsKey([{ effect: "Magnet", msLeft: 4100 }, { effect: "Armor", msLeft: 9000 }])).not.toBe(before);
    expect(powerUpsKey(undefined)).not.toBe(before);
  });

  it("is empty with no power-ups", () => {
    expect(powerUpsKey(undefined)).toBe("");
  });
});
