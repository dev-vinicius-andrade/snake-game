import { describe, expect, it } from "vitest";
import type { Cosmetic } from "@/render/cosmetics";
import { shopShelves } from "./shop";

const item = (id: string, kind: Cosmetic["kind"]): Cosmetic => ({ id, kind, price: 10, colors: kind === "background" ? ["#000000", "#111111"] : ["#ffffff"], step: 1, names: {} });
const cosmetics = [item("bg-a", "background"), item("skin-a", "skin"), item("skin-b", "skin")];

describe("shopShelves", () => {
  it("puts the cosmetics on a shelf per kind, skins first, in the order they are listed, and leaves out an empty shelf", () => {
    const shelves = shopShelves(cosmetics, null);

    expect(shelves.map((shelf) => [shelf.kind, shelf.entries.map((entry) => entry.cosmetic.id)])).toEqual([
      ["skin", ["skin-a", "skin-b"]],
      ["background", ["bg-a"]],
    ]);
  });

  it("says what the player owns and wears", () => {
    const [skins] = shopShelves(cosmetics, { owned: ["skin-a", "skin-b"], equipped: { skin: "skin-b" } });

    expect(skins.entries.map((entry) => [entry.owned, entry.equipped])).toEqual([
      [true, false],
      [true, true],
    ]);
  });

  it("owns nothing for nobody signed in", () => {
    expect(shopShelves(cosmetics, null).flatMap((shelf) => shelf.entries).some((entry) => entry.owned || entry.equipped)).toBe(false);
  });

  it("does not take a cosmetic worn as another kind for worn", () => {
    const [skins] = shopShelves(cosmetics, { owned: ["skin-a"], equipped: { glow: "skin-a" } });

    expect(skins.entries[0].equipped).toBe(false);
  });
});
