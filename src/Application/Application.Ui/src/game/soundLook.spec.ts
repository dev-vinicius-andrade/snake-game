import { describe, expect, it } from "vitest";
import { wornSounds } from "./soundLook";
import { parseCosmetics, type Cosmetic } from "@/render/cosmetics";

const shop = parseCosmetics([
  { id: "music-calm", kind: "music", price: 500, colors: [], step: 1, style: "calm" },
  { id: "eat-bubble", kind: "eat", price: 50, colors: [], step: 1, style: "bubble" },
  { id: "kill-zap", kind: "kill", price: 80, colors: [], step: 1, style: "from-the-future" },
]);
const find = (id: string | undefined, kind: Cosmetic["kind"]) => shop.find((item) => item.id === id && item.kind === kind);

describe("the sound cosmetics of the shop", () => {
  it("are kept with no colours, and a style this client has no recipe for is dropped", () => {
    expect(shop).toHaveLength(3);
    expect(shop.every((item) => item.colors.length === 0)).toBe(true);
    expect(shop[2].style).toBeUndefined();
  });

  it("are refused when they carry a bad colour list that other kinds would need", () => {
    expect(parseCosmetics([{ id: "x", kind: "eyes", price: 1, colors: [], step: 1 }])).toEqual([]);
  });
});

describe("what a player wears of sound", () => {
  it("is the style of each worn one", () => {
    expect(wornSounds({ music: "music-calm", eat: "eat-bubble" }, find)).toEqual({ music: "calm", eat: "bubble" });
  });

  it("is nothing for an unknown id, an unknown style or no wallet", () => {
    expect(wornSounds({ kill: "kill-zap", music: "gone" }, find)).toEqual({});
    expect(wornSounds(null, find)).toEqual({});
  });
});
