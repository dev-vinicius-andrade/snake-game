import { describe, expect, it } from "vitest";
import {
  parseSkillSheet,
  parseSkillTree,
  skillAmount,
  skillBranchKey,
  skillBranches,
  skillNameKey,
  skillState,
  textOr,
  type Skill,
  type SkillSheet,
} from "./skills";

const aim: Skill = { id: "aim", branch: "shooting", effect: "Precision", perRank: 0.04, maxRanks: 5 };
const range: Skill = { id: "range", branch: "shooting", effect: "ShotRange", perRank: 0.03, maxRanks: 5, requires: "aim", requiresRank: 2 };
const magnet: Skill = { id: "magnet", branch: "harvest", effect: "Magnet", perRank: 6, maxRanks: 5 };
const regeneration: Skill = { id: "regeneration", branch: "body", effect: "Regeneration", perRank: 0.2, maxRanks: 5 };

const sheet = (ranks: Record<string, number>, free: number): SkillSheet => ({ level: 10, points: 9, spent: 9 - free, free, ranks });

describe("parseSkillTree", () => {
  it("reads the skills and the points a level gives, leaving out what it cannot use", () => {
    const tree = parseSkillTree({
      pointsPerLevel: 1,
      skills: [
        { id: "aim", branch: "shooting", effect: "Precision", perRank: 0.04, maxRanks: 5 },
        { id: "range", branch: "shooting", effect: "ShotRange", perRank: 0.03, maxRanks: 5, requires: "aim", requiresRank: 2 },
        { id: "fly", branch: "x", effect: "Flight", perRank: 1, maxRanks: 1 },
        { id: "", effect: "Armor", perRank: 1, maxRanks: 1 },
        { id: "bad", effect: "Armor", perRank: -1, maxRanks: 1 },
        "nonsense",
      ],
    });

    expect(tree).toEqual({ pointsPerLevel: 1, skills: [aim, range] });
  });

  it("is an empty tree for an answer that is not one", () => {
    expect(parseSkillTree(null)).toEqual({ pointsPerLevel: 1, skills: [] });
  });
});

describe("parseSkillSheet", () => {
  it("reads the level, the points and the ranks", () => {
    expect(parseSkillSheet({ level: 5, points: 4, spent: 3, free: 1, ranks: { aim: 2, range: 1, odd: -1, zero: 0 } })).toEqual({
      level: 5,
      points: 4,
      spent: 3,
      free: 1,
      ranks: { aim: 2, range: 1 },
    });
  });

  it("works out what is missing, and is a first level with nothing for nonsense", () => {
    expect(parseSkillSheet({ level: 3, points: 2, ranks: { aim: 1 } })).toEqual({ level: 3, points: 2, spent: 1, free: 1, ranks: { aim: 1 } });
    expect(parseSkillSheet("x")).toEqual({ level: 1, points: 0, spent: 0, free: 0, ranks: {} });
  });
});

describe("skillBranches", () => {
  it("groups the skills by branch in the order of the tree", () => {
    expect(skillBranches([aim, magnet, range])).toEqual([
      { id: "shooting", skills: [aim, range] },
      { id: "harvest", skills: [magnet] },
    ]);
  });
});

describe("skillState", () => {
  it("can take a point with a free one, below its cap and with what it needs", () => {
    expect(skillState(aim, sheet({ aim: 1 }, 2))).toEqual({ rank: 1, maxed: false, locked: false, canSpend: true });
  });

  it("is locked until the skill it needs has its ranks", () => {
    expect(skillState(range, sheet({ aim: 1 }, 2))).toEqual({ rank: 0, maxed: false, locked: true, canSpend: false });
    expect(skillState(range, sheet({ aim: 2 }, 2)).locked).toBe(false);
  });

  it("takes no point at its cap or without a free one", () => {
    expect(skillState(aim, sheet({ aim: 5 }, 2))).toEqual({ rank: 5, maxed: true, locked: false, canSpend: false });
    expect(skillState(aim, sheet({}, 0)).canSpend).toBe(false);
  });

  it("takes nothing without an account", () => {
    expect(skillState(aim, null)).toEqual({ rank: 0, maxed: false, locked: false, canSpend: false });
  });
});

describe("skillAmount", () => {
  it("says a share as a percent", () => {
    expect(skillAmount(aim, 5)).toEqual({ key: "skills.effects.Precision", amount: "20" });
    expect(skillAmount(range, 1)).toEqual({ key: "skills.effects.ShotRange", amount: "3" });
  });

  it("says the magnet in world units and regeneration in mass a minute", () => {
    expect(skillAmount(magnet, 3)).toEqual({ key: "skills.effects.Magnet", amount: "18" });
    expect(skillAmount(regeneration, 1)).toEqual({ key: "skills.effects.Regeneration", amount: "0.6" });
    expect(skillAmount(regeneration, 5)).toEqual({ key: "skills.effects.Regeneration", amount: "3" });
  });

  it("never says more than the cap gives", () => {
    expect(skillAmount(aim, 9).amount).toBe("20");
  });
});

describe("textOr", () => {
  it("gives the text of the key, or the fallback when there is none", () => {
    const texts: Record<string, string> = { "skills.names.aim": "Steady aim" };
    const text = (key: string) => texts[key] ?? key;

    expect(textOr(text, skillNameKey("aim"), "aim")).toBe("Steady aim");
    expect(textOr(text, skillNameKey("flight"), "flight")).toBe("flight");
    expect(skillBranchKey("body")).toBe("skills.branches.body");
  });
});
