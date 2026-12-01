import type { ControlPreferences, FaceMode, Steering } from "./controlPreferences";

/**
 * The ways to steer the page offers, as the game really has them. Keyboard, controller and touch are always on, whatever is chosen: a key or the stick
 * takes the steering back for a second from a way that aims by itself, and the keys (and mouse buttons) shoot and boost next to it. Mouse aim, head and
 * face and eyes each steer by themselves, so only one of them can be on: the game offers no mix of them, and neither does this list.
 */
export interface SteeringWay {
  id: Steering;
  /** Messages under `controls.ways.<id>`: `title` and `hint`. */
  messageKey: string;
  /** Uses the camera, so it needs the browser's permission and a calibration. */
  usesCamera: boolean;
  /** Aims by itself (needs keyboard, controller or touch only for what it has no gesture for). */
  aimsByItself: boolean;
}

export const STEERING_WAYS: readonly SteeringWay[] = [
  { id: "keyboard", messageKey: "controls.ways.keyboard", usesCamera: false, aimsByItself: false },
  { id: "mouse", messageKey: "controls.ways.mouse", usesCamera: false, aimsByItself: true },
  { id: "head", messageKey: "controls.ways.head", usesCamera: true, aimsByItself: true },
  { id: "eyes", messageKey: "controls.ways.eyes", usesCamera: true, aimsByItself: true },
];

export const wayOf = (steering: Steering): SteeringWay => STEERING_WAYS.find((way) => way.id === steering) ?? STEERING_WAYS[0];

/** What the game can tell about this device before it asks anything of it. */
export interface StartContext {
  /** Whether a calibration is saved on this device, for each mode. */
  calibrated: Record<FaceMode, boolean>;
  /** Whether the browser has a camera API at all (it needs https or localhost). */
  cameraSupported: boolean;
}

/** Why a game did not start the preferred way. */
export type StartFallback = "noCameraApi" | "notCalibrated";

export interface StartPlan {
  /** Start with mouse aim on. */
  mouseAim: boolean;
  /** Start face control in this mode: ask for the camera, once. Null for no face control. */
  face: FaceMode | null;
  /** The way chosen could not be used here: the game starts with the keyboard (and controller, touch) and says so once. */
  fallback: StartFallback | null;
}

/**
 * What a game starts with. Face control starts only when the browser has a camera API and this mode is calibrated here, because calibrating takes
 * a moment of looking at dots, not of steering a moving snake; otherwise the game starts with the keyboard and says why. Whether the player then allows the
 * camera is only known when it is asked: the game handles a refusal itself.
 */
export function gameStartPlan(preferences: ControlPreferences, context: StartContext): StartPlan {
  if (preferences.steering === "mouse") return { mouseAim: true, face: null, fallback: null };
  if (preferences.steering === "head" || preferences.steering === "eyes") {
    const mode = preferences.steering;
    if (!context.cameraSupported) return { mouseAim: false, face: null, fallback: "noCameraApi" };
    if (!context.calibrated[mode]) return { mouseAim: false, face: null, fallback: "notCalibrated" };
    return { mouseAim: false, face: mode, fallback: null };
  }
  return { mouseAim: false, face: null, fallback: null };
}
