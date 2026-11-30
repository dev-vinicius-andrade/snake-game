import type { ControlDirection } from "@/types/game";
import type { ControlIntent } from "./intents";

export type { ControlIntent };

export interface KeyboardState {
  /**
   * Direction key codes currently held, oldest first. On each axis the last one decides (left or right, up or down), and a key of each
   * axis held together is a diagonal.
   */
  readonly held: readonly string[];
  readonly boosting: boolean;
  /** A shoot key or mouse button is held. */
  readonly shooting: boolean;
}

export interface KeyInput {
  code: string;
  pressed: boolean;
  repeat?: boolean;
}

export interface KeyResult {
  state: KeyboardState;
  intents: ControlIntent[];
  /** True when the key means something to the game, so the browser default should be prevented. */
  handled: boolean;
}

export const initialKeyboardState: KeyboardState = { held: [], boosting: false, shooting: false };

const DIRECTION_KEYS: ReadonlyMap<string, ControlDirection> = new Map([
  ["ArrowUp", "up"],
  ["KeyW", "up"],
  ["ArrowDown", "down"],
  ["KeyS", "down"],
  ["ArrowLeft", "left"],
  ["KeyA", "left"],
  ["ArrowRight", "right"],
  ["KeyD", "right"],
]);
const SHOOT_KEYS: ReadonlySet<string> = new Set(["Space"]);
const BOOST_KEYS: ReadonlySet<string> = new Set(["ShiftLeft", "ShiftRight"]);
const ABILITY_KEYS: ReadonlySet<string> = new Set(["KeyE", "KeyQ"]);

export const directionForKey = (code: string): ControlDirection | null => DIRECTION_KEYS.get(code) ?? null;

const HORIZONTAL: ReadonlySet<ControlDirection> = new Set(["left", "right"]);

/** The last held key of an axis decides that axis: pressing right while left is held turns right. */
function latestOf(held: readonly string[], horizontal: boolean): ControlDirection | null {
  for (let index = held.length - 1; index >= 0; index--) {
    const direction = directionForKey(held[index]);
    if (direction && HORIZONTAL.has(direction) === horizontal) return direction;
  }
  return null;
}

/**
 * Where the held keys point: one of the four directions, or a diagonal when a key of each axis is held (W and D together go up and to
 * the right). Null when none is held. A diagonal is an angle in radians, 0 to the right and growing clockwise as the screen does.
 */
export function keyboardAim(held: readonly string[]): ControlIntent | null {
  const across = latestOf(held, true);
  const along = latestOf(held, false);
  if (across && along) {
    const angle = Math.atan2(along === "down" ? 1 : -1, across === "right" ? 1 : -1);
    return { type: "steer", angle, keys: true };
  }
  const direction = across ?? along;
  return direction ? { type: "direction", direction } : null;
}

const sameAim = (a: ControlIntent | null, b: ControlIntent | null) =>
  a?.type === b?.type &&
  (a?.type === "direction" && b?.type === "direction" ? a.direction === b.direction : true) &&
  (a?.type === "steer" && b?.type === "steer" ? a.angle === b.angle : true);

function reduceDirectionKey(state: KeyboardState, { code, pressed }: KeyInput): KeyResult {
  const held = pressed
    ? state.held.includes(code)
      ? state.held
      : [...state.held, code]
    : state.held.filter((heldCode) => heldCode !== code);
  const after = keyboardAim(held);
  const intents: ControlIntent[] = after && !sameAim(after, keyboardAim(state.held)) ? [after] : [];
  const changed = held.length !== state.held.length;
  return { state: changed ? { ...state, held } : state, intents, handled: true };
}

function reduceBoostKey(state: KeyboardState, { pressed }: KeyInput): KeyResult {
  if (state.boosting === pressed) return { state, intents: [], handled: true };
  return { state: { ...state, boosting: pressed }, intents: [{ type: "boost", active: pressed }], handled: true };
}

function reduceShoot(state: KeyboardState, pressed: boolean, repeat: boolean): KeyResult {
  if (pressed) {
    const fresh = !repeat && !state.shooting;
    return {
      state: fresh ? { ...state, shooting: true } : state,
      intents: fresh ? [{ type: "shoot" }] : [],
      handled: true,
    };
  }
  if (!state.shooting) return { state, intents: [], handled: true };
  return { state: { ...state, shooting: false }, intents: [{ type: "shootRelease" }], handled: true };
}

/** A cooldown perk is used once per press: holding the key does not use it again. */
function reduceAbilityKey(state: KeyboardState, { pressed, repeat }: KeyInput): KeyResult {
  const intents: ControlIntent[] = pressed && repeat !== true ? [{ type: "ability" }] : [];
  return { state, intents, handled: true };
}

export function reduceKey(state: KeyboardState, input: KeyInput): KeyResult {
  if (ABILITY_KEYS.has(input.code)) return reduceAbilityKey(state, input);
  if (DIRECTION_KEYS.has(input.code)) return reduceDirectionKey(state, input);
  if (SHOOT_KEYS.has(input.code)) return reduceShoot(state, input.pressed, input.repeat === true);
  if (BOOST_KEYS.has(input.code)) return reduceBoostKey(state, input);
  return { state, intents: [], handled: false };
}

export interface MouseInput {
  button: number;
  pressed: boolean;
}

const MOUSE_SHOOT = 0;
const MOUSE_BOOST = 2;

/** Left click shoots, holding the right button boosts. */
export function reduceMouse(state: KeyboardState, input: MouseInput): KeyResult {
  if (input.button === MOUSE_SHOOT) return reduceShoot(state, input.pressed, false);
  if (input.button === MOUSE_BOOST) return reduceBoostKey(state, { code: "", pressed: input.pressed });
  return { state, intents: [], handled: false };
}

/** Window lost focus: key-up events will never arrive, so forget everything that is held. */
export function releaseAll(state: KeyboardState): KeyResult {
  const intents: ControlIntent[] = [
    ...(state.boosting ? [{ type: "boost", active: false } as const] : []),
    ...(state.shooting ? [{ type: "shootRelease" } as const] : []),
  ];
  return { state: initialKeyboardState, intents, handled: true };
}
