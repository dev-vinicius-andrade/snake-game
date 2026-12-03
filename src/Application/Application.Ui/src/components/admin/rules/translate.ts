import { getText } from "@/helpers";
import i18n from "@/plugins/i18n";

/** The text of a locale key, or null when the locale has none: for labels the server already gives in English. */
export const translate = (path: string): string | null => (i18n.global.te(path) ? getText({ key: path }) : null);
