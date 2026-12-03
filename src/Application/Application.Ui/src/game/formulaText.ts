/** Puts a name where the cursor is (replacing what is selected) and says where the cursor goes after it. */
export function insertName(text: string, start: number | null | undefined, end: number | null | undefined, name: string): { text: string; caret: number } {
  const from = clamp(start ?? text.length, 0, text.length);
  const to = clamp(end ?? from, from, text.length);
  return { text: text.slice(0, from) + name + text.slice(to), caret: from + name.length };
}

const clamp = (value: number, low: number, high: number) => Math.min(Math.max(value, low), high);

/** The character position an error message names (`at position 12`, `column 3`), counted from 0; null when it names none. */
export function errorPosition(message: string | undefined): number | null {
  const match = /\b(?:position|pos\.?|column|col\.?|char(?:acter)?)\s*:?\s*(\d+)/i.exec(message ?? "");
  return match ? Number(match[1]) : null;
}

/** The part of the expression around an error position, split so the character at it can be marked. */
export function errorExcerpt(text: string, position: number, radius = 24): { before: string; at: string; after: string } {
  const at = clamp(position, 0, text.length);
  const from = Math.max(0, at - radius);
  const to = Math.min(text.length, at + 1 + radius);
  const flat = (part: string) => part.replace(/\s/g, " ");
  return {
    before: (from > 0 ? "…" : "") + flat(text.slice(from, at)),
    // Past the end (a formula that stops too soon): a space marks where something was expected.
    at: at < text.length ? flat(text[at]) : " ",
    after: flat(text.slice(at + 1, to)) + (to < text.length ? "…" : ""),
  };
}
