import { computed, isRef, ref, type Ref } from "vue";
import { useLocale } from "@/composables/useLocale";

/**
 * Sorting of a table of the admin page by one of its columns, on the rows already loaded. A header click sorts ascending, a second
 * descending, a third puts the table's own order back. Empty values (null, undefined, blank text, a number or date that is not one)
 * are last in both directions, and rows that tie keep the order they had.
 */

export type SortType = "text" | "number" | "date" | "boolean";
export type SortDirection = "asc" | "desc";
export type AriaSort = "ascending" | "descending" | "none";

export interface SortColumn<Row> {
  key: string;
  type: SortType;
  /** What the column is sorted by; the row's field named `key` when left out. */
  value?: (row: Row) => unknown;
  /** Orders two rows ascending, in place of comparing their values: for a column that is not one plain value. */
  compare?: (a: Row, b: Row) => number;
}

export interface SortState {
  key: string;
  direction: SortDirection;
}

type Source<T> = Ref<T> | (() => T);
const read = <T>(source: Source<T>): T => (isRef(source) ? source.value : source());

const collators = new Map<string, Intl.Collator>();
function collatorOf(locale: string): Intl.Collator {
  let collator = collators.get(locale);
  if (!collator) {
    collator = new Intl.Collator(locale, { numeric: true, sensitivity: "base" });
    collators.set(locale, collator);
  }
  return collator;
}

/** The value of a cell as the column compares it; null when the cell is empty for that type. */
function normalize(value: unknown, type: SortType): string | number | boolean | null {
  if (value === null || value === undefined) return null;
  switch (type) {
    case "text": {
      const text = String(value);
      return text.trim() === "" ? null : text;
    }
    case "number": {
      if (typeof value === "string" && value.trim() === "") return null;
      const number = typeof value === "number" ? value : Number(value);
      return Number.isNaN(number) ? null : number;
    }
    case "date": {
      if (typeof value === "string" && value.trim() === "") return null;
      const time = value instanceof Date ? value.getTime() : new Date(value as string | number).getTime();
      return Number.isNaN(time) ? null : time;
    }
    case "boolean":
      return typeof value === "boolean" ? value : null;
  }
}

function compareValues(a: string | number | boolean, b: string | number | boolean, type: SortType, locale: string): number {
  if (type === "text") return collatorOf(locale).compare(a as string, b as string);
  // Ascending puts true first.
  if (type === "boolean") return a === b ? 0 : a ? -1 : 1;
  return (a as number) - (b as number);
}

/** The rows in the order of the column and direction; a copy, the rows given are left as they are. */
export function sortRows<Row>(rows: readonly Row[], column: SortColumn<Row>, direction: SortDirection, locale: string): Row[] {
  const sign = direction === "asc" ? 1 : -1;
  const accessor = column.value ?? ((row: Row) => (row as Record<string, unknown>)[column.key]);
  const decorated = rows.map((row, index) => ({ row, index, value: column.compare ? row : normalize(accessor(row), column.type) }));
  decorated.sort((a, b) => {
    if (column.compare) return sign * column.compare(a.row, b.row) || a.index - b.index;
    if (a.value === null && b.value === null) return a.index - b.index;
    if (a.value === null) return 1;
    if (b.value === null) return -1;
    return sign * compareValues(a.value as string | number | boolean, b.value as string | number | boolean, column.type, locale) || a.index - b.index;
  });
  return decorated.map((entry) => entry.row);
}

/** What a header click makes of the sort: ascending on a new column, then descending, then none (the table's own order). */
export function nextSort(current: SortState | null, key: string): SortState | null {
  if (!current || current.key !== key) return { key, direction: "asc" };
  return current.direction === "asc" ? { key, direction: "desc" } : null;
}

export function ariaSortOf(active: boolean, direction: SortDirection | null): AriaSort {
  if (!active || !direction) return "none";
  return direction === "asc" ? "ascending" : "descending";
}

export function useSortableTable<Row>(rows: Source<readonly Row[]>, columns: readonly SortColumn<Row>[], options: { locale?: Source<string> } = {}) {
  const locale = options.locale ?? useLocale().locale;
  const state = ref<SortState | null>(null);

  const sortKey = computed(() => state.value?.key ?? null);
  const sortDirection = computed<SortDirection | null>(() => state.value?.direction ?? null);

  const sortedRows = computed<Row[]>(() => {
    const all = read(rows);
    const current = state.value;
    const column = current ? columns.find((entry) => entry.key === current.key) : undefined;
    if (!current || !column) return [...all];
    return sortRows(all, column, current.direction, read(locale));
  });

  function toggle(key: string) {
    if (!columns.some((column) => column.key === key)) return;
    state.value = nextSort(state.value, key);
  }

  const ariaSort = (key: string): AriaSort => ariaSortOf(sortKey.value === key, sortDirection.value);

  /** The props of the header of a column, for `SortableHeader`. */
  const header = (key: string) => ({ active: sortKey.value === key, direction: sortKey.value === key ? sortDirection.value : null });

  return { sortedRows, sortKey, sortDirection, toggle, ariaSort, header };
}
