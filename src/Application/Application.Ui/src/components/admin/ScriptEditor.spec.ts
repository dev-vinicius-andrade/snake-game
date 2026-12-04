import { EditorView } from "codemirror";
import { describe, expect, it } from "vitest";
import { polyfillTextRanges } from "@/test/gameplayFixtures";
import { mountAdmin, settle } from "@/test/mountAdmin";
import ScriptEditor from "./ScriptEditor.vue";

/**
 * The code editor of a perk script (CodeMirror). jsdom cannot type into CodeMirror's editable area as a keyboard does, so an edit is made the way
 * CodeMirror makes one from a key press: a change dispatched on the editor's view, found from its element.
 */
polyfillTextRanges();

async function mountEditor(props: { modelValue: string; label?: string }) {
  const wrapper = mountAdmin(ScriptEditor, { props });
  await settle();
  return wrapper;
}

const content = (wrapper: Awaited<ReturnType<typeof mountEditor>>) => wrapper.get(".cm-content");
const viewOf = (wrapper: Awaited<ReturnType<typeof mountEditor>>) => EditorView.findFromDOM(wrapper.get(".cm-editor").element as HTMLElement)!;

describe("ScriptEditor", () => {
  it("shows the script, named for screen readers by its label", async () => {
    const wrapper = await mountEditor({ modelValue: "function modify(snake, room) {\n  return {};\n}", label: "Script" });

    expect(content(wrapper).text()).toContain("function modify(snake, room) {");
    expect(content(wrapper).attributes("aria-label")).toBe("Script");
    expect(wrapper.findAll(".cm-line")).toHaveLength(3);
  });

  it("is named Script when no label is given", async () => {
    const wrapper = await mountEditor({ modelValue: "" });

    expect(content(wrapper).attributes("aria-label")).toBe("Script");
  });

  it("sends up the whole script after each edit", async () => {
    const wrapper = await mountEditor({ modelValue: "return 1;" });

    viewOf(wrapper).dispatch({ changes: { from: 7, to: 8, insert: "2" } });

    expect(wrapper.emitted("update:modelValue")).toEqual([["return 2;"]]);
  });

  it("shows a script changed from outside, such as an undo of the page, sending back nothing but that same script", async () => {
    const wrapper = await mountEditor({ modelValue: "return 1;" });

    await wrapper.setProps({ modelValue: "return 3;" });

    expect(content(wrapper).text()).toBe("return 3;");
    expect(viewOf(wrapper).state.doc.toString()).toBe("return 3;");
    expect((wrapper.emitted("update:modelValue") ?? []).every(([text]) => text === "return 3;")).toBe(true);
  });
});
