import { parseValue, type ConditionField } from "./conditionBuilder";
import { shorten, valueWords } from "./conditionSummary";
import { EXPRESSION_FIELDS, effectFieldsOf, type ExpressionField, type RuleEffect, type RuleMechanic, type RuleMechanicOptions } from "./ruleMechanics";

/**
 * The rule of the Mechanics tab as a chain of boxes, left to right: When → Only if → Then 1 … Then N → Pace (docs/RULE_MECHANICS.md), and
 * the identity in the header above it. Each box opens its settings in a dialog. These are the pieces with no page: which part a problem of the
 * check belongs to, and the few words each box shows. Pure: the words of the language are given.
 */
export type ChainPart = "identity" | "when" | "onlyIf" | "pace" | `then-${number}`;

/** A box of the chain as drawn: which part of the rule it opens, its caption and summary, and whether the check found a problem in it. */
export interface ChainBoxView {
  part: ChainPart;
  caption: string;
  summary: string;
  problem: boolean;
}

export const thenPart =(index: number): ChainPart => `then-${index}`;

/** The index of the effect a part is about, or null when it is not a Then box. */
export function effectIndexOf(part: ChainPart | null): number | null {
  const match = part ? /^then-(\d+)$/.exec(part) : null;
  return match ? Number(match[1]) : null;
}

const IDENTITY_PATHS = ["id", "status", "nameEn", "namePt", "description"];
const PACE_PATHS = ["chance", "cooldownSeconds", "mostPerLife", "everySeconds"];

/** The part a problem's path belongs to (`effects[1].amount` is Then 2); null for a path no box shows, such as `effects` or none. */
export function partOfPath(path: string): ChainPart | null {
  if (IDENTITY_PATHS.includes(path)) return "identity";
  if (path === "trigger") return "when";
  if (path === "when") return "onlyIf";
  if (PACE_PATHS.includes(path)) return "pace";
  const effect = /^effects\[(\d+)\]/.exec(path);
  return effect ? thenPart(Number(effect[1])) : null;
}

/** The parts with a problem, of the problems on a path the form shows (`problemsByPath`, `shownPaths`). */
export function partsWithProblems(map: Record<string, string[]>, shown: readonly string[]): Set<ChainPart> {
  const parts = new Set<ChainPart>();
  for (const [path, messages] of Object.entries(map)) {
    const part = messages.length > 0 && shown.includes(path) ? partOfPath(path) : null;
    if (part) parts.add(part);
  }
  return parts;
}

export interface EffectSummaryWords {
  effect: (name: string) => string;
  kind: (name: string) => string;
}

/** An effect in words: its label, then the power-up and the numbers it reads, in the order of its fields ("Give mass · 10"). */
export function effectSummary(effect: RuleEffect, options: RuleMechanicOptions, fields: readonly ConditionField[], words: EffectSummaryWords): string {
  const parts = [words.effect(effect.effect)];
  for (const field of effectFieldsOf(effect.effect, options)) {
    if (field === "kind" && effect.kind) parts.push(words.kind(effect.kind));
    if (!(EXPRESSION_FIELDS as readonly string[]).includes(field)) continue;
    const text = effect[field as ExpressionField]?.trim();
    if (!text) continue;
    const value = parseValue(text);
    parts.push(value ? valueWords(value, fields) : shorten(text, 24));
  }
  return parts.join(" · ");
}

export interface PaceSummaryWords {
  chance: (percent: number) => string;
  cooldown: (seconds: number) => string;
  mostPerLife: (times: number) => string;
  every: (seconds: number) => string;
}

/** The pace in words: the chance in %, the cooldown, the most per life, and how often for a Tick rule ("100% · wait 0s · 5 per life"). */
export function paceSummary(rule: Pick<RuleMechanic, "trigger" | "chance" | "cooldownSeconds" | "mostPerLife" | "everySeconds">, words: PaceSummaryWords): string {
  const parts = [words.chance(Math.round(rule.chance * 100)), words.cooldown(rule.cooldownSeconds), words.mostPerLife(rule.mostPerLife)];
  if (rule.trigger === "Tick" && typeof rule.everySeconds === "number") parts.push(words.every(rule.everySeconds));
  return parts.join(" · ");
}
