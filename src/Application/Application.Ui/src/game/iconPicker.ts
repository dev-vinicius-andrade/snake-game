import extraNames from "./extraIconNames.json";
import gameNames from "./gameIconNames.json";
import { EXTRA_ICON_SETS, GAME_ICON_PREFIX } from "./gameIcons";

/**
 * A name of an icon the server accepts (the manager's IconNames): a set prefix and a name of small letters and digits joined by single dashes, or `mdi-` and such a
 * name. The sets that ship are `game-icons:`, `pixelarticons:` and `ph:`; any Material Design Icons name can still be typed.
 */
export const ICON_NAME = /^(game-icons:|pixelarticons:|ph:|mdi-)[a-z0-9]+(-[a-z0-9]+)*$/;

export const isIconName = (icon: string | null | undefined): boolean => !!icon && ICON_NAME.test(icon);

/** The icons of one set that ships, every name written with its prefix, alphabetical. */
export interface IconGroup {
  /** `game-icons:`, `pixelarticons:` or `ph:`. */
  prefix: string;
  names: string[];
}

const prefixed = (prefix: string, names: readonly string[]): string[] => names.map((name) => `${prefix}${name}`).sort();

/** Every icon that ships, by set: the game icons, then Pixelarticons, then Phosphor. */
export function iconGroups(): IconGroup[] {
  const lists = extraNames as Record<string, string[]>;
  return [
    { prefix: GAME_ICON_PREFIX, names: prefixed(GAME_ICON_PREFIX, gameNames) },
    ...EXTRA_ICON_SETS.map((set) => ({ prefix: set.prefix, names: prefixed(set.prefix, lists[set.prefix.slice(0, -1)] ?? []) })),
  ];
}

/** The groups cut to the names that hold what was searched for (any case; the prefix may be part of it); a set with none left is dropped. */
export function filterIconGroups(groups: readonly IconGroup[], search: string): IconGroup[] {
  const needle = search.trim().toLowerCase();
  if (!needle) return groups.map((group) => ({ ...group }));
  return groups.map((group) => ({ prefix: group.prefix, names: group.names.filter((name) => name.includes(needle)) })).filter((group) => group.names.length > 0);
}
