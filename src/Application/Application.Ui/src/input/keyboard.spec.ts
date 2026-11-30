import { describe, expect, it } from "vitest";
import { directionForKey, initialKeyboardState, keyboardAim, reduceKey, reduceMouse, releaseAll, type KeyboardState } from "./keyboard";

function press(state: KeyboardState, ...codes: string[]) {
  return codes.reduce(
    (result, code) => {
      const next = reduceKey(result.state, { code, pressed: true });
      return { state: next.state, intents: [...result.intents, ...next.intents] };
    },
    { state, intents: [] as ReturnType<typeof reduceKey>["intents"] }
  );
}

describe("directionForKey", () => {
  it.each([
    ["ArrowUp", "up"],
    ["KeyW", "up"],
    ["ArrowDown", "down"],
    ["KeyS", "down"],
    ["ArrowLeft", "left"],
    ["KeyA", "left"],
    ["ArrowRight", "right"],
    ["KeyD", "right"],
  ])("maps %s to %s", (code, direction) => {
    expect(directionForKey(code)).toBe(direction);
  });

  it.each(["Space", "KeyQ", "Enter", ""])("returns null for %j", (code) => {
    expect(directionForKey(code)).toBeNull();
  });
});

describe("reduceKey directions", () => {
  it("emits a direction intent when a direction key goes down", () => {
    const result = reduceKey(initialKeyboardState, { code: "ArrowUp", pressed: true });

    expect(result.intents).toEqual([{ type: "direction", direction: "up" }]);
    expect(result.handled).toBe(true);
  });

  it("goes diagonally while a key of each axis is held", () => {
    const { intents } = press(initialKeyboardState, "ArrowUp", "ArrowLeft");

    expect(intents).toEqual([
      { type: "direction", direction: "up" },
      { type: "steer", angle: (-3 * Math.PI) / 4, keys: true },
    ]);
  });

  it.each([
    ["KeyW", "KeyD", -Math.PI / 4],
    ["KeyW", "KeyA", (-3 * Math.PI) / 4],
    ["KeyS", "KeyD", Math.PI / 4],
    ["KeyS", "KeyA", (3 * Math.PI) / 4],
  ])("%s with %s is one of the four diagonals", (first, second, angle) => {
    const aim = keyboardAim([first, second]);

    expect(aim).toEqual({ type: "steer", angle, keys: true });
    expect(keyboardAim([second, first])).toEqual(aim);
  });

  it("makes the latest pressed key of an axis win over the opposite one", () => {
    const { intents } = press(initialKeyboardState, "KeyA", "KeyD");

    expect(intents).toEqual([
      { type: "direction", direction: "left" },
      { type: "direction", direction: "right" },
    ]);
  });

  it("goes back to the opposite key when the one that won is released", () => {
    const held = press(initialKeyboardState, "KeyA", "KeyD").state;

    expect(reduceKey(held, { code: "KeyD", pressed: false }).intents).toEqual([{ type: "direction", direction: "left" }]);
  });

  it("turns a diagonal over when the key of one axis changes", () => {
    const held = press(initialKeyboardState, "KeyW", "KeyD").state;

    expect(reduceKey(held, { code: "KeyA", pressed: true }).intents).toEqual([{ type: "steer", angle: (-3 * Math.PI) / 4, keys: true }]);
  });

  it("points nowhere with no key held", () => {
    expect(keyboardAim([])).toBeNull();
  });

  it("falls back to the previous held key when the active key is released", () => {
    const held = press(initialKeyboardState, "ArrowUp", "ArrowLeft").state;

    const result = reduceKey(held, { code: "ArrowLeft", pressed: false });

    expect(result.intents).toEqual([{ type: "direction", direction: "up" }]);
  });

  it("straightens out when one key of a diagonal is released", () => {
    const held = press(initialKeyboardState, "ArrowUp", "ArrowLeft").state;

    const result = reduceKey(held, { code: "ArrowUp", pressed: false });

    expect(result.intents).toEqual([{ type: "direction", direction: "left" }]);
  });

  it("emits nothing when a key that did not decide its axis is released", () => {
    const held = press(initialKeyboardState, "KeyA", "KeyD").state;

    expect(reduceKey(held, { code: "KeyA", pressed: false }).intents).toEqual([]);
  });

  it("keeps moving when the last direction key is released", () => {
    const held = press(initialKeyboardState, "ArrowUp").state;

    const result = reduceKey(held, { code: "ArrowUp", pressed: false });

    expect(result.intents).toEqual([]);
    expect(result.state.held).toEqual([]);
  });

  it("does not repeat an intent while a key auto repeats", () => {
    const held = press(initialKeyboardState, "ArrowUp").state;

    const result = reduceKey(held, { code: "ArrowUp", pressed: true, repeat: true });

    expect(result.intents).toEqual([]);
    expect(result.handled).toBe(true);
  });

  it("treats arrow and letter keys for the same direction as separate keys", () => {
    const held = press(initialKeyboardState, "ArrowUp", "KeyW").state;

    const afterOneRelease = reduceKey(held, { code: "KeyW", pressed: false });

    expect(afterOneRelease.state.held).toEqual(["ArrowUp"]);
    expect(afterOneRelease.intents).toEqual([]);
  });

  it("does not emit when the new active key means the same direction", () => {
    const { intents } = press(initialKeyboardState, "ArrowUp", "KeyW");

    expect(intents).toEqual([{ type: "direction", direction: "up" }]);
  });
});

describe("reduceKey abilities", () => {
  it.each(["KeyE", "KeyQ"])("uses a cooldown perk when %s goes down", (code) => {
    const result = reduceKey(initialKeyboardState, { code, pressed: true });

    expect(result.intents).toEqual([{ type: "ability" }]);
    expect(result.handled).toBe(true);
  });

  it("does not use it again while the key auto repeats", () => {
    const result = reduceKey(initialKeyboardState, { code: "KeyE", pressed: true, repeat: true });

    expect(result.intents).toEqual([]);
    expect(result.handled).toBe(true);
  });

  it("says nothing when the key goes up", () => {
    expect(reduceKey(initialKeyboardState, { code: "KeyE", pressed: false }).intents).toEqual([]);
  });
});

describe("reduceKey shoot release", () => {
  it("tells when the space key that shot is let go", () => {
    const down = reduceKey(initialKeyboardState, { code: "Space", pressed: true });
    const up = reduceKey(down.state, { code: "Space", pressed: false });

    expect(up.intents).toEqual([{ type: "shootRelease" }]);
  });

  it("says nothing about a release that never shot", () => {
    expect(reduceKey(initialKeyboardState, { code: "Space", pressed: false }).intents).toEqual([]);
  });

  it("lets go of the shoot control when the window loses focus", () => {
    const down = reduceKey(initialKeyboardState, { code: "Space", pressed: true });

    expect(releaseAll(down.state).intents).toEqual([{ type: "shootRelease" }]);
  });

  it("tells when the left mouse button that shot is let go", () => {
    const down = reduceMouse(initialKeyboardState, { button: 0, pressed: true });

    expect(reduceMouse(down.state, { button: 0, pressed: false }).intents).toEqual([{ type: "shootRelease" }]);
  });
});

describe("reduceKey shoot and boost", () => {
  it("shoots on a fresh space press", () => {
    expect(reduceKey(initialKeyboardState, { code: "Space", pressed: true }).intents).toEqual([{ type: "shoot" }]);
  });

  it("does not shoot on auto repeat or release", () => {
    expect(reduceKey(initialKeyboardState, { code: "Space", pressed: true, repeat: true }).intents).toEqual([]);
    expect(reduceKey(initialKeyboardState, { code: "Space", pressed: false }).intents).toEqual([]);
  });

  it("still marks space as handled so the page does not scroll", () => {
    expect(reduceKey(initialKeyboardState, { code: "Space", pressed: false }).handled).toBe(true);
  });

  it.each(["ShiftLeft", "ShiftRight"])("boosts while %s is held", (code) => {
    const down = reduceKey(initialKeyboardState, { code, pressed: true });
    const up = reduceKey(down.state, { code, pressed: false });

    expect(down.intents).toEqual([{ type: "boost", active: true }]);
    expect(up.intents).toEqual([{ type: "boost", active: false }]);
  });

  it("does not emit boost twice", () => {
    const down = reduceKey(initialKeyboardState, { code: "ShiftLeft", pressed: true });

    expect(reduceKey(down.state, { code: "ShiftRight", pressed: true }).intents).toEqual([]);
  });

  it("does not emit boost off when not boosting", () => {
    expect(reduceKey(initialKeyboardState, { code: "ShiftLeft", pressed: false }).intents).toEqual([]);
  });
});

describe("reduceKey misc", () => {
  it("ignores keys that mean nothing", () => {
    const result = reduceKey(initialKeyboardState, { code: "KeyZ", pressed: true });

    expect(result.handled).toBe(false);
    expect(result.intents).toEqual([]);
    expect(result.state).toBe(initialKeyboardState);
  });

  it("never mutates the previous state", () => {
    const before = press(initialKeyboardState, "ArrowUp").state;
    const snapshot = JSON.stringify(before);

    reduceKey(before, { code: "ArrowLeft", pressed: true });

    expect(JSON.stringify(before)).toBe(snapshot);
  });
});

describe("releaseAll", () => {
  it("stops boosting and forgets held keys", () => {
    const state = press(press(initialKeyboardState, "ArrowUp").state, "ShiftLeft").state;

    const result = releaseAll(state);

    expect(result.intents).toEqual([{ type: "boost", active: false }]);
    expect(result.state).toEqual(initialKeyboardState);
  });

  it("emits nothing when nothing was active", () => {
    expect(releaseAll(initialKeyboardState).intents).toEqual([]);
  });
});

describe("reduceMouse", () => {
  it("shoots on a left button press", () => {
    const result = reduceMouse(initialKeyboardState, { button: 0, pressed: true });

    expect(result.intents).toEqual([{ type: "shoot" }]);
    expect(result.handled).toBe(true);
  });

  it("does not shoot when the left button is released", () => {
    expect(reduceMouse(initialKeyboardState, { button: 0, pressed: false }).intents).toEqual([]);
  });

  it("boosts while the right button is held", () => {
    const down = reduceMouse(initialKeyboardState, { button: 2, pressed: true });
    const up = reduceMouse(down.state, { button: 2, pressed: false });

    expect(down.intents).toEqual([{ type: "boost", active: true }]);
    expect(up.intents).toEqual([{ type: "boost", active: false }]);
  });

  it("leaves other buttons alone", () => {
    const result = reduceMouse(initialKeyboardState, { button: 1, pressed: true });

    expect(result.intents).toEqual([]);
    expect(result.handled).toBe(false);
  });
});

