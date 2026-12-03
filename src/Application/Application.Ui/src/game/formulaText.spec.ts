import { describe, expect, it } from "vitest";
import { errorExcerpt, errorPosition, insertName } from "./formulaText";

describe("insertName", () => {
  it("puts the name at the cursor and moves the cursor after it", () => {
    expect(insertName("max(, 1)", 4, 4, "mass")).toEqual({ text: "max(mass, 1)", caret: 8 });
  });

  it("replaces the selection", () => {
    expect(insertName("a + bb", 4, 6, "mass")).toEqual({ text: "a + mass", caret: 8 });
  });

  it("appends when the cursor is unknown, and keeps positions inside the text", () => {
    expect(insertName("1 + ", null, null, "mass")).toEqual({ text: "1 + mass", caret: 8 });
    expect(insertName("ab", 9, 12, "x")).toEqual({ text: "abx", caret: 3 });
  });
});

describe("errorPosition", () => {
  it("reads the position a message names", () => {
    expect(errorPosition("Unknown name 'mas' at position 4")).toBe(4);
    expect(errorPosition("Expected ')' (column 12)")).toBe(12);
    expect(errorPosition("Position: 0: empty")).toBe(0);
  });

  it("is null when the message names none", () => {
    expect(errorPosition("Result 2000000 is above the maximum 1000000")).toBeNull();
    expect(errorPosition(undefined)).toBeNull();
  });
});

describe("errorExcerpt", () => {
  it("splits the text around the position", () => {
    expect(errorExcerpt("max(mas, 1)", 4)).toEqual({ before: "max(", at: "m", after: "as, 1)" });
  });

  it("marks a space past the end", () => {
    expect(errorExcerpt("max(mass", 8)).toEqual({ before: "max(mass", at: " ", after: "" });
  });

  it("shortens long text with ellipses and flattens line breaks", () => {
    expect(errorExcerpt("aaaaaaaaaa\nbcccccccccc", 11, 3)).toEqual({ before: "…aa ", at: "b", after: "ccc…" });
  });
});
