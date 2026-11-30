/**
 * The bots the host of a private room may ask for (docs/BOTS.md): they play openly as bots, named BOT_ and a name, in that room only.
 * They travel with the other choices of the room, as `bots` (how many) and `botDifficulty`, and only when the manager offers them
 * (`bots` in `GET /gameplay/toggles`): a manager that does not is sent none.
 */
export const BOT_DIFFICULTIES = ["easy", "normal", "hard"] as const;
export type BotDifficulty = (typeof BOT_DIFFICULTIES)[number];

/** How many bots a host gets when it switches them on, before it picks another number. */
export const DEFAULT_BOT_COUNT = 3;

/** The most people a host can pick for a room; *Server default* is taken to be it. */
export const DEFAULT_CAPACITY = 30;

/** The most bots any room can ask for, as the manager says when it does not say otherwise. */
const MAX_BOTS = 63;

export interface BotChoice {
  enabled: boolean;
  count: number;
  difficulty: BotDifficulty;
}

/** What the manager offers: the difficulties to pick from, the one to start with, and the most bots a room can ask for. */
export interface BotOffer {
  difficulties: readonly BotDifficulty[];
  defaultDifficulty: BotDifficulty;
  max: number;
}

export const defaultBotChoice = (): BotChoice => ({ enabled: false, count: DEFAULT_BOT_COUNT, difficulty: "normal" });

/** The most bots a room for `maxPlayers` people (0: the server default) can have: they leave the place of the host. */
export function botLimit(maxPlayers: number, max: number = MAX_BOTS): number {
  const capacity = maxPlayers > 0 ? maxPlayers : DEFAULT_CAPACITY;
  return Math.max(0, Math.min(max, capacity - 1));
}

/** The numbers of bots a host can pick, from one up to the limit. */
export function botCountChoices(maxPlayers: number, max: number = MAX_BOTS): number[] {
  return Array.from({ length: botLimit(maxPlayers, max) }, (_, index) => index + 1);
}

/** The same choice with a count that fits a room for `maxPlayers`; the choice itself when it already does. */
export function clampBotChoice(choice: BotChoice, maxPlayers: number, max: number = MAX_BOTS): BotChoice {
  const limit = botLimit(maxPlayers, max);
  return choice.count <= limit ? choice : { ...choice, count: limit };
}

/** What to send of the bots, as the manager reads them: nothing while they are off or none fit. */
export function botsBody(choice: BotChoice, maxPlayers: number, max: number = MAX_BOTS): Record<string, string> | undefined {
  const count = Math.min(Math.max(0, Math.floor(choice.count)), botLimit(maxPlayers, max));
  return choice.enabled && count > 0 ? { bots: String(count), botDifficulty: choice.difficulty } : undefined;
}

/** The other choices of the room with the bots added, when the manager offers them; undefined when nothing at all was chosen. */
export function withBots(
  choices: Record<string, string> | undefined,
  choice: BotChoice,
  maxPlayers: number,
  offer: BotOffer | undefined
): Record<string, string> | undefined {
  const bots = offer ? botsBody(choice, maxPlayers, offer.max) : undefined;
  return choices || bots ? { ...choices, ...bots } : undefined;
}

const isDifficulty = (value: unknown): value is BotDifficulty => BOT_DIFFICULTIES.some((difficulty) => difficulty === value);

/** Reads `bots` of `GET /gameplay/toggles`. Undefined when the manager offers none, or nothing it says can be used. */
export function botOfferOf(raw: unknown): BotOffer | undefined {
  if (typeof raw !== "object" || raw === null || Array.isArray(raw)) return undefined;
  const value = raw as Record<string, unknown>;
  const difficulties = (Array.isArray(value.difficulties) ? value.difficulties : []).filter(isDifficulty);
  if (difficulties.length === 0) return undefined;
  const max = typeof value.max === "number" && Number.isFinite(value.max) && value.max > 0 ? Math.floor(value.max) : MAX_BOTS;
  const fallback = difficulties.includes("normal") ? "normal" : difficulties[0];
  const defaultDifficulty = difficulties.find((difficulty) => difficulty === value.defaultDifficulty) ?? fallback;
  return { difficulties, defaultDifficulty, max };
}
