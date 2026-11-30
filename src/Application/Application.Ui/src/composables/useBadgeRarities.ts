import { shallowRef } from "vue";
import { badgeRarities, type BadgeRarity } from "@/game/badges";
import { useBadges, type UseBadgesOptions } from "./useBadges";

/** How rare each badge is, read once for the page and shared by every badge on it. Empty until it is read. */
const known = shallowRef<ReadonlyMap<string, BadgeRarity>>(new Map());
let reading: Promise<void> | null = null;

/** Forgets what was read. For tests. */
export function resetBadgeRarities() {
  known.value = new Map();
  reading = null;
}

/**
 * How rare the badge next to a name is, which is what colours it. The list of badges says how many players hold each; it is asked
 * for once, whichever badge asks first, and a failure only leaves the badges in their plain colour until the next one asks.
 */
export function useBadgeRarities(options: UseBadgesOptions = {}) {
  async function read(): Promise<void> {
    const badges = useBadges(options);
    await badges.load();
    if (badges.catalog.value) known.value = badgeRarities(badges.catalog.value);
    else reading = null;
  }

  /** Never rejects. */
  function load(): Promise<void> {
    reading ??= read();
    return reading;
  }

  const rarityOf = (id: string | null | undefined): BadgeRarity | null => (id ? known.value.get(id) ?? null : null);

  return { load, rarityOf };
}
