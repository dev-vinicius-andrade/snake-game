/**
 * Which kind of build this is, and what follows from it. The site (the normal build) is served from the root of its own host, with
 * the server answering every path with index.html. The itch build (`vite build --mode itch`) is a folder that itch.io serves inside an
 * iframe, from a sub-folder of its own domain and without rewrites: so relative file paths, hash routing, and no sign in that leaves
 * the page. See docs/ITCH.md.
 *
 * Pure: vite.config.ts reads `viteBase` in node, the router and the components read `resolveBuildTarget()` in the browser.
 */
export const ITCH_MODE = "itch";

export interface BuildTargetEnv {
  /** Vite's mode: `itch` for the itch build, anything else is the site. */
  MODE?: string;
  /** The public address of the site, where invite links made in the itch build point. */
  VITE_PUBLIC_SITE_URL?: string;
  VITE_MANAGER_URL?: string;
}

export interface BuildTarget {
  kind: "site" | "itch";
  /** `web` is the browser's own path (needs the server to answer every path); `hash` keeps the route after `#`. */
  history: "web" | "hash";
  /** Vite `base`: where the built files are looked for. */
  base: "/" | "./";
  /** Social sign in leaves the page for the provider's; inside an iframe it cannot come back. */
  socialSignIn: boolean;
  /** Origin of the public site for invite links, or null to use the page's own origin. */
  publicSiteUrl: string | null;
}

export const viteBase = (mode: string | undefined): BuildTarget["base"] => (mode === ITCH_MODE ? "./" : "/");

function httpOrigin(value: string | undefined): string | null {
  const text = value?.trim();
  if (!text) return null;
  try {
    const url = new URL(text);
    return url.protocol === "https:" || url.protocol === "http:" ? url.origin : null;
  } catch {
    return null;
  }
}

function publicSite(env: BuildTargetEnv): string | null {
  const configured = env.VITE_PUBLIC_SITE_URL?.trim();
  if (configured) return httpOrigin(configured) === null ? null : configured.replace(/\/+$/, "");
  // A manager at an absolute address is, in practice, the site's own host (the site serves it at /api).
  return httpOrigin(env.VITE_MANAGER_URL);
}

export function resolveBuildTarget(env: BuildTargetEnv = import.meta.env): BuildTarget {
  if (env.MODE !== ITCH_MODE) return { kind: "site", history: "web", base: "/", socialSignIn: true, publicSiteUrl: null };
  return { kind: "itch", history: "hash", base: "./", socialSignIn: false, publicSiteUrl: publicSite(env) };
}

/** Where an invite link points: the public site when the build knows one, else the page that makes the link. */
export const inviteOrigin = (target: BuildTarget, pageOrigin: string): string => target.publicSiteUrl ?? pageOrigin;
