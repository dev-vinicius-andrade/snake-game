import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { COSMETIC_KINDS, type CosmeticKind } from "@/render/cosmetics";
import { axiosHttp, clearStoredAccountToken, readStoredAccountToken, tokenRejected, type AccountCall, type AccountHttp, type AccountStorage } from "./useAccount";

export type WalletStatus = "idle" | "loading" | "ready" | "signedOut" | "error";

/** What an account has (docs/COSMETICS.md): its coins, the ids of the cosmetics it bought, and the one it wears of each kind. */
export interface Wallet {
  coins: number;
  owned: string[];
  equipped: Partial<Record<CosmeticKind, string>>;
}

export interface UseWalletOptions {
  managerUrl?: string;
  http?: AccountHttp;
  storage?: AccountStorage;
}

/** Why the manager refused (`notEnoughCoins`, `alreadyOwned`, `notOwned`, `notFound`...), or `failed` when it could not be asked. */
export type WalletRefusal = string;

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null;

export function parseWallet(data: unknown): Wallet {
  const body = isRecord(data) ? data : {};
  const worn = isRecord(body.equipped) ? body.equipped : {};
  const equipped: Wallet["equipped"] = {};
  for (const kind of COSMETIC_KINDS) {
    const id = worn[kind];
    if (typeof id === "string" && id !== "") equipped[kind] = id;
  }
  return {
    coins: typeof body.coins === "number" && Number.isFinite(body.coins) && body.coins > 0 ? Math.floor(body.coins) : 0,
    owned: Array.isArray(body.owned) ? body.owned.filter((id): id is string => typeof id === "string" && id !== "") : [],
    equipped,
  };
}

/** The signed-in player's coins and cosmetics: read, buy, wear. A 401 means signed out. */
export function useWallet(options: UseWalletOptions = {}) {
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");

  const status = shallowRef<WalletStatus>("idle");
  const wallet = shallowRef<Wallet | null>(null);

  function signedOut(rejected: boolean) {
    if (rejected) {
      clearStoredAccountToken(options.storage);
      tokenRejected.value = true;
    }
    wallet.value = null;
    status.value = "signedOut";
  }

  /** Never rejects: `status` tells what happened. */
  async function load(): Promise<void> {
    const token = readStoredAccountToken(options.storage);
    if (!token) return signedOut(false);
    if (wallet.value === null) status.value = "loading";
    try {
      const reply = await http.request({ method: "GET", url: `${base}/accounts/me/wallet`, token });
      if (reply.status === 401) return signedOut(true);
      if (reply.status !== 200) throw new Error("Could not load the wallet");
      wallet.value = parseWallet(reply.data);
      status.value = "ready";
    } catch {
      status.value = "error";
    }
  }

  /** Asks for a change and takes the wallet the manager answers with. Null when it was done, else why not. */
  async function change(call: Omit<AccountCall, "token">): Promise<WalletRefusal | null> {
    const token = readStoredAccountToken(options.storage);
    if (!token) {
      signedOut(false);
      return "invalidToken";
    }
    try {
      const reply = await http.request({ ...call, token });
      if (reply.status === 200) {
        wallet.value = parseWallet(reply.data);
        status.value = "ready";
        return null;
      }
      if (reply.status === 401) signedOut(true);
      const error = isRecord(reply.data) ? reply.data.error : undefined;
      return typeof error === "string" && error !== "" ? error : "failed";
    } catch {
      return "failed";
    }
  }

  const buy = (id: string) => change({ method: "POST", url: `${base}/accounts/me/cosmetics/${encodeURIComponent(id)}/buy` });

  /** Wears the cosmetic as the one of its kind; null wears none of that kind. */
  const equip = (kind: CosmeticKind, id: string | null) => change({ method: "PUT", url: `${base}/accounts/me/equipped/${kind}`, body: { id } });

  return { status, wallet, load, buy, equip };
}
