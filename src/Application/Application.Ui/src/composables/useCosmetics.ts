import { shallowRef, type ShallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { COSMETIC_TEXTS } from "@/game/cosmeticTexts";
import { parseCosmetics, type Cosmetic, type CosmeticKind, type CosmeticLookup } from "@/render/cosmetics";
import { axiosHttp, type AccountHttp } from "./useAccount";

export interface UseCosmeticsOptions {
  managerUrl?: string;
  http?: AccountHttp;
}

interface Shop {
  /** What is in the shop now. */
  cosmetics: ShallowRef<Cosmetic[]>;
  /** What was looked up by id and is not in the shop: something that left it, which a snake still wears or a player still owns. */
  others: ShallowRef<Cosmetic[]>;
  /** Everything known, by id: the shop and what was looked up. */
  known: Map<string, Cosmetic>;
  /** The ids already asked for, found or not: none is asked for twice. */
  asked: Set<string>;
  /** The ids waiting to be asked for together. */
  waiting: string[];
  loaded: boolean;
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
    shop = { cosmetics: shallowRef<Cosmetic[]>([]), others: shallowRef<Cosmetic[]>([]), known: new Map(), asked: new Set(), waiting: [], loaded: false, pending: null };
    shops.set(base, shop);
  }
  return shop;
}

/** The most ids asked for in one call; the manager takes no more. */
const MAX_LOOKED_UP = 50;

/** The name of a cosmetic: what an administrator wrote for the language, else the name the site has for it, else its id. */
export function cosmeticName(cosmetic: Pick<Cosmetic, "id" | "names">, locale: string): string {
  return cosmetic.names[locale] ?? COSMETIC_TEXTS[locale]?.[cosmetic.id] ?? cosmetic.names.en ?? COSMETIC_TEXTS.en[cosmetic.id] ?? cosmetic.id;
}

/**
 * The cosmetics of the game (docs/COSMETICS.md): what the shop sells and what the renderer looks up to draw a snake that wears one.
 * Until it is loaded, and when it cannot be, nothing is found and every snake is drawn plain. The shop lists what is on sale; a
 * cosmetic that left it (one made for a day, see "Drops and uniques") is asked for by id the first time something needs it.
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
        for (const cosmetic of shop.cosmetics.value) shop.known.set(cosmetic.id, cosmetic);
        shop.loaded = true;
      })
      .catch(() => {
        shop.pending = null;
      });
    return shop.pending;
  }

  /**
   * Makes the cosmetics of the ids known, asking the manager for the ones that are not. Never rejects; an id nobody knows, or one that
   * could not be asked for, stays unknown and is not asked for again.
   */
  async function ensure(ids: readonly string[]): Promise<void> {
    const missing = [...new Set(ids)].filter((id) => id !== "" && !shop.known.has(id) && !shop.asked.has(id));
    for (let from = 0; from < missing.length; from += MAX_LOOKED_UP) {
      const batch = missing.slice(from, from + MAX_LOOKED_UP);
      batch.forEach((id) => shop.asked.add(id));
      try {
        const reply = await http.request({ method: "GET", url: `${base}/cosmetics?ids=${batch.map(encodeURIComponent).join(",")}` });
        if (reply.status !== 200) continue;
        const found = parseCosmetics(reply.data).filter((cosmetic) => !shop.known.has(cosmetic.id));
        found.forEach((cosmetic) => shop.known.set(cosmetic.id, cosmetic));
        if (found.length > 0) shop.others.value = [...shop.others.value, ...found];
      } catch {
        // Drawn plain, as an id nobody knows is.
      }
    }
  }

  /** Asks for an id the renderer did not find, together with the others of the same moment. */
  function askLater(id: string) {
    shop.asked.add(id);
    shop.waiting.push(id);
    if (shop.waiting.length > 1) return;
    void Promise.resolve().then(() => {
      const ids = shop.waiting.splice(0);
      ids.forEach((waiting) => shop.asked.delete(waiting));
      return ensure(ids);
    });
  }

  /**
   * The same function for the life of the page, so the renderer can keep it: it reads what is known when asked. It is asked on every
   * frame, so an id it does not know costs one look in a set after the first time.
   */
  const lookup: CosmeticLookup = (id: string | undefined, kind: CosmeticKind) => {
    if (id === undefined) return undefined;
    const found = shop.known.get(id);
    if (!found && shop.loaded && !shop.asked.has(id)) askLater(id);
    return found?.kind === kind ? found : undefined;
  };

  return { cosmetics: shop.cosmetics, others: shop.others, lookup, load, ensure };
}
