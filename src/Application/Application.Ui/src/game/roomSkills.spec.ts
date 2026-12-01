import { describe, expect, it } from "vitest";
import { skillCapKey, skillOfferOf, withSkills } from "./roomSkills";

describe("skillOfferOf", () => {
  it("reads the caps a host may pick and the one to start with", () => {
    expect(skillOfferOf({ caps: [1, 0, 0.5], defaultCap: 0 })).toEqual({ caps: [0, 0.5, 1], defaultCap: 0 });
  });

  it("starts with the lowest when the default is not one of them", () => {
    expect(skillOfferOf({ caps: [0, 1], defaultCap: 0.7 })).toEqual({ caps: [0, 1], defaultCap: 0 });
  });

  it("is no offer when the manager says none, or nothing usable", () => {
    expect(skillOfferOf(undefined)).toBeUndefined();
    expect(skillOfferOf({ caps: [] })).toBeUndefined();
    expect(skillOfferOf({ caps: [2, -1, "1"] })).toBeUndefined();
    expect(skillOfferOf({ caps: [0] })).toBeUndefined();
  });
});

describe("skillCapKey", () => {
  it("names none, half and full, and a percent for any other", () => {
    expect(skillCapKey(0).key).toBe("rooms.skills.caps.none");
    expect(skillCapKey(0.5).key).toBe("rooms.skills.caps.half");
    expect(skillCapKey(1).key).toBe("rooms.skills.caps.full");
    expect(skillCapKey(0.25)).toEqual({ key: "rooms.skills.caps.share", percent: 25 });
  });
});

describe("withSkills", () => {
  const offer = { caps: [0, 0.5, 1], defaultCap: 1 };

  it("adds the cap to the other choices when it is less than in full", () => {
    expect(withSkills({ turret: "off" }, 0.5, offer)).toEqual({ turret: "off", skills: "0.5" });
    expect(withSkills(undefined, 0, offer)).toEqual({ skills: "0" });
  });

  it("sends nothing of skills that count in full, or when the manager offers no choice", () => {
    expect(withSkills({ turret: "off" }, 1, offer)).toEqual({ turret: "off" });
    expect(withSkills(undefined, 1, offer)).toBeUndefined();
    expect(withSkills(undefined, 0, undefined)).toBeUndefined();
    expect(withSkills(undefined, 0.3, offer)).toBeUndefined();
  });
});
