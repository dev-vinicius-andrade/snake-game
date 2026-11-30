import { describe, expect, it } from "vitest";
import { botCountChoices, botLimit, botOfferOf, botsBody, clampBotChoice, defaultBotChoice, DEFAULT_BOT_COUNT, withBots } from "./roomBots";

const offer = { difficulties: ["easy", "normal", "hard"] as const, defaultDifficulty: "normal" as const, max: 63 };

describe("defaultBotChoice", () => {
  it("has no bots, a few once they are switched on, of the normal difficulty", () => {
    expect(defaultBotChoice()).toEqual({ enabled: false, count: DEFAULT_BOT_COUNT, difficulty: "normal" });
    expect(DEFAULT_BOT_COUNT).toBe(3);
  });
});

describe("botLimit", () => {
  it("leaves the place of the host: up to the max players minus one", () => {
    expect(botLimit(8)).toBe(7);
    expect(botLimit(2)).toBe(1);
  });

  it("takes the server default as the most a host can pick", () => {
    expect(botLimit(0)).toBe(29);
  });

  it("never goes over what the server takes", () => {
    expect(botLimit(64, 10)).toBe(10);
  });
});

describe("botCountChoices", () => {
  it("offers one bot up to the limit", () => {
    expect(botCountChoices(4)).toEqual([1, 2, 3]);
    expect(botCountChoices(2)).toEqual([1]);
  });
});

describe("clampBotChoice", () => {
  it("brings the count under a smaller limit, and keeps the rest", () => {
    expect(clampBotChoice({ enabled: true, count: 5, difficulty: "hard" }, 4)).toEqual({ enabled: true, count: 3, difficulty: "hard" });
  });

  it("leaves a count that fits alone", () => {
    const choice = { enabled: true, count: 2, difficulty: "easy" as const };
    expect(clampBotChoice(choice, 8)).toBe(choice);
  });
});

describe("botsBody", () => {
  it("says nothing while the bots are off", () => {
    expect(botsBody(defaultBotChoice(), 8)).toBeUndefined();
  });

  it("sends the count and the difficulty, as the manager reads them", () => {
    expect(botsBody({ enabled: true, count: 3, difficulty: "hard" }, 8)).toEqual({ bots: "3", botDifficulty: "hard" });
  });

  it("never asks for more bots than leave the place of the host", () => {
    expect(botsBody({ enabled: true, count: 9, difficulty: "easy" }, 4)).toEqual({ bots: "3", botDifficulty: "easy" });
  });
});

describe("withBots", () => {
  it("adds the bots to the other choices of the room", () => {
    expect(withBots({ turret: "off" }, { enabled: true, count: 2, difficulty: "normal" }, 8, offer)).toEqual({
      turret: "off",
      bots: "2",
      botDifficulty: "normal",
    });
  });

  it("is nothing when nothing was chosen", () => {
    expect(withBots(undefined, defaultBotChoice(), 8, offer)).toBeUndefined();
  });

  it("sends no bots to a server that does not offer them", () => {
    expect(withBots({ turret: "off" }, { enabled: true, count: 2, difficulty: "normal" }, 8, undefined)).toEqual({ turret: "off" });
    expect(withBots(undefined, { enabled: true, count: 2, difficulty: "normal" }, 8, undefined)).toBeUndefined();
  });
});

describe("botOfferOf", () => {
  it("reads what the manager offers", () => {
    expect(botOfferOf({ difficulties: ["easy", "normal", "hard"], defaultDifficulty: "normal", max: 63 })).toEqual(offer);
  });

  it("keeps only the difficulties it knows, and starts from one of them", () => {
    expect(botOfferOf({ difficulties: ["easy", "brutal", 3], defaultDifficulty: "brutal" })).toEqual({
      difficulties: ["easy"],
      defaultDifficulty: "easy",
      max: 63,
    });
    expect(botOfferOf({ difficulties: ["hard", "normal"], defaultDifficulty: "easy" })?.defaultDifficulty).toBe("normal");
  });

  it("is nothing from a manager that does not offer bots", () => {
    expect(botOfferOf(undefined)).toBeUndefined();
    expect(botOfferOf(null)).toBeUndefined();
    expect(botOfferOf({ difficulties: [] })).toBeUndefined();
    expect(botOfferOf("bots")).toBeUndefined();
  });
});
