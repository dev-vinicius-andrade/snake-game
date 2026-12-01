/**
 * The recipe of a custom world event as the admin page edits it (docs/CUSTOM_EVENTS.md, sections 1 and 4): what a new one and a new
 * effect start as, the gold rush example, the cost the server will work out (estimated here as the fields change), and the body sent.
 * The shapes follow Domain.Game/Rules/CustomEventDefinition.cs; the server checks everything again.
 */

export type CustomEventStatus = "Off" | "Trial" | "Live";
export type CustomEventPlace = "Map" | "Circle" | "AroundSnake";
export type CustomEventBlock = "Strikes" | "FoodRain" | "AreaEffect";
export type CustomEventLook = "Lightning" | "Meteor";

export interface CustomEventEffect {
  block: CustomEventBlock;
  /** Second of the event (after the warning) it is on from. */
  fromSecond: number;
  /** Second it is on up to; null: the end of the event. */
  toSecond?: number | null;
  // Strikes
  count: number;
  strikeRadius: number;
  warningMilliseconds: number;
  aimedShare: number;
  look: CustomEventLook;
  /** A strike on a head hits it (and may kill). Off: body only. */
  headsToo: boolean;
  // Food rain
  perSecond: number;
  valueFactor: number;
  // Area effect
  effect?: string | null;
  amount: number;
}

export interface CustomEventRecipe {
  id: string;
  status: CustomEventStatus;
  version: number;
  nameEn: string;
  namePt?: string | null;
  textEn?: string | null;
  textPt?: string | null;
  icon: string;
  colour: string;
  sound: string;
  tintColour?: string | null;
  tintAlpha?: number | null;
  compass: boolean;
  minIntervalSeconds: number;
  maxIntervalSeconds: number;
  minPlayers: number;
  durationSeconds: number;
  warningSeconds: number;
  place: CustomEventPlace;
  radius: number;
  effects: CustomEventEffect[];
}

/** What a recipe costs at most while it runs: strikes marked at once, bytes of every snapshot, and mass its worst second can take. */
export interface CustomEventCost {
  objects: number;
  snapshotBytes: number;
  danger: number;
}

/** A power-up effect an area can give, with the range of its amount. */
export interface AreaEffectKind {
  effect: string;
  maxAmount: number;
  isShare: boolean;
  isSwitch: boolean;
}

export interface CustomEventLimits {
  maxNameLength: number;
  maxTextLength: number;
  minDurationSeconds: number;
  maxDurationSeconds: number;
  minIntervalSeconds: number;
  maxIntervalSeconds: number;
  maxWarningSeconds: number;
  maxEffects: number;
  minAreaRadius: number;
  maxAreaRadius: number;
  minStrikeRadius: number;
  maxStrikeRadius: number;
  minStrikeWarningMilliseconds: number;
  maxStrikeWarningMilliseconds: number;
  maxStrikesPerEvent: number;
  minFoodPerSecond: number;
  maxFoodPerSecond: number;
  maxFoodValue: number;
  maxTintAlpha: number;
  maxMinPlayers: number;
}

/** What the editor offers, as the server sends it. */
export interface CustomEventOptions {
  sounds: string[];
  placeholders: string[];
  effects: AreaEffectKind[];
  statuses: CustomEventStatus[];
  places: CustomEventPlace[];
  blocks: CustomEventBlock[];
  looks: CustomEventLook[];
  limits: CustomEventLimits;
}

export const RECIPE_VERSION = 1;

/** The limits of Domain.Game/Rules/CustomEventLimits.cs, for a server that sends none. */
export const DEFAULT_LIMITS: CustomEventLimits = {
  maxNameLength: 40,
  maxTextLength: 140,
  minDurationSeconds: 5,
  maxDurationSeconds: 600,
  minIntervalSeconds: 60,
  maxIntervalSeconds: 86_400,
  maxWarningSeconds: 60,
  maxEffects: 6,
  minAreaRadius: 50,
  maxAreaRadius: 2000,
  minStrikeRadius: 10,
  maxStrikeRadius: 300,
  minStrikeWarningMilliseconds: 500,
  maxStrikeWarningMilliseconds: 10_000,
  maxStrikesPerEvent: 40,
  minFoodPerSecond: 0.5,
  maxFoodPerSecond: 15,
  maxFoodValue: 10,
  maxTintAlpha: 0.6,
  maxMinPlayers: 100,
};

export const DEFAULT_OPTIONS: CustomEventOptions = {
  sounds: ["shower"],
  placeholders: ["{n}", "{s}", "{d}"],
  effects: [],
  statuses: ["Off", "Trial", "Live"],
  places: ["Map", "Circle", "AroundSnake"],
  blocks: ["Strikes", "FoodRain", "AreaEffect"],
  looks: ["Lightning", "Meteor"],
  limits: DEFAULT_LIMITS,
};

/** Names a recipe may not take: the keys of the built-in events (CustomEventRules.BuiltInIds). */
export const BUILT_IN_IDS = [
  "lightning", "meteors", "meteor", "turret", "boss", "zone", "fruit-shower", "fruitshower", "bounty", "mine-field", "mines",
  "sugar-rush", "sugarrush", "maze", "vault", "custom",
] as const;

const ID_PATTERN = /^[a-z0-9-]{2,40}$/;
const HEX = /^#[0-9a-fA-F]{6}$/;

/** Why an id cannot be used, or null: `idFormat` (not 2 to 40 small letters, digits or dashes) or `idBuiltIn`. */
export function idProblem(id: string): "idFormat" | "idBuiltIn" | null {
  if (!ID_PATTERN.test(id)) return "idFormat";
  return (BUILT_IN_IDS as readonly string[]).includes(id) ? "idBuiltIn" : null;
}

/** An id not yet taken: `base`, else `base-2`, `base-3`... */
export function freeId(taken: readonly string[], base = "event"): string {
  if (!taken.includes(base)) return base;
  for (let number = 2; ; number++) {
    const id = `${base}-${number}`;
    if (!taken.includes(id)) return id;
  }
}

/** What a new effect of a block starts as: the defaults of the server, an area effect with the first power-up the server offers. */
export function newEffect(block: CustomEventBlock, kinds: readonly AreaEffectKind[] = []): CustomEventEffect {
  const effect: CustomEventEffect = {
    block,
    fromSecond: 0,
    toSecond: null,
    count: 8,
    strikeRadius: 90,
    warningMilliseconds: 1500,
    aimedShare: 0.25,
    look: "Lightning",
    headsToo: false,
    perSecond: 8,
    valueFactor: 1,
    amount: 0,
  };
  if (block === "AreaEffect") {
    const kind = kinds[0];
    effect.effect = kind?.effect ?? null;
    effect.amount = kind ? defaultAmount(kind) : 0;
  }
  return effect;
}

/** A sensible amount for a power-up: half for a share, 1 (or the max when smaller) otherwise, 0 for a switch. */
export function defaultAmount(kind: AreaEffectKind): number {
  if (kind.isSwitch) return 0;
  if (kind.isShare) return 0.5;
  return Math.min(1, kind.maxAmount);
}

/** The range of an area effect's amount: a share is above 0 and below 1, a switch has none. */
export function amountRange(kind: AreaEffectKind | undefined): { min: number; max: number; step: number } | null {
  if (!kind || kind.isSwitch) return null;
  if (kind.isShare) return { min: 0.01, max: 0.99, step: 0.01 };
  return { min: kind.maxAmount >= 10 ? 1 : 0.1, max: kind.maxAmount, step: kind.maxAmount >= 10 ? 1 : 0.1 };
}

/** What a new recipe starts as: the server's defaults, Off, with one food rain so it does something. */
export function newRecipe(id = "event"): CustomEventRecipe {
  return {
    id,
    status: "Off",
    version: RECIPE_VERSION,
    nameEn: "",
    namePt: "",
    textEn: "",
    textPt: "",
    icon: "mdi-star-four-points",
    colour: "#ffd23f",
    sound: "shower",
    tintColour: null,
    tintAlpha: null,
    compass: true,
    minIntervalSeconds: 300,
    maxIntervalSeconds: 600,
    minPlayers: 1,
    durationSeconds: 40,
    warningSeconds: 5,
    place: "Circle",
    radius: 400,
    effects: [newEffect("FoodRain")],
  };
}

/**
 * The gold rush of docs/CUSTOM_EVENTS.md: a circle of radius 400 for 40 s after a 5 s warning, rich food raining (12 a second, worth 4) and
 * 8 lightning strikes inside it that only take body. Trial, so it runs only where an admin switches it on.
 */
export function goldRushExample(id = "gold-rush"): CustomEventRecipe {
  return {
    ...newRecipe(id),
    status: "Trial",
    nameEn: "Gold rush",
    namePt: "Corrida do ouro",
    textEn: "{n}: rich food for {s}s, {d} away",
    textPt: "{n}: comida rica por {s}s, a {d}",
    icon: "game-icons:money-stack",
    colour: "#ffd23f",
    sound: "shower",
    durationSeconds: 40,
    warningSeconds: 5,
    place: "Circle",
    radius: 400,
    effects: [
      { ...newEffect("FoodRain"), perSecond: 12, valueFactor: 4 },
      { ...newEffect("Strikes"), count: 8, strikeRadius: 90, look: "Lightning", headsToo: false },
    ],
  };
}

const isObject = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);
const num = (value: unknown, fallback: number): number => (typeof value === "number" && Number.isFinite(value) ? value : fallback);
const str = (value: unknown, fallback: string): string => (typeof value === "string" ? value : fallback);
const optionalStr = (value: unknown): string => (typeof value === "string" ? value : "");
const oneOf = <T extends string>(value: unknown, choices: readonly T[], fallback: T): T => (choices.includes(value as T) ? (value as T) : fallback);

const STATUSES: readonly CustomEventStatus[] = ["Off", "Trial", "Live"];
const PLACES: readonly CustomEventPlace[] = ["Map", "Circle", "AroundSnake"];
const BLOCKS: readonly CustomEventBlock[] = ["Strikes", "FoodRain", "AreaEffect"];
const LOOKS: readonly CustomEventLook[] = ["Lightning", "Meteor"];

function effectFrom(raw: unknown): CustomEventEffect | null {
  if (!isObject(raw)) return null;
  const block = oneOf(raw.block, BLOCKS, "Strikes");
  const base = newEffect(block);
  return {
    block,
    fromSecond: num(raw.fromSecond, 0),
    toSecond: typeof raw.toSecond === "number" ? raw.toSecond : null,
    count: num(raw.count, base.count),
    strikeRadius: num(raw.strikeRadius, base.strikeRadius),
    warningMilliseconds: num(raw.warningMilliseconds, base.warningMilliseconds),
    aimedShare: num(raw.aimedShare, base.aimedShare),
    look: oneOf(raw.look, LOOKS, "Lightning"),
    headsToo: raw.headsToo === true,
    perSecond: num(raw.perSecond, base.perSecond),
    valueFactor: num(raw.valueFactor, base.valueFactor),
    effect: typeof raw.effect === "string" ? raw.effect : null,
    amount: num(raw.amount, 0),
  };
}

/** A recipe as the server sent it, made whole for the form: every field there, optional texts as empty strings. Null for no recipe. */
export function recipeFrom(raw: unknown): CustomEventRecipe | null {
  if (!isObject(raw) || typeof raw.id !== "string") return null;
  const base = newRecipe(raw.id);
  return {
    id: raw.id,
    status: oneOf(raw.status, STATUSES, "Off"),
    version: num(raw.version, RECIPE_VERSION),
    nameEn: str(raw.nameEn, ""),
    namePt: optionalStr(raw.namePt),
    textEn: optionalStr(raw.textEn),
    textPt: optionalStr(raw.textPt),
    icon: str(raw.icon, base.icon),
    colour: str(raw.colour, base.colour),
    sound: str(raw.sound, base.sound),
    tintColour: typeof raw.tintColour === "string" ? raw.tintColour : null,
    tintAlpha: typeof raw.tintAlpha === "number" ? raw.tintAlpha : null,
    compass: raw.compass !== false,
    minIntervalSeconds: num(raw.minIntervalSeconds, base.minIntervalSeconds),
    maxIntervalSeconds: num(raw.maxIntervalSeconds, base.maxIntervalSeconds),
    minPlayers: num(raw.minPlayers, base.minPlayers),
    durationSeconds: num(raw.durationSeconds, base.durationSeconds),
    warningSeconds: num(raw.warningSeconds, base.warningSeconds),
    place: oneOf(raw.place, PLACES, "Circle"),
    radius: num(raw.radius, base.radius),
    effects: (Array.isArray(raw.effects) ? raw.effects : []).map(effectFrom).filter((effect): effect is CustomEventEffect => effect !== null),
  };
}

/** The options the server sent, with the defaults for whatever it left out. */
export function optionsFrom(raw: unknown): CustomEventOptions {
  if (!isObject(raw)) return { ...DEFAULT_OPTIONS, limits: { ...DEFAULT_LIMITS } };
  const strings = (value: unknown, fallback: string[]) => (Array.isArray(value) ? value.filter((entry): entry is string => typeof entry === "string") : fallback);
  const kinds = (Array.isArray(raw.effects) ? raw.effects : []).filter(isObject).flatMap((entry): AreaEffectKind[] =>
    typeof entry.effect === "string" ? [{ effect: entry.effect, maxAmount: num(entry.maxAmount, 0), isShare: entry.isShare === true, isSwitch: entry.isSwitch === true }] : []
  );
  const limits = { ...DEFAULT_LIMITS };
  if (isObject(raw.limits)) for (const key of Object.keys(limits) as (keyof CustomEventLimits)[]) limits[key] = num(raw.limits[key], limits[key]);
  return {
    sounds: strings(raw.sounds, DEFAULT_OPTIONS.sounds),
    placeholders: strings(raw.placeholders, DEFAULT_OPTIONS.placeholders),
    effects: kinds,
    statuses: strings(raw.statuses, DEFAULT_OPTIONS.statuses).filter((entry): entry is CustomEventStatus => STATUSES.includes(entry as CustomEventStatus)),
    places: strings(raw.places, DEFAULT_OPTIONS.places).filter((entry): entry is CustomEventPlace => PLACES.includes(entry as CustomEventPlace)),
    blocks: strings(raw.blocks, DEFAULT_OPTIONS.blocks).filter((entry): entry is CustomEventBlock => BLOCKS.includes(entry as CustomEventBlock)),
    looks: strings(raw.looks, DEFAULT_OPTIONS.looks).filter((entry): entry is CustomEventLook => LOOKS.includes(entry as CustomEventLook)),
    limits,
  };
}

/** A cost as the server sent it, or null. */
export function costFrom(raw: unknown): CustomEventCost | null {
  if (!isObject(raw)) return null;
  return { objects: num(raw.objects, 0), snapshotBytes: num(raw.snapshotBytes, 0), danger: num(raw.danger, 0) };
}

/** The second an effect ends at, in an event of `durationSeconds`. */
const endSecond = (effect: CustomEventEffect, durationSeconds: number) => Math.min(effect.toSecond ?? durationSeconds, durationSeconds);

/** The cost the server will work out (CustomEventRules.CostOf), estimated as the form changes. */
export function estimateCost(recipe: CustomEventRecipe, limits: CustomEventLimits = DEFAULT_LIMITS): CustomEventCost {
  const entryBytes = 60;
  const strikeBytes = 45;
  const segment = 15;
  let strikesAlive = 0;
  let danger = 0;
  for (const effect of recipe.effects.filter((entry) => entry.block === "Strikes")) {
    const seconds = Math.max(1, endSecond(effect, recipe.durationSeconds) - effect.fromSecond);
    const perSecond = effect.count / seconds;
    strikesAlive += Math.min(effect.count, Math.ceil((perSecond * effect.warningMilliseconds) / 1000));
    danger += Math.ceil(perSecond) * ((2 * effect.strikeRadius) / segment + (effect.headsToo ? 60 : 0));
  }
  strikesAlive = Math.min(strikesAlive, limits.maxStrikesPerEvent);
  return { objects: strikesAlive, snapshotBytes: entryBytes + strikesAlive * strikeBytes, danger: Math.ceil(danger) };
}

/** A strike block of the recipe hits heads too, so it can kill: the page flags it and asks twice before saving. */
export const isDangerous = (recipe: Pick<CustomEventRecipe, "effects">): boolean => recipe.effects.some((effect) => effect.block === "Strikes" && effect.headsToo);

/** The recipe as it is sent: texts trimmed, empty optional texts and a tint with no colour left out, each effect with only its block's choice. */
export function toRequestBody(recipe: CustomEventRecipe): CustomEventRecipe {
  const body: CustomEventRecipe = {
    ...recipe,
    id: recipe.id.trim(),
    nameEn: recipe.nameEn.trim(),
    icon: recipe.icon.trim(),
    colour: recipe.colour.trim(),
    effects: recipe.effects.map((effect) => {
      const copy: CustomEventEffect = { ...effect };
      if (typeof copy.toSecond !== "number") delete copy.toSecond;
      if (copy.block !== "AreaEffect") delete copy.effect;
      return copy;
    }),
  };
  for (const field of ["namePt", "textEn", "textPt"] as const) {
    const text = recipe[field]?.trim();
    if (text) body[field] = text;
    else delete body[field];
  }
  const tint = recipe.tintColour?.trim();
  if (tint && HEX.test(tint)) {
    body.tintColour = tint;
    body.tintAlpha = recipe.tintAlpha ?? 0;
  } else {
    delete body.tintColour;
    delete body.tintAlpha;
  }
  return body;
}

/** The name in a language, English when there is none in it. Plain text, shown as text. */
export const recipeName = (recipe: Pick<CustomEventRecipe, "id" | "nameEn" | "namePt">, language: string): string =>
  (language === "pt" && recipe.namePt?.trim() ? recipe.namePt : recipe.nameEn) || recipe.id;
