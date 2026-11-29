import { shallowRef, type ShallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { COSMETIC_TEXTS } from "@/game/cosmeticTexts";
import { cosmeticLookup, parseCosmetics, type Cosmetic, type CosmeticKind, type CosmeticLookup } from "@/render/cosmetics";
import { axiosHttp, type AccountHttp } from "./useAccount";

export interface UseCosmeticsOptions {
  managerUrl?: string;
  http?: AccountHttp;
}

interface Shop {
  cosmetics: ShallowRef<Cosmetic[]>;
  find: CosmeticLookup;
  pending: Promise<void> | null;
}

/**
 * The shop is the same for everybody and seldom changes: one list for the whole page, per manager, so the game, the shop and the lobby
 * ask for it once between them.
 */
const shops = new Map<string, Shop>();

export function clearCosmeticsCache() {
  shops.clear();
}

function shopOf(base: string): Shop {
  let shop = shops.get(base);
  if (!shop) {
    shop = { cosmetics: shallowRef<Cosmetic[]>([]), find: () => undefined, pending: null };
    shops.set(base, shop);
  }
  return shop;
}

/** The name of a cosmetic: what an administrator wrote for the language, else the name the site has for it, else its id. */
export function cosmeticName(cosmetic: Pick<Cosmetic, "id" | "names">, locale: string): string {
  return cosmetic.names[locale] ?? COSMETIC_TEXTS[locale]?.[cosmetic.id] ?? COSMETIC_TEXTS.en[cosmetic.id] ?? cosmetic.id;
}

/**
 * The cosmetics of the game (docs/COSMETICS.md): what the shop sells and what the renderer looks up to draw a snake that wears one.
 * Until it is loaded, and when it cannot be, nothing is found and every snake is drawn plain.
 */
export function useCosmetics(options: UseCosmeticsOptions = {}) {
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");
  const shop = shopOf(base);

  /** Never rejects. A failure is not kept: the next call asks again. */
  function load(): Promise<void> {
    shop.pending ??= http
      .request({ method: "GET", url: `${base}/cosmetics` })
      .then((reply) => {
        if (reply.status !== 200) throw new Error("Could not load the cosmetics");
        shop.cosmetics.value = parseCosmetics(reply.data);
        shop.find = cosmeticLookup(shop.cosmetics.value);
      })
      .catch(() => {
        shop.pending = null;
      });
    return shop.pending;
  }

  /** The same function for the life of the page, so the renderer can keep it: it reads the list as it is when asked. */
  const lookup: CosmeticLookup = (id: string | undefined, kind: CosmeticKind) => shop.find(id, kind);

  return { cosmetics: shop.cosmetics, lookup, load };
}
