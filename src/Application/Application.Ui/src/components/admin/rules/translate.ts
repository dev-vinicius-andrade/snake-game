import { getText } from "@/helpers";
import i18n from "@/plugins/i18n";

/**
 * The text of a locale key, or null when the locale has none: for labels the server already gives in English. A path that names a group of
 * texts rather than one text is found by `te` but has no text (vue-i18n answers the path itself), so it is null too.
 */
export const translate = (path: string): string | null => {
  if (!i18n.global.te(path)) return null;
  const text = getText({ key: path });
  return text === path ? null : text;
};
