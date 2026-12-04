import { errorPosition } from "./formulaText";
import type { RuleMechanicOptions } from "./ruleMechanics";

/**
 * The condition builder of the Mechanics tab: a rule's `when` as boxes of rows ("my mass ≥ 2 × other mass") that need no expression typed. The
 * builder only writes the `when` text (docs/RULE_MECHANICS.md): the formula language has no and/or, so "all of these" is a product of
 * parenthesized comparisons and "any of these" is `max(...)`. `parseCondition` reads back exactly the shapes `compileCondition` writes (with
 * any spacing and extra parentheses), and gives null for anything else, which the form then shows as an expression.
 */
export type ConditionOp = "==" | "!=" | "<" | "<=" | ">" | ">=";
export const CONDITION_OPS: readonly ConditionOp[] = ["==", "!=", "<", "<=", ">", ">="];

/** How an operator is shown in the builder. */
export const OP_SYMBOLS: Readonly<Record<ConditionOp, string>> = { "==": "=", "!=": "≠", "<": "<", "<=": "≤", ">": ">", ">=": "≥" };

/** A number, or a field times a number (`2 * mass`; a factor of 1 is the field alone). */
export type ConditionValue = { kind: "number"; n: number } | { kind: "field"; name: string; factor: number };

export interface ConditionRow {
  field: string;
  op: ConditionOp;
  value: ConditionValue;
}

export interface ConditionGroup {
  mode: "all" | "any";
  items: ConditionItem[];
}

export type ConditionItem = ConditionRow | ConditionGroup;

/** The top box is depth 1; a group inside it 2; one inside that 3, the deepest. */
export const MAX_GROUP_DEPTH = 3;

export const isGroup = (item: ConditionItem): item is ConditionGroup => "items" in item;
export const emptyCondition = (): ConditionGroup => ({ mode: "all", items: [] });

/** The functions of the formula language: never a field's name. */
const FUNCTIONS = new Set(["min", "max", "clamp", "floor", "ceil", "round", "abs", "sqrt", "log", "exp", "pow", "if"]);

// ---------------------------------------------------------------------------------------------------------------------------------------------
// Compile

/** A number as the expression writes it: a number that is not finite is 0. */
export const formatNumber = (n: number): string => (Number.isFinite(n) ? String(Object.is(n, -0) ? 0 : n) : "0");

export function compileValue(value: ConditionValue): string {
  if (value.kind === "number") return formatNumber(value.n);
  return value.factor === 1 ? value.name : `${formatNumber(value.factor)} * ${value.name}`;
}

export const compileRow = (row: ConditionRow): string => `${row.field} ${row.op} ${compileValue(row.value)}`;

/** Where each row of the model is in the text, by its path of indexes from the top box. */
export interface ConditionSpan {
  path: number[];
  start: number;
  end: number;
}

export interface CompiledCondition {
  text: string;
  spans: ConditionSpan[];
}

/** Whether a group holds a row anywhere: an empty group (or one of empty groups only) adds nothing to the condition. */
const hasRows = (group: ConditionGroup): boolean => group.items.some((item) => !isGroup(item) || hasRows(item));

type Place = "top" | "product" | "max";

/**
 * The model as the `when` text. Empty: "" (the rule always fires; the server reads an empty `when` as always). One item: the item itself, with
 * no wrapper. All: the items joined by ` * `, each row in parentheses (a nested "all" box too, so it reads back as a box). Any: `max(a, b)`.
 * Empty boxes inside are left out. The text is the same for the same model.
 */
export function compileCondition(model: ConditionGroup): CompiledCondition {
  let text = "";
  const spans: ConditionSpan[] = [];
  const write = (part: string) => (text += part);

  function row(item: ConditionRow, path: number[], place: Place) {
    if (place === "product") write("(");
    const start = text.length;
    write(compileRow(item));
    spans.push({ path, start, end: text.length });
    if (place === "product") write(")");
  }

  function item(entry: ConditionItem, path: number[], place: Place) {
    if (isGroup(entry)) group(entry, path, place);
    else row(entry, path, place);
  }

  function group(entry: ConditionGroup, path: number[], place: Place) {
    const items = entry.items.map((child, index) => ({ child, path: [...path, index] })).filter(({ child }) => !isGroup(child) || hasRows(child));
    if (items.length === 0) return;
    if (items.length === 1) return item(items[0].child, items[0].path, place);
    if (entry.mode === "any") {
      write("max(");
      items.forEach(({ child, path: at }, index) => {
        if (index > 0) write(", ");
        item(child, at, "max");
      });
      write(")");
      return;
    }
    if (place === "product") write("(");
    items.forEach(({ child, path: at }, index) => {
      if (index > 0) write(" * ");
      item(child, at, "product");
    });
    if (place === "product") write(")");
  }

  group(model, [], "top");
  return { text, spans };
}

/**
 * The model as the builder would read it back: empty boxes left out, a box inside with one item replaced by that item, a top box holding only one
 * box replaced by that box, and a box of one item "all". `parseCondition(compileCondition(m).text)` is `normalizeCondition(m)`.
 */
export function normalizeCondition(model: ConditionGroup): ConditionGroup {
  const inner = (group: ConditionGroup): ConditionItem | null => {
    const items = tidy(group.items);
    if (items.length === 0) return null;
    if (items.length === 1) return items[0];
    return { mode: group.mode, items };
  };
  const tidy = (items: ConditionItem[]): ConditionItem[] =>
    items.flatMap((entry) => {
      if (!isGroup(entry)) return [cloneRow(entry)];
      const kept = inner(entry);
      return kept ? [kept] : [];
    });
  const items = tidy(model.items);
  if (items.length === 1 && isGroup(items[0])) return items[0];
  return { mode: items.length > 1 ? model.mode : "all", items };
}

const cloneRow = (row: ConditionRow): ConditionRow => ({ field: row.field, op: row.op, value: { ...row.value } });

/** How deep the boxes go: 1 for the top box alone. */
export function groupDepth(group: ConditionGroup): number {
  return 1 + Math.max(0, ...group.items.filter(isGroup).map(groupDepth));
}

// ---------------------------------------------------------------------------------------------------------------------------------------------
// Parse

type Token =
  | { kind: "number"; value: number; at: number }
  | { kind: "name"; value: string; at: number }
  | { kind: "op"; value: ConditionOp; at: number }
  | { kind: "(" | ")" | "," | "*" | "-" | "other"; at: number };

const NUMBER = /^(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?/;
const NAME = /^[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*/;

/** The words of a text as the server's tokenizer splits them; null for a character that is not part of the language. */
function tokenize(text: string): Token[] | null {
  const tokens: Token[] = [];
  let index = 0;
  while (index < text.length) {
    const rest = text.slice(index);
    if (/^\s/.test(rest)) {
      index++;
      continue;
    }
    const number = NUMBER.exec(rest);
    if (number) {
      const value = Number(number[0]);
      if (!Number.isFinite(value)) return null;
      tokens.push({ kind: "number", value, at: index });
      index += number[0].length;
      continue;
    }
    const name = NAME.exec(rest);
    if (name) {
      tokens.push({ kind: "name", value: name[0], at: index });
      index += name[0].length;
      continue;
    }
    const two = rest.slice(0, 2);
    if (two === "<=" || two === ">=" || two === "==" || two === "!=") {
      tokens.push({ kind: "op", value: two, at: index });
      index += 2;
      continue;
    }
    const one = rest[0];
    if (one === "<" || one === ">") tokens.push({ kind: "op", value: one, at: index });
    else if (one === "(" || one === ")" || one === "," || one === "*" || one === "-") tokens.push({ kind: one, at: index });
    else if (one === "+" || one === "/" || one === "^") tokens.push({ kind: "other", at: index });
    else return null;
    index++;
  }
  return tokens;
}

class NotBuilderShape extends Error {}

/**
 * The model of a `when` text, or null when the text is not one the builder can show: anything but comparisons of a field with a number, a
 * field, or a number times a field, joined by products of parenthesized items and `max(...)`, at most `MAX_GROUP_DEPTH` boxes deep. An empty
 * text is the empty box (always).
 */
export function parseCondition(text: string): ConditionGroup | null {
  if (text.trim() === "") return emptyCondition();
  const words = tokenize(text);
  if (!words) return null;
  const tokens: Token[] = words;
  let at = 0;
  const peek = () => tokens[at];
  const next = () => tokens[at++];
  const fail = (): never => {
    throw new NotBuilderShape();
  };
  const expect = (kind: Token["kind"]) => (next()?.kind === kind ? undefined : fail());

  const fieldName = (token: Token | undefined): string => {
    if (token?.kind !== "name" || FUNCTIONS.has(token.value)) return fail();
    return token.value;
  };

  /** A signed number: `2`, `-2`. */
  const signedNumber = (): number => {
    const negative = peek()?.kind === "-";
    if (negative) next();
    const token = next();
    if (token?.kind !== "number") return fail();
    return negative ? -token.value : token.value;
  };

  function value(): ConditionValue {
    const first = peek();
    if (first?.kind === "name") {
      const name = fieldName(next());
      if (peek()?.kind !== "*") return { kind: "field", name, factor: 1 };
      next();
      return { kind: "field", name, factor: signedNumber() };
    }
    const n = signedNumber();
    if (peek()?.kind !== "*") return { kind: "number", n };
    next();
    return { kind: "field", name: fieldName(next()), factor: n };
  }

  /** One item, and whether it stood bare (a row not in parentheses, which cannot be part of a product). */
  function factor(): { item: ConditionItem; bare: boolean } {
    const token = peek();
    if (token?.kind === "(") {
      next();
      const item = expression();
      expect(")");
      return { item, bare: false };
    }
    if (token?.kind === "name" && token.value === "max" && tokens[at + 1]?.kind === "(") {
      next();
      next();
      const items = [expression()];
      while (peek()?.kind === ",") {
        next();
        items.push(expression());
      }
      expect(")");
      if (items.length < 2) fail();
      return { item: { mode: "any", items }, bare: false };
    }
    const field = fieldName(next());
    const op = next();
    if (op?.kind !== "op") return fail();
    return { item: { field, op: op.value, value: value() }, bare: true };
  }

  function expression(): ConditionItem {
    const factors = [factor()];
    while (peek()?.kind === "*") {
      next();
      factors.push(factor());
    }
    if (factors.length === 1) return factors[0].item;
    if (factors.some((entry) => entry.bare)) fail();
    return { mode: "all", items: factors.map((entry) => entry.item) };
  }

  try {
    const item = expression();
    if (at !== tokens.length) return null;
    const model = normalizeCondition(isGroup(item) ? item : { mode: "all", items: [item] });
    return groupDepth(model) > MAX_GROUP_DEPTH ? null : model;
  } catch (error) {
    if (error instanceof NotBuilderShape) return null;
    throw error;
  }
}

/** The value of an effect's number as the picker shows it (`3`, `mass`, `2 * mass`), or null when it is any other expression. */
export function parseValue(text: string): ConditionValue | null {
  if (text.trim() === "") return null;
  const parsed = parseCondition(`x == ${text}`);
  const row = parsed?.items.length === 1 && !isGroup(parsed.items[0]) ? parsed.items[0] : null;
  return row ? row.value : null;
}

// ---------------------------------------------------------------------------------------------------------------------------------------------
// Editing (every change makes a new model)

export const pathKey = (path: readonly number[]): string => path.join(".");

export function itemAt(model: ConditionGroup, path: readonly number[]): ConditionItem | null {
  let item: ConditionItem = model;
  for (const index of path) {
    if (!isGroup(item) || !item.items[index]) return null;
    item = item.items[index];
  }
  return item;
}

function changeAt(model: ConditionGroup, path: readonly number[], change: (item: ConditionItem) => ConditionItem | null): ConditionGroup {
  if (path.length === 0) {
    const changed = change(model);
    return changed && isGroup(changed) ? changed : model;
  }
  const [index, ...rest] = path;
  const child = model.items[index];
  if (!child) return model;
  let replaced: ConditionItem | null;
  if (rest.length === 0) replaced = change(child);
  else if (isGroup(child)) replaced = changeAt(child, rest, change);
  else return model;
  const items = [...model.items];
  if (replaced) items.splice(index, 1, replaced);
  else items.splice(index, 1);
  return { ...model, items };
}

/** A box can take another box inside while that one would be at most `MAX_GROUP_DEPTH` deep. */
export const canAddGroup = (groupPath: readonly number[]): boolean => groupPath.length + 2 <= MAX_GROUP_DEPTH;

export function addRow(model: ConditionGroup, groupPath: readonly number[], row: ConditionRow): ConditionGroup {
  return changeAt(model, groupPath, (item) => (isGroup(item) ? { ...item, items: [...item.items, row] } : item));
}

/** Adds a box ("all", holding `row`) inside the box at `groupPath`, when it may be that deep. */
export function addGroup(model: ConditionGroup, groupPath: readonly number[], row: ConditionRow): ConditionGroup {
  if (!canAddGroup(groupPath)) return model;
  return changeAt(model, groupPath, (item) => (isGroup(item) ? { ...item, items: [...item.items, { mode: "all", items: [row] }] } : item));
}

export function removeAt(model: ConditionGroup, path: readonly number[]): ConditionGroup {
  return path.length === 0 ? model : changeAt(model, path, () => null);
}

export function setMode(model: ConditionGroup, groupPath: readonly number[], mode: ConditionGroup["mode"]): ConditionGroup {
  return changeAt(model, groupPath, (item) => (isGroup(item) ? { ...item, mode } : item));
}

export function replaceRow(model: ConditionGroup, path: readonly number[], row: ConditionRow): ConditionGroup {
  return changeAt(model, path, (item) => (isGroup(item) ? item : row));
}

/** One change the boxes of the builder ask for, by the path of the box or row it is about. */
export type ConditionEdit =
  | { kind: "addRow"; path: number[] }
  | { kind: "addGroup"; path: number[] }
  | { kind: "remove"; path: number[] }
  | { kind: "mode"; path: number[]; mode: ConditionGroup["mode"] }
  | { kind: "row"; path: number[]; row: ConditionRow };

/** The model after an edit; a new row or box starts with `newRow(fields)`. */
export function applyEdit(model: ConditionGroup, edit: ConditionEdit, fields: readonly ConditionField[]): ConditionGroup {
  switch (edit.kind) {
    case "addRow":
      return addRow(model, edit.path, newRow(fields));
    case "addGroup":
      return addGroup(model, edit.path, newRow(fields));
    case "remove":
      return removeAt(model, edit.path);
    case "mode":
      return setMode(model, edit.path, edit.mode);
    case "row":
      return replaceRow(model, edit.path, edit.row);
  }
}

/** Every row with its path, in the order of the text. */
export function rowsOf(model: ConditionGroup, path: number[] = []): Array<{ path: number[]; row: ConditionRow }> {
  return model.items.flatMap((item, index) => (isGroup(item) ? rowsOf(item, [...path, index]) : [{ path: [...path, index], row: item }]));
}

// ---------------------------------------------------------------------------------------------------------------------------------------------
// Fields

/** A yes/no field reads 1 or 0 (`boosting`, `head`); the builder shows its row as "is yes/no". */
export type ConditionFieldKind = "number" | "yesNo";

export interface ConditionField {
  name: string;
  kind: ConditionFieldKind;
  /** "moment": an input of the trigger or of every trigger; "setting": a game setting read by name. */
  source: "moment" | "setting";
  label: string;
}

/** The fields a condition of the trigger may read: the trigger's inputs, then the common ones, then the game settings. */
export function conditionFields(
  trigger: string,
  options: Pick<RuleMechanicOptions, "triggers" | "commonInputs" | "settingInputs">,
  labels: { input: (name: string) => string; setting: (name: string) => string }
): ConditionField[] {
  const own = options.triggers.find((entry) => entry.name === trigger)?.inputs ?? [];
  const moment = [...own, ...options.commonInputs].map<ConditionField>((input) => ({
    name: input.name,
    kind: input.min === 0 && input.max === 1 ? "yesNo" : "number",
    source: "moment",
    label: labels.input(input.name),
  }));
  const settings = options.settingInputs.map<ConditionField>((name) => ({ name, kind: "number", source: "setting", label: labels.setting(name) }));
  return [...moment, ...settings];
}

/** A new row: the first field of the list, "is yes" for a yes/no one, else "≥ 1". */
export function newRow(fields: readonly ConditionField[]): ConditionRow {
  const field = fields[0];
  if (field?.kind === "yesNo") return { field: field.name, op: "==", value: { kind: "number", n: 1 } };
  return { field: field?.name ?? "mass", op: ">=", value: { kind: "number", n: 1 } };
}

/** The row on another field: a yes/no field starts at "is yes"; a number field keeps the operator and value (a yes/no row's "≥" then). */
export function withField(row: ConditionRow, field: ConditionField, previous?: ConditionField): ConditionRow {
  if (field.kind === "yesNo") return { field: field.name, op: "==", value: { kind: "number", n: 1 } };
  if (previous?.kind === "yesNo") return { field: field.name, op: ">=", value: { kind: "number", n: 1 } };
  return { ...row, field: field.name, value: { ...row.value } };
}

/**
 * The value switched to a number or to a number times a field: a number keeps the factor (`2 × mass` becomes `2`), a field takes the number as
 * its factor (`2` becomes `2 × mass`, 0 or nothing becomes 1) and the first number field of the list.
 */
export function withValueKind(value: ConditionValue | null, kind: ConditionValue["kind"], fields: readonly ConditionField[]): ConditionValue {
  if (kind === "number") return { kind: "number", n: value?.kind === "number" ? value.n : value?.kind === "field" ? value.factor : 0 };
  if (value?.kind === "field") return { ...value };
  const field = fields.find((entry) => entry.kind === "number") ?? fields[0];
  return { kind: "field", name: field?.name ?? "mass", factor: value?.kind === "number" && value.n !== 0 ? value.n : 1 };
}

/** Yes or no when the row is "is yes" / "is no" (`== 1` / `== 0`); null for any other comparison. */
export function yesNoOf(row: ConditionRow): boolean | null {
  if (row.op !== "==" || row.value.kind !== "number") return null;
  return row.value.n === 1 ? true : row.value.n === 0 ? false : null;
}

export const yesNoRow = (field: string, yes: boolean): ConditionRow => ({ field, op: "==", value: { kind: "number", n: yes ? 1 : 0 } });

/** The rows reading a name the trigger does not offer (its field or the field of its value), by path key: shown marked, never dropped. */
export function unknownFieldRows(model: ConditionGroup, known: (name: string) => boolean): Set<string> {
  return new Set(
    rowsOf(model)
      .filter(({ row }) => !known(row.field) || (row.value.kind === "field" && !known(row.value.name)))
      .map(({ path }) => pathKey(path))
  );
}

/**
 * The key of a setting a rule reads by its short name (`shotCostMass` is `snakeRules.shotCostMass`), found in the groups of the Rules tab's
 * labels; a dotted name is a key already. Null when no group has it.
 */
export function settingKeyOf(name: string, groups: Readonly<Record<string, unknown>>): string | null {
  if (name.includes(".")) return name;
  for (const [group, names] of Object.entries(groups)) {
    if (typeof names === "object" && names !== null && Object.prototype.hasOwnProperty.call(names, name)) return `${group}.${name}`;
  }
  return null;
}

// ---------------------------------------------------------------------------------------------------------------------------------------------
// Problems of the check

/**
 * The row a problem of the server's check is about, by path key: the row at the position the message names (when the text checked is the
 * compiled one), else the first row reading the unknown name it names; null when it names no row.
 */
export function rowOfProblem(message: string, model: ConditionGroup, checkedText: string): string | null {
  const compiled = compileCondition(model);
  const position = errorPosition(message);
  if (position !== null && compiled.text === checkedText.trim()) {
    const span = compiled.spans.find((entry) => position >= entry.start && position <= entry.end);
    if (span) return pathKey(span.path);
  }
  const unknown = /Unknown name '([^']+)'/.exec(message);
  if (unknown) {
    const found = rowsOf(model).find(({ row }) => row.field === unknown[1] || (row.value.kind === "field" && row.value.name === unknown[1]));
    if (found) return pathKey(found.path);
  }
  return null;
}

/** The problems of the condition split into those of a row (by path key) and the rest. */
export function placeProblems(messages: readonly string[], model: ConditionGroup, checkedText: string): { rows: Record<string, string[]>; rest: string[] } {
  const rows: Record<string, string[]> = {};
  const rest: string[] = [];
  for (const message of messages) {
    const key = rowOfProblem(message, model, checkedText);
    if (key === null) rest.push(message);
    else (rows[key] ??= []).push(message);
  }
  return { rows, rest };
}
