import { describe, expect, it } from "vitest";
import { parseTally, tallyCounters, tallyKey, TALLY_ORDER } from "./lifeTally";
import { parseSnapshot } from "./snapshot";
import fixture from "./__fixtures__/gameState.json";
import gameIconNames from "./gameIconNames.json";
import en from "@/locales/messages/en";
import pt from "@/locales/messages/pt";

const clone = <T>(value: T): T => JSON.parse(JSON.stringify(value));

describe("parseTally", () => {
  it("reads the short keys of the wire", () => {
    expect(parseTally({ k: 3, t: 1, v: 2, p: 4, b: 5 })).toEqual({ kills: 3, turrets: 1, vaults: 2, prizes: 4, bounties: 5 });
  });

  it("takes a key that is left out as zero", () => {
    expect(parseTally({ k: 2, p: 1 })).toEqual({ kills: 2, turrets: 0, vaults: 0, prizes: 1, bounties: 0 });
  });

  it("is nothing when it is left out, empty or all zero, so a life with nothing done keeps no tally", () => {
    for (const raw of [undefined, null, 7, "k", [], {}, { k: 0 }, { k: 0, t: 0, v: 0, p: 0, b: 0 }]) expect(parseTally(raw)).toBeUndefined();
  });

  it("drops what is not a count: negative, fractional digits, text, not a number", () => {
    expect(parseTally({ k: -4, t: "2", v: Number.NaN, p: 2.9, b: Infinity })).toEqual({ kills: 0, turrets: 0, vaults: 0, prizes: 2, bounties: 0 });
    expect(parseTally({ k: -1 })).toBeUndefined();
  });
});

describe("tallyCounters", () => {
  it("shows only what is above zero, so a new life has a clean HUD", () => {
    expect(tallyCounters(undefined)).toEqual([]);
    expect(tallyCounters({ kills: 0, turrets: 0, vaults: 0, prizes: 0, bounties: 0 })).toEqual([]);
  });

  it("lists them in a fixed order whatever the order of the keys: kills, turrets, vaults, prizes, bounties", () => {
    const shown = tallyCounters({ bounties: 1, prizes: 2, vaults: 3, turrets: 4, kills: 5 });

    expect(shown.map((counter) => counter.kind)).toEqual(["kills", "turrets", "vaults", "prizes", "bounties"]);
    expect(shown.map((counter) => counter.count)).toEqual([5, 4, 3, 2, 1]);
    expect(TALLY_ORDER).toEqual(["kills", "turrets", "vaults", "prizes", "bounties"]);
  });

  it("skips the ones at zero and keeps the order of the rest", () => {
    expect(tallyCounters({ kills: 2, turrets: 0, vaults: 0, prizes: 1, bounties: 0 }).map((counter) => counter.kind)).toEqual(["kills", "prizes"]);
  });

  it("gives each a different icon from the sets the game ships, and a text key both languages have", () => {
    const shown = tallyCounters({ kills: 1, turrets: 1, vaults: 1, prizes: 1, bounties: 1 });

    expect(new Set(shown.map((counter) => counter.icon)).size).toBe(5);
    for (const counter of shown) {
      const [set, name] = counter.icon.split(":");
      expect(set).toBe("game-icons");
      expect(gameIconNames).toContain(name);
      const key = counter.labelKey.replace(/^game\.tally\./, "");
      expect(en.game.tally).toHaveProperty(key);
      expect(pt.game.tally).toHaveProperty(key);
    }
  });
});

describe("tallyKey", () => {
  it("is the same for the same tally and changes with any count, so the HUD is drawn again only when a number goes up", () => {
    const base = { kills: 1, turrets: 0, vaults: 0, prizes: 0, bounties: 0 };

    expect(tallyKey(base)).toBe(tallyKey({ ...base }));
    expect(tallyKey(base)).not.toBe(tallyKey({ ...base, kills: 2 }));
    expect(tallyKey(base)).not.toBe(tallyKey({ ...base, bounties: 1 }));
    expect(tallyKey(undefined)).toBe(tallyKey(null));
  });
});

describe("parseSnapshot and the tally of the own life (me)", () => {
  it("keeps no key for it in a snapshot that has none, so it is what it always was", () => {
    expect("me" in parseSnapshot(fixture)!).toBe(false);
  });

  it("keeps no key for it while everything is zero", () => {
    const raw = { ...clone(fixture), me: { k: 0 } };

    expect("me" in parseSnapshot(raw)!).toBe(false);
  });

  it("reads it", () => {
    const raw = { ...clone(fixture), me: { k: 2, t: 1 } };

    expect(parseSnapshot(raw)!.me).toEqual({ kills: 2, turrets: 1, vaults: 0, prizes: 0, bounties: 0 });
  });

  it("is ignored when it is not an object", () => {
    expect("me" in parseSnapshot({ ...clone(fixture), me: 5 })!).toBe(false);
  });
});
