import {
  OP_SYMBOLS,
  formatNumber,
  isGroup,
  parseCondition,
  yesNoOf,
  type ConditionField,
  type ConditionGroup,
  type ConditionItem,
  type ConditionRow,
  type ConditionValue,
} from "./conditionBuilder";

/**
 * A rule's condition in a few friendly words, for the "Only if" box of the Mechanics tab's chain: one row as its field, operator and value by
 * the builder's labels ("Other snake's mass ≥ 2 × My mass"), a box of several as "all of 3" / "any of 2", "Always" for none, and the expression
 * itself, shortened, when the builder cannot show it. Pure: the words of the language are given.
 */
export interface ConditionSummaryWords {
  always: string;
  allOf: (count: number) => string;
  anyOf: (count: number) => string;
  /** "is", "yes" and "no" of a yes/no row ("Boosting is yes"). */
  is: string;
  yes: string;
  no: string;
}

/** The longest raw expression shown before it is cut with "…". */
export const SUMMARY_MAX_LENGTH = 40;

/** A text cut to `max` characters, the last one "…". */
export function shorten(text: string, max = SUMMARY_MAX_LENGTH): string {
  const plain = text.trim().replace(/\s+/g, " ");
  return plain.length <= max ? plain : `${plain.slice(0, Math.max(0, max - 1)).trimEnd()}…`;
}

/** A field's label among the fields, or its name when the trigger does not offer it. */
const labelOf = (name: string, fields: readonly ConditionField[]): string => fields.find((field) => field.name === name)?.label ?? name;

/** A value in words: `10`, `My mass`, `2 × My mass`. */
export function valueWords(value: ConditionValue, fields: readonly ConditionField[]): string {
  if (value.kind === "number") return formatNumber(value.n);
  const label = labelOf(value.name, fields);
  return value.factor === 1 ? label : `${formatNumber(value.factor)} × ${label}`;
}

/** One row in words: "My mass ≥ 10", or "Boosting is yes" for a yes/no field. */
export function rowWords(row: ConditionRow, fields: readonly ConditionField[], words: ConditionSummaryWords): string {
  const field = fields.find((entry) => entry.name === row.field);
  const yesNo = field?.kind === "yesNo" ? yesNoOf(row) : null;
  const label = labelOf(row.field, fields);
  if (yesNo !== null) return `${label} ${words.is} ${yesNo ? words.yes : words.no}`;
  return `${label} ${OP_SYMBOLS[row.op]} ${valueWords(row.value, fields)}`;
}

function itemWords(item: ConditionItem, fields: readonly ConditionField[], words: ConditionSummaryWords): string {
  if (!isGroup(item)) return rowWords(item, fields, words);
  return groupWords(item, fields, words);
}

function groupWords(group: ConditionGroup, fields: readonly ConditionField[], words: ConditionSummaryWords): string {
  if (group.items.length === 0) return words.always;
  if (group.items.length === 1) return itemWords(group.items[0], fields, words);
  // Show the first row so the admin sees what the group contains, then "+N more" for the rest.
  const first = itemWords(group.items[0], fields, words);
  const remaining = group.items.length - 1;
  const prefix = group.mode === "any" ? words.anyOf(group.items.length) : words.allOf(group.items.length);
  return `${prefix}: ${first} +${remaining}`;
}

/** The summary of a `when` text: by the builder's model when it can show it, else the text shortened. */
export function conditionSummary(text: string, fields: readonly ConditionField[], words: ConditionSummaryWords, max = SUMMARY_MAX_LENGTH): string {
  const model = parseCondition(text);
  if (!model) return shorten(text, max);
  return groupWords(model, fields, words);
}
