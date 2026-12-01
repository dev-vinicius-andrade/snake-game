import { describe, expect, it } from "vitest";
import { ITCH_MODE, inviteOrigin, resolveBuildTarget, viteBase } from "./buildTarget";

describe("resolveBuildTarget", () => {
  it("keeps the site as it is for the normal build", () => {
    expect(resolveBuildTarget({ MODE: "production" })).toEqual({
      kind: "site",
      history: "web",
      base: "/",
      socialSignIn: true,
      publicSiteUrl: null,
    });
  });

  it("treats the dev server and the test runner as the site", () => {
    expect(resolveBuildTarget({ MODE: "development" }).kind).toBe("site");
    expect(resolveBuildTarget({ MODE: "test" }).kind).toBe("site");
    expect(resolveBuildTarget({}).kind).toBe("site");
  });

  it("ignores the public site url outside the itch build, so the site's own invite links do not change", () => {
    expect(resolveBuildTarget({ MODE: "production", VITE_PUBLIC_SITE_URL: "https://elsewhere.example" }).publicSiteUrl).toBeNull();
  });

  it("uses hash routing, relative files and no redirecting sign in for itch", () => {
    const target = resolveBuildTarget({ MODE: ITCH_MODE, VITE_PUBLIC_SITE_URL: "https://snake.example.com/" });

    expect(target).toEqual({
      kind: "itch",
      history: "hash",
      base: "./",
      socialSignIn: false,
      publicSiteUrl: "https://snake.example.com",
    });
  });

  it("trims the public site url and drops trailing slashes", () => {
    expect(resolveBuildTarget({ MODE: ITCH_MODE, VITE_PUBLIC_SITE_URL: "  https://snake.example.com//  " }).publicSiteUrl).toBe(
      "https://snake.example.com"
    );
  });

  it("falls back to the origin of an absolute manager url when the itch build has no public site url", () => {
    expect(resolveBuildTarget({ MODE: ITCH_MODE, VITE_MANAGER_URL: "https://snake.example.com/api" }).publicSiteUrl).toBe(
      "https://snake.example.com"
    );
  });

  it.each([undefined, "", "   ", "/api", "not a url"])("has no public site url for itch when nothing absolute is given (%j)", (manager) => {
    expect(resolveBuildTarget({ MODE: ITCH_MODE, VITE_MANAGER_URL: manager }).publicSiteUrl).toBeNull();
  });

  it("does not take a public site url that is not http or https", () => {
    expect(resolveBuildTarget({ MODE: ITCH_MODE, VITE_PUBLIC_SITE_URL: "javascript:alert(1)" }).publicSiteUrl).toBeNull();
  });
});

describe("viteBase", () => {
  it("is the root for every mode but itch", () => {
    expect(viteBase("production")).toBe("/");
    expect(viteBase("development")).toBe("/");
  });

  it("is relative for itch, which serves the game from a sub-folder", () => {
    expect(viteBase(ITCH_MODE)).toBe("./");
  });
});

describe("inviteOrigin", () => {
  it("is the page's own origin on the site", () => {
    expect(inviteOrigin(resolveBuildTarget({ MODE: "production" }), "https://snake.example.com")).toBe("https://snake.example.com");
  });

  it("is the public site in the itch build, because the itch page cannot be opened into a room", () => {
    const target = resolveBuildTarget({ MODE: ITCH_MODE, VITE_PUBLIC_SITE_URL: "https://snake.example.com" });

    expect(inviteOrigin(target, "https://html-classic.itch.zone")).toBe("https://snake.example.com");
  });

  it("falls back to the page's origin when the itch build knows no public site", () => {
    expect(inviteOrigin(resolveBuildTarget({ MODE: ITCH_MODE }), "https://html-classic.itch.zone")).toBe("https://html-classic.itch.zone");
  });
});
