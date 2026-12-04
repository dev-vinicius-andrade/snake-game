import type { FormulaInput, SettingSchema } from "@/composables/useGameSettings";

/**
 * The rule mechanics of the Mechanics tab (docs/RULE_MECHANICS.md): one trigger, one condition and 1 to 4 effects, each number an expression of
 * the formula language. These are the pieces of the editor that need no page: reading the manager's answers, what is sent back, which fields an
 * effect has, and where each problem the check names goes.
 */
export type RuleStatus = "Off" | "Trial" | "Live";
export const RULE_STATUSES: readonly RuleStatus[] = ["Off", "Trial", "Live"];

export interface RuleInput {
  name: string;
  min: number;
  max: number;
}

export interface RuleTriggerOption {
  name: string;
  inputs: RuleInput[];
}

export interface RuleEffectOption {
  name: string;
  /** The fields this effect reads, besides `effect` and `target`. */
  fields: string[];
}

export interface RuleLimits {
  minIdLength: number;
  maxIdLength: number;
  maxNameLength: number;
  maxDescriptionLength: number;
  maxRules: number;
  minEffects: number;
  maxEffects: number;
  maxCooldownSeconds: number;
  maxPerLife: number;
  minEverySeconds: number;
  maxEverySeconds: number;
}

/** `RuleMechanicLimits` of the domain: used for any limit the manager's options leave out. */
export const DEFAULT_RULE_LIMITS: RuleLimits = {
  minIdLength: 2,
  maxIdLength: 40,
  maxNameLength: 40,
  maxDescriptionLength: 300,
  maxRules: 30,
  minEffects: 1,
  maxEffects: 4,
  maxCooldownSeconds: 3600,
  maxPerLife: 1000,
  minEverySeconds: 1,
  maxEverySeconds: 600,
};

export interface RuleMechanicOptions {
  triggers: RuleTriggerOption[];
  commonInputs: RuleInput[];
  effects: RuleEffectOption[];
  targets: string[];
  statuses: RuleStatus[];
  powerUpKinds: string[];
  /** The number settings of the game an expression may read by name. */
  settingInputs: string[];
  limits: RuleLimits;
}

export interface RuleEffect {
  effect: string;
  target: string;
  amount?: string;
  canKill: boolean;
  kind?: string;
  seconds?: string;
  count?: string;
  value?: string;
  radius?: string;
  warningMilliseconds?: string;
  headsToo: boolean;
}

export interface RuleMechanic {
  id: string;
  status: RuleStatus;
  version: number;
  nameEn?: string;
  namePt?: string;
  description?: string;
  trigger: string;
  when?: string;
  chance: number;
  cooldownSeconds: number;
  mostPerLife: number;
  /** `Tick` only. */
  everySeconds?: number | null;
  effects: RuleEffect[];
}

/** The fields of an effect whose value is an expression (a plain number is one). */
export const EXPRESSION_FIELDS = ["amount", "seconds", "count", "value", "radius", "warningMilliseconds"] as const;
export type ExpressionField = (typeof EXPRESSION_FIELDS)[number];
export const SWITCH_FIELDS = ["canKill", "headsToo"] as const;
export type SwitchField = (typeof SWITCH_FIELDS)[number];

/** How a field of an effect is drawn: a formula, a switch, or the select of power-up kinds. */
export function fieldKindOf(field: string): "expression" | "switch" | "kind" {
  if (field === "kind") return "kind";
  return (SWITCH_FIELDS as readonly string[]).includes(field) ? "switch" : "expression";
}

/** A new effect's first values: a number it can run with, for the admin to change. */
const STARTING_VALUES: Record<ExpressionField, string> = { amount: "1", seconds: "3", count: "1", value: "1", radius: "60", warningMilliseconds: "1500" };

const isObject = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);
const textOf = (value: unknown): string | undefined => (typeof value === "string" ? value : typeof value === "number" && Number.isFinite(value) ? String(value) : undefined);
const numberOf = (value: unknown, fallback: number): number => (typeof value === "number" && Number.isFinite(value) ? value : fallback);
const strings = (value: unknown): string[] => (Array.isArray(value) ? value.filter((entry): entry is string => typeof entry === "string" && entry.length > 0) : []);

function inputsOf(value: unknown): RuleInput[] {
  return (Array.isArray(value) ? value : [])
    .filter(isObject)
    .flatMap((entry) => (typeof entry.name === "string" && entry.name ? [{ name: entry.name, min: numberOf(entry.min, 0), max: numberOf(entry.max, 0) }] : []));
}

const isStatus = (value: unknown): value is RuleStatus => (RULE_STATUSES as readonly unknown[]).includes(value);

/** Reads `options` of the manager; what it cannot read is left empty, and a limit left out is the domain's. */
export function ruleOptionsFrom(raw: unknown): RuleMechanicOptions {
  const data = isObject(raw) ? raw : {};
  const limits = { ...DEFAULT_RULE_LIMITS };
  if (isObject(data.limits)) {
    for (const key of Object.keys(limits) as (keyof RuleLimits)[]) limits[key] = numberOf(data.limits[key], limits[key]);
  }
  const triggers = (Array.isArray(data.triggers) ? data.triggers : [])
    .filter(isObject)
    .flatMap((entry) => (typeof entry.name === "string" && entry.name ? [{ name: entry.name, inputs: inputsOf(entry.inputs) }] : []));
  const effects = (Array.isArray(data.effects) ? data.effects : [])
    .filter(isObject)
    .flatMap((entry) => (typeof entry.name === "string" && entry.name ? [{ name: entry.name, fields: strings(entry.fields) }] : []));
  const targets = strings(data.targets);
  const statuses = strings(data.statuses).filter(isStatus);
  return {
    triggers,
    commonInputs: inputsOf(data.commonInputs),
    effects,
    targets: targets.length > 0 ? targets : ["Self", "Other"],
    statuses: statuses.length > 0 ? statuses : [...RULE_STATUSES],
    powerUpKinds: strings(data.powerUpKinds),
    settingInputs: strings(data.settingInputs),
    limits,
  };
}

export const emptyRuleOptions = (): RuleMechanicOptions => ruleOptionsFrom(null);

function effectFrom(raw: unknown): RuleEffect | null {
  if (!isObject(raw) || typeof raw.effect !== "string" || !raw.effect) return null;
  const effect: RuleEffect = { effect: raw.effect, target: typeof raw.target === "string" && raw.target ? raw.target : "Self", canKill: raw.canKill === true, headsToo: raw.headsToo === true };
  for (const field of EXPRESSION_FIELDS) {
    const text = textOf(raw[field]);
    if (text !== undefined) effect[field] = text;
  }
  if (typeof raw.kind === "string" && raw.kind) effect.kind = raw.kind;
  return effect;
}

/** Reads one rule of the manager, or null when it is not one. */
export function ruleFrom(raw: unknown): RuleMechanic | null {
  if (!isObject(raw) || typeof raw.id !== "string" || !raw.id || typeof raw.trigger !== "string" || !Array.isArray(raw.effects)) return null;
  const rule: RuleMechanic = {
    id: raw.id,
    status: isStatus(raw.status) ? raw.status : "Off",
    version: numberOf(raw.version, 1),
    trigger: raw.trigger,
    chance: numberOf(raw.chance, 1),
    cooldownSeconds: numberOf(raw.cooldownSeconds, 0),
    mostPerLife: numberOf(raw.mostPerLife, DEFAULT_RULE_LIMITS.maxPerLife),
    everySeconds: typeof raw.everySeconds === "number" && Number.isFinite(raw.everySeconds) ? raw.everySeconds : null,
    effects: raw.effects.map(effectFrom).filter((effect): effect is RuleEffect => effect !== null),
  };
  for (const key of ["nameEn", "namePt", "description", "when"] as const) {
    const text = textOf(raw[key]);
    if (text !== undefined) rule[key] = text;
  }
  return rule;
}

export const effectFieldsOf = (effect: string, options: RuleMechanicOptions): string[] => options.effects.find((entry) => entry.name === effect)?.fields ?? [];

/** What is sent to the manager: each effect with only the fields it lists, empty texts left out, `everySeconds` for `Tick` only. */
export function toRuleBody(rule: RuleMechanic, options: RuleMechanicOptions): RuleMechanic {
  const body: RuleMechanic = {
    id: rule.id.trim(),
    status: rule.status,
    version: rule.version,
    trigger: rule.trigger,
    chance: rule.chance,
    cooldownSeconds: rule.cooldownSeconds,
    mostPerLife: rule.mostPerLife,
    effects: rule.effects.map((effect) => {
      const fields = effectFieldsOf(effect.effect, options);
      const sent: RuleEffect = { effect: effect.effect, target: effect.target, canKill: fields.includes("canKill") && effect.canKill, headsToo: fields.includes("headsToo") && effect.headsToo };
      for (const field of EXPRESSION_FIELDS) {
        const text = effect[field]?.trim();
        if (fields.includes(field) && text) sent[field] = text;
      }
      if (fields.includes("kind") && effect.kind) sent.kind = effect.kind;
      return sent;
    }),
  };
  for (const key of ["nameEn", "namePt", "description", "when"] as const) {
    const text = rule[key]?.trim();
    if (text) body[key] = text;
  }
  if (rule.trigger === "Tick" && typeof rule.everySeconds === "number") body.everySeconds = rule.everySeconds;
  return body;
}

/** A new effect with the first values of its fields; a power-up gets the first kind. */
export function newRuleEffect(effect: string, options: RuleMechanicOptions, target = "Self"): RuleEffect {
  const made: RuleEffect = { effect, target, canKill: false, headsToo: false };
  for (const field of effectFieldsOf(effect, options)) {
    if (field === "kind") made.kind = options.powerUpKinds[0] ?? "";
    else if ((EXPRESSION_FIELDS as readonly string[]).includes(field)) made[field as ExpressionField] = STARTING_VALUES[field as ExpressionField];
  }
  return made;
}

/** The effect changed to another: the target and the values of the fields both have stay. */
export function withEffectName(effect: RuleEffect, name: string, options: RuleMechanicOptions): RuleEffect {
  const next = newRuleEffect(name, options, effect.target);
  for (const field of effectFieldsOf(name, options)) {
    if (field === "kind" && effect.kind) next.kind = effect.kind;
    else if ((SWITCH_FIELDS as readonly string[]).includes(field)) next[field as SwitchField] = effect[field as SwitchField];
    else if ((EXPRESSION_FIELDS as readonly string[]).includes(field) && effect[field as ExpressionField] !== undefined) next[field as ExpressionField] = effect[field as ExpressionField];
  }
  return next;
}

/** A new rule, Off, on the first trigger, with one effect. */
export function newRule(id: string, options: RuleMechanicOptions): RuleMechanic {
  const trigger = options.triggers[0]?.name ?? "Eat";
  return {
    id,
    status: "Off",
    version: 1,
    nameEn: "",
    namePt: "",
    description: "",
    trigger,
    when: "",
    chance: 1,
    cooldownSeconds: 0,
    mostPerLife: options.limits.maxPerLife,
    everySeconds: trigger === "Tick" ? 30 : null,
    effects: [newRuleEffect(options.effects[0]?.name ?? "GiveMass", options)],
  };
}

/** An id not yet taken: `base`, else `base-2`, `base-3`... */
export function freeRuleId(taken: readonly string[], base = "rule"): string {
  if (!taken.includes(base)) return base;
  for (let number = 2; ; number++) {
    const id = `${base}-${number}`;
    if (!taken.includes(id)) return id;
  }
}

/** Why an id cannot be used, or null: `idFormat` when it is not small letters, digits and dashes within the limits. */
export function ruleIdProblem(id: string, limits: RuleLimits): "idFormat" | null {
  return /^[a-z0-9-]+$/.test(id) && id.length >= limits.minIdLength && id.length <= limits.maxIdLength ? null : "idFormat";
}

/** A typical value of an input for the calculator: 1 when in its range, else the nearest end. */
const exampleOf = (input: RuleInput): number => Math.min(input.max, Math.max(input.min, 1));

/** The inputs an expression of the trigger reads, as the formula field shows them: the trigger's, then the common ones. */
export function formulaInputsOf(trigger: string, options: RuleMechanicOptions): FormulaInput[] {
  const own = options.triggers.find((entry) => entry.name === trigger)?.inputs ?? [];
  return [...own, ...options.commonInputs].map((input) => ({ name: input.name, label: input.name, min: input.min, max: input.max, example: exampleOf(input) }));
}

/**
 * What the formula field needs to show an expression of a rule: its inputs as chips and the settings it may read by name. The key has no dot,
 * so the field looks up no label of a settings group for those names.
 */
export function formulaSettingOf(path: string, label: string, inputs: FormulaInput[], names: string[], description?: string): SettingSchema {
  const key = `mechanic-${path.replace(/[^A-Za-z0-9]+/g, "-").replace(/-+$/, "")}`;
  return { key, category: "mechanics", label, description, type: "formula", applies: "live", default: "", inputs, names };
}

/** The check's problems by the path each names (`when`, `effects[1].amount`); one with no path is under "". */
export function problemsByPath(problems: readonly string[]): Record<string, string[]> {
  const map: Record<string, string[]> = {};
  for (const problem of problems) {
    const match = /^([A-Za-z]+(?:\[\d+\])?(?:\.[A-Za-z]+)?): (.*)$/s.exec(problem);
    const path = match ? match[1] : "";
    const message = match ? match[2] : problem;
    (map[path] ??= []).push(message);
  }
  return map;
}

export const fieldProblem = (map: Record<string, string[]>, path: string): string | undefined => (map[path]?.length ? map[path].join(" ") : undefined);

/** Every path the form shows a problem on, for the rule as it is. */
export function shownPaths(rule: RuleMechanic, options: RuleMechanicOptions): string[] {
  const paths = ["id", "status", "nameEn", "namePt", "description", "trigger", "when", "chance", "cooldownSeconds", "mostPerLife", "effects"];
  if (rule.trigger === "Tick") paths.push("everySeconds");
  rule.effects.forEach((effect, index) => {
    paths.push(`effects[${index}]`, `effects[${index}].effect`, `effects[${index}].target`);
    for (const field of effectFieldsOf(effect.effect, options)) paths.push(`effects[${index}].${field}`);
  });
  return paths;
}

/** The problems no field of the form shows, with the path each names, so the form can link to the part that owns it. */
export function unplacedProblemItems(map: Record<string, string[]>, shown: readonly string[]): { path: string; message: string }[] {
  return Object.entries(map)
    .filter(([path]) => !shown.includes(path))
    .flatMap(([path, messages]) => messages.map((message) => ({ path, message })));
}

/** The problems no field of the form shows, in full, so none is lost. */
export function unplacedProblems(map: Record<string, string[]>, shown: readonly string[]): string[] {
  return unplacedProblemItems(map, shown).map(({ path, message }) => (path ? `${path}: ${message}` : message));
}

/** Save is open when the check found nothing, the id is good and no call is on its way. */
export const canSaveRule = (state: { problems: readonly string[]; idError: string; busy: boolean }): boolean => !state.busy && !state.idError && state.problems.length === 0;

/** A rule's name in a language, English when it has none in it, else its id. Plain text, shown as text. */
export function ruleLabel(rule: Pick<RuleMechanic, "id" | "nameEn" | "namePt">, language: string): string {
  return (language === "pt" && rule.namePt ? rule.namePt : rule.nameEn) || rule.id;
}

export const effectsSummary = (rule: RuleMechanic, labelOf: (effect: string) => string = (effect) => effect): string => rule.effects.map((effect) => labelOf(effect.effect)).join(", ");

export interface RuleListRow {
  id: string;
  label: string;
  trigger: string;
  status: RuleStatus;
  effects: string;
}

/** A row of the list per rule: its name, trigger, status and what it does. */
export function listRows(rules: readonly RuleMechanic[], language: string, effectLabel?: (effect: string) => string): RuleListRow[] {
  return rules.map((rule) => ({ id: rule.id, label: ruleLabel(rule, language), trigger: rule.trigger, status: rule.status, effects: effectsSummary(rule, effectLabel) }));
}

/** The rules a room can switch on to try: the Trial ones. */
export const trialRules = (rules: readonly RuleMechanic[]): RuleMechanic[] => rules.filter((rule) => rule.status === "Trial");
