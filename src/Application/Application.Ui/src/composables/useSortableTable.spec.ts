import { describe, expect, it } from "vitest";
import { ref } from "vue";
import { ariaSortOf, nextSort, sortRows, useSortableTable, type SortColumn } from "./useSortableTable";

interface Row {
  id: number;
  name?: string | null;
  score?: number | string | null;
  at?: string | null;
  on?: boolean | null;
}

const ids = (rows: Row[]) => rows.map((row) => row.id);
const column = (key: keyof Row, type: SortColumn<Row>["type"]): SortColumn<Row> => ({ key, type });

describe("sortRows", () => {
  it("sorts text with the collation of the locale, numbers inside text by value and case ignored", () => {
    const rows: Row[] = [
      { id: 1, name: "room 10" },
      { id: 2, name: "Room 2" },
      { id: 3, name: "alpha" },
    ];

    expect(ids(sortRows(rows, column("name", "text"), "asc", "en"))).toEqual([3, 2, 1]);
    expect(ids(sortRows(rows, column("name", "text"), "desc", "en"))).toEqual([1, 2, 3]);
  });

  it("orders accented letters as the locale does", () => {
    const rows: Row[] = [
      { id: 1, name: "Óscar" },
      { id: 2, name: "Paulo" },
      { id: 3, name: "Nara" },
    ];

    expect(ids(sortRows(rows, column("name", "text"), "asc", "pt"))).toEqual([3, 1, 2]);
  });

  it("sorts numbers by value, not as text", () => {
    const rows: Row[] = [
      { id: 1, score: 10 },
      { id: 2, score: 9 },
      { id: 3, score: "100" },
    ];

    expect(ids(sortRows(rows, column("score", "number"), "asc", "en"))).toEqual([2, 1, 3]);
    expect(ids(sortRows(rows, column("score", "number"), "desc", "en"))).toEqual([3, 1, 2]);
  });

  it("sorts dates by time", () => {
    const rows: Row[] = [
      { id: 1, at: "2026-03-01T10:00:00Z" },
      { id: 2, at: "2025-12-31T23:59:59Z" },
      { id: 3, at: "2026-03-01T09:00:00Z" },
    ];

    expect(ids(sortRows(rows, column("at", "date"), "asc", "en"))).toEqual([2, 3, 1]);
    expect(ids(sortRows(rows, column("at", "date"), "desc", "en"))).toEqual([1, 3, 2]);
  });

  it("puts true first ascending and false first descending", () => {
    const rows: Row[] = [
      { id: 1, on: false },
      { id: 2, on: true },
      { id: 3, on: false },
    ];

    expect(ids(sortRows(rows, column("on", "boolean"), "asc", "en"))).toEqual([2, 1, 3]);
    expect(ids(sortRows(rows, column("on", "boolean"), "desc", "en"))).toEqual([1, 3, 2]);
  });

  it("keeps empty values last in both directions", () => {
    const rows: Row[] = [
      { id: 1, name: null },
      { id: 2, name: "b" },
      { id: 3, name: "  " },
      { id: 4 },
      { id: 5, name: "a" },
    ];

    expect(ids(sortRows(rows, column("name", "text"), "asc", "en"))).toEqual([5, 2, 1, 3, 4]);
    expect(ids(sortRows(rows, column("name", "text"), "desc", "en"))).toEqual([2, 5, 1, 3, 4]);
  });

  it("treats a number or a date that is not one as empty", () => {
    const numbers: Row[] = [{ id: 1, score: "x" }, { id: 2, score: 3 }, { id: 3, score: "" }];
    const dates: Row[] = [{ id: 1, at: "never" }, { id: 2, at: "2026-01-01" }, { id: 3, at: null }];

    expect(ids(sortRows(numbers, column("score", "number"), "desc", "en"))).toEqual([2, 1, 3]);
    expect(ids(sortRows(dates, column("at", "date"), "desc", "en"))).toEqual([2, 1, 3]);
  });

  it("keeps the original order of rows that tie, in both directions", () => {
    const rows: Row[] = [
      { id: 1, score: 1 },
      { id: 2, score: 2 },
      { id: 3, score: 1 },
      { id: 4, score: 2 },
    ];

    expect(ids(sortRows(rows, column("score", "number"), "asc", "en"))).toEqual([1, 3, 2, 4]);
    expect(ids(sortRows(rows, column("score", "number"), "desc", "en"))).toEqual([2, 4, 1, 3]);
  });

  it("uses the value accessor and the compare function of a column", () => {
    const rows: Row[] = [
      { id: 1, name: "bb" },
      { id: 2, name: "a" },
      { id: 3, name: "ccc" },
    ];
    const byLength: SortColumn<Row> = { key: "length", type: "number", value: (row) => row.name?.length };
    const reversed: SortColumn<Row> = { key: "custom", type: "text", compare: (a, b) => b.id - a.id };

    expect(ids(sortRows(rows, byLength, "asc", "en"))).toEqual([2, 1, 3]);
    expect(ids(sortRows(rows, reversed, "asc", "en"))).toEqual([3, 2, 1]);
    expect(ids(sortRows(rows, reversed, "desc", "en"))).toEqual([1, 2, 3]);
  });

  it("leaves the rows it is given in their order", () => {
    const rows: Row[] = [{ id: 2, score: 2 }, { id: 1, score: 1 }];

    sortRows(rows, column("score", "number"), "asc", "en");

    expect(ids(rows)).toEqual([2, 1]);
  });
});

describe("nextSort and ariaSortOf", () => {
  it("goes ascending, descending, then back to none on the same column", () => {
    const first = nextSort(null, "name");
    const second = nextSort(first, "name");
    const third = nextSort(second, "name");

    expect(first).toEqual({ key: "name", direction: "asc" });
    expect(second).toEqual({ key: "name", direction: "desc" });
    expect(third).toBeNull();
  });

  it("starts ascending on another column", () => {
    expect(nextSort({ key: "name", direction: "desc" }, "score")).toEqual({ key: "score", direction: "asc" });
  });

  it("says the aria-sort of a header", () => {
    expect(ariaSortOf(true, "asc")).toBe("ascending");
    expect(ariaSortOf(true, "desc")).toBe("descending");
    expect(ariaSortOf(false, "asc")).toBe("none");
    expect(ariaSortOf(true, null)).toBe("none");
  });
});

describe("useSortableTable", () => {
  const columns: SortColumn<Row>[] = [column("name", "text"), column("score", "number")];

  it("cycles a column through ascending, descending and the original order in three clicks", () => {
    const rows = ref<Row[]>([
      { id: 1, name: "b", score: 1 },
      { id: 2, name: "c", score: 3 },
      { id: 3, name: "a", score: 2 },
    ]);
    const table = useSortableTable(rows, columns, { locale: () => "en" });

    expect(ids(table.sortedRows.value)).toEqual([1, 2, 3]);
    expect(table.ariaSort("name")).toBe("none");

    table.toggle("name");
    expect(ids(table.sortedRows.value)).toEqual([3, 1, 2]);
    expect(table.sortKey.value).toBe("name");
    expect(table.sortDirection.value).toBe("asc");
    expect(table.ariaSort("name")).toBe("ascending");
    expect(table.ariaSort("score")).toBe("none");
    expect(table.header("name")).toEqual({ active: true, direction: "asc" });
    expect(table.header("score")).toEqual({ active: false, direction: null });

    table.toggle("name");
    expect(ids(table.sortedRows.value)).toEqual([2, 1, 3]);
    expect(table.ariaSort("name")).toBe("descending");

    table.toggle("name");
    expect(ids(table.sortedRows.value)).toEqual([1, 2, 3]);
    expect(table.sortKey.value).toBeNull();
    expect(table.ariaSort("name")).toBe("none");
  });

  it("sorts by one column at a time", () => {
    const rows = ref<Row[]>([
      { id: 1, name: "b", score: 3 },
      { id: 2, name: "a", score: 1 },
    ]);
    const table = useSortableTable(rows, columns, { locale: () => "en" });

    table.toggle("name");
    table.toggle("score");

    expect(table.sortKey.value).toBe("score");
    expect(table.ariaSort("name")).toBe("none");
    expect(ids(table.sortedRows.value)).toEqual([2, 1]);
  });

  it("keeps the sort when the rows change, and ignores a column it does not know", () => {
    const rows = ref<Row[]>([{ id: 1, score: 2 }]);
    const table = useSortableTable(() => rows.value, columns, { locale: () => "en" });

    table.toggle("actions");
    expect(table.sortKey.value).toBeNull();

    table.toggle("score");
    rows.value = [...rows.value, { id: 2, score: 1 }];

    expect(ids(table.sortedRows.value)).toEqual([2, 1]);
  });

  it("follows the locale it is given", () => {
    const locale = ref("en");
    const rows = ref<Row[]>([{ id: 1, name: "zebra" }, { id: 2, name: "äpple" }]);
    const table = useSortableTable(rows, [column("name", "text")], { locale });

    table.toggle("name");
    expect(ids(table.sortedRows.value)).toEqual([2, 1]);

    // Swedish puts ä after z.
    locale.value = "sv";
    expect(ids(table.sortedRows.value)).toEqual([1, 2]);
  });
});
