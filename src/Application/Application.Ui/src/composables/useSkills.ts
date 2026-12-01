import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { parseSkillSheet, parseSkillTree, type SkillSheet, type SkillTree } from "@/game/skills";
import { axiosHttp, clearStoredAccountToken, readStoredAccountToken, tokenRejected, type AccountCall, type AccountHttp, type AccountStorage } from "./useAccount";

export type SkillsStatus = "idle" | "loading" | "ready" | "signedOut" | "error";

export interface UseSkillsOptions {
  managerUrl?: string;
  http?: AccountHttp;
  storage?: AccountStorage;
}

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null;

/**
 * The skill tree (docs/PROGRESSION.md): anyone reads the tree; the signed-in player reads where it stands, spends a point and takes them
 * all back. A 401 means signed out.
 */
export function useSkills(options: UseSkillsOptions = {}) {
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");

  const status = shallowRef<SkillsStatus>("idle");
  const tree = shallowRef<SkillTree>({ pointsPerLevel: 1, skills: [] });
  const sheet = shallowRef<SkillSheet | null>(null);

  function signedOut(rejected: boolean) {
    if (rejected) {
      clearStoredAccountToken(options.storage);
      tokenRejected.value = true;
    }
    sheet.value = null;
    status.value = "signedOut";
  }

  function take(data: unknown) {
    tree.value = parseSkillTree(data);
    sheet.value = parseSkillSheet(data);
    status.value = "ready";
  }

  /** The tree alone, for a guest: what it would get with an account. */
  async function loadTree(): Promise<void> {
    try {
      const reply = await http.request({ method: "GET", url: `${base}/skills` });
      if (reply.status === 200) tree.value = parseSkillTree(reply.data);
    } catch {
      // The page says the tree could not be read when it has no skills.
    }
  }

  /** Never rejects: `status` tells what happened. */
  async function load(): Promise<void> {
    const token = readStoredAccountToken(options.storage);
    if (!token) {
      signedOut(false);
      return loadTree();
    }
    if (sheet.value === null) status.value = "loading";
    try {
      const reply = await http.request({ method: "GET", url: `${base}/accounts/me/skills`, token });
      if (reply.status === 401) {
        signedOut(true);
        return loadTree();
      }
      if (reply.status !== 200) throw new Error("Could not load the skills");
      take(reply.data);
    } catch {
      status.value = "error";
      if (tree.value.skills.length === 0) await loadTree();
    }
  }

  /** Asks for a change and takes the sheet the manager answers with. Null when it was done, else why not. */
  async function change(call: Omit<AccountCall, "token">): Promise<string | null> {
    const token = readStoredAccountToken(options.storage);
    if (!token) {
      signedOut(false);
      return "invalidToken";
    }
    try {
      const reply = await http.request({ ...call, token });
      if (reply.status === 200) {
        take(reply.data);
        return null;
      }
      if (reply.status === 401) signedOut(true);
      const error = isRecord(reply.data) ? reply.data.error : undefined;
      return typeof error === "string" && error !== "" ? error : "failed";
    } catch {
      return "failed";
    }
  }

  const spend = (id: string) => change({ method: "POST", url: `${base}/accounts/me/skills/${encodeURIComponent(id)}/spend` });

  const reset = () => change({ method: "POST", url: `${base}/accounts/me/skills/reset` });

  return { status, tree, sheet, load, spend, reset };
}
