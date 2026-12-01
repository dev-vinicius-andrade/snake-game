/**
 * How much the skills of accounts count in a private room (docs/PROGRESSION.md): the host picks it among what the manager offers
 * (`skills` in `GET /gameplay/toggles`), from 0 (not at all) to 1 (in full, as in open rooms and by default). It travels with the other choices of the
 * room as `skills`, and only when it is less than 1: a room that says nothing counts them in full.
 */
export interface SkillOffer {
  caps: number[];
  defaultCap: number;
}

const isCap = (value: unknown): value is number => typeof value === "number" && Number.isFinite(value) && value >= 0 && value <= 1;

/** Reads `skills` of `GET /gameplay/toggles`. Undefined when the manager offers no choice, or nothing it says can be used. */
export function skillOfferOf(raw: unknown): SkillOffer | undefined {
  if (typeof raw !== "object" || raw === null || Array.isArray(raw)) return undefined;
  const value = raw as Record<string, unknown>;
  const caps = [...new Set((Array.isArray(value.caps) ? value.caps : []).filter(isCap))].sort((a, b) => a - b);
  if (caps.length < 2) return undefined;
  const defaultCap = isCap(value.defaultCap) && caps.includes(value.defaultCap) ? value.defaultCap : caps[0];
  return { caps, defaultCap };
}

/** The key of the text of a cap: none, half, full, or a percent for any other. */
export function skillCapKey(cap: number): { key: string; percent: number } {
  const percent = Math.round(cap * 100);
  if (percent <= 0) return { key: "rooms.skills.caps.none", percent };
  if (percent >= 100) return { key: "rooms.skills.caps.full", percent };
  if (percent === 50) return { key: "rooms.skills.caps.half", percent };
  return { key: "rooms.skills.caps.share", percent };
}

/** The other choices of the room with the cap added, when the manager offers one and it is less than in full; undefined when nothing was chosen. */
export function withSkills(
  choices: Record<string, string> | undefined,
  cap: number,
  offer: SkillOffer | undefined
): Record<string, string> | undefined {
  const counted = offer && offer.caps.includes(cap) && cap < 1 ? { skills: String(cap) } : undefined;
  return choices || counted ? { ...choices, ...counted } : undefined;
}
