import { describe, expect, it } from "vitest";
import { applyPatch, defaultPreferences, STEERINGS, type Steering } from "./controlPreferences";
import { STEERING_WAYS, gameStartPlan, wayOf } from "./steeringWays";

const chosen = (steering: Steering) => applyPatch(defaultPreferences(), steering === "head" || steering === "eyes" ? { steering, faceMode: steering } : { steering }, 1);
const ready = { calibrated: { head: true, eyes: true }, cameraSupported: true };

describe("the ways offered", () => {
  it("are the four the game can do, each once", () => {
    expect(STEERING_WAYS.map((way) => way.id)).toEqual([...STEERINGS]);
  });

  it("say which use the camera and which aim by themselves: the three that aim by themselves exclude each other, so no mix is offered", () => {
    expect(STEERING_WAYS.filter((way) => way.usesCamera).map((way) => way.id)).toEqual(["head", "eyes"]);
    expect(STEERING_WAYS.filter((way) => way.aimsByItself).map((way) => way.id)).toEqual(["mouse", "head", "eyes"]);
    expect(wayOf("keyboard").aimsByItself).toBe(false);
  });

  it("have texts under controls.ways", () => {
    expect(STEERING_WAYS.map((way) => way.messageKey)).toEqual(["controls.ways.keyboard", "controls.ways.mouse", "controls.ways.head", "controls.ways.eyes"]);
  });
});

describe("what a game starts with", () => {
  it("is the keyboard for the keyboard, with nothing asked of the camera", () => {
    expect(gameStartPlan(chosen("keyboard"), ready)).toEqual({ mouseAim: false, face: null, fallback: null });
  });

  it("is mouse aim for mouse aim, and never the camera", () => {
    expect(gameStartPlan(chosen("mouse"), ready)).toEqual({ mouseAim: true, face: null, fallback: null });
  });

  it.each(["head", "eyes"] as const)("is face control in the %s mode when the browser has a camera and the mode is calibrated here", (mode) => {
    expect(gameStartPlan(chosen(mode), ready)).toEqual({ mouseAim: false, face: mode, fallback: null });
  });

  it("falls back to the keyboard, and says why, when the browser has no camera API", () => {
    expect(gameStartPlan(chosen("eyes"), { ...ready, cameraSupported: false })).toEqual({ mouseAim: false, face: null, fallback: "noCameraApi" });
  });

  it("falls back to the keyboard, and says why, when this mode was never calibrated on this device", () => {
    expect(gameStartPlan(chosen("head"), { ...ready, calibrated: { head: false, eyes: true } })).toEqual({ mouseAim: false, face: null, fallback: "notCalibrated" });
    expect(gameStartPlan(chosen("eyes"), { ...ready, calibrated: { head: true, eyes: false } }).fallback).toBe("notCalibrated");
  });

  it("never turns on mouse aim and face control together", () => {
    for (const steering of STEERINGS) {
      const plan = gameStartPlan(chosen(steering), ready);
      expect(plan.mouseAim && plan.face !== null).toBe(false);
    }
  });
});
