import { profileModal } from "./useProfileModal";
import { shallowRef, watch } from "vue";
import { InputArbiter } from "@/input/arbiter";
import type { ControlIntent } from "@/input/intents";
import type { useGameConnection } from "./useGameConnection";
import { useGamepadControls } from "./useGamepadControls";
import { useKeyboardControls, type KeyEventTarget } from "./useKeyboardControls";
import type { JoinTarget, useManagerJoin } from "./useManagerJoin";
import { rejoinDelayMs, resumeNoticeOf, shouldKeepTrying, type ResumeNotice, type StepAwayAnswer, type StepAwayRefusal } from "@/game/lifeKeeping";
import type { JoinAssignment } from "@/types/game";

/** `rejoining`: the link to the game was lost, or the server is restarting, and the page is getting back in by itself (docs/GAME_DESIGN.md, 5c). */
/** `away`: the player stepped away and its snake left the world, its life kept (docs/GAME_DESIGN.md, 5d). */
export type SessionPhase = "idle" | "joining" | "playing" | "rejoining" | "away" | "dead" | "error";

type GameConnection = ReturnType<typeof useGameConnection>;

export interface SnakeSessionDeps {
  joiner: Pick<ReturnType<typeof useManagerJoin>, "join" | "cancel">;
  game: Pick<
    ReturnType<typeof useGameConnection>,
    "death" | "roomClosed" | "connect" | "changeDirection" | "steer" | "shoot" | "boost" | "useAbility" | "setAutoAbilities" | "leave"
  > &
    Partial<Pick<GameConnection, "status" | "restarting" | "resumed" | "notInRoom" | "steppedAway" | "stepAway" | "cancelStepAway">>;
  /** Waits that long; for tests. Defaults to a timer. */
  wait?: (ms: number) => Promise<void>;
  /** Where key events come from. Defaults to `window`. */
  keyboardTarget?: KeyEventTarget;
  /** True while the snake has the auto fire perk: holding the shoot control then keeps shooting. */
  autoFire?: () => boolean;
  /** True while the player steers with the eyes or the face, which have no key for cooldown perks: the server then uses them by itself. */
  autoAbilities?: () => boolean;
  /** Clock for input arbitration, in milliseconds. Defaults to `Date.now`. */
  now?: () => number;
}

type IntentHandlers = { [K in ControlIntent["type"]]: (intent: Extract<ControlIntent, { type: K }>) => void };

/**
 * One play session from the player's point of view: ask the manager for a game server, connect,
 * route controls to the game, notice death. Views only call `start`, `stop` and read the state.
 */
/** How often a held shoot control shoots with auto fire. The server's cooldown decides how many shots actually go. */
const AUTO_FIRE_MS = 90;

export function useSnakeSession({
  joiner,
  game,
  keyboardTarget,
  autoFire = () => false,
  autoAbilities = () => false,
  now = Date.now,
  wait = (ms) => new Promise((resolve) => setTimeout(resolve, ms)),
}: SnakeSessionDeps) {
  const arbiter = new InputArbiter();
  const phase = shallowRef<SessionPhase>("idle");
  const error = shallowRef<string | null>(null);
  /** What to tell the player once it is back in after a lost link or a restart; shown once by the view. */
  const notice = shallowRef<ResumeNotice | null>(null);
  /** Why the last step away was refused, to say so plainly; null when it was not. */
  const refusal = shallowRef<StepAwayRefusal | null>(null);
  /** After stepping away: whether the life is waiting. */
  const away = shallowRef<{ kept: boolean } | null>(null);
  let stopped = false;
  let rejoining = false;
  let lastNickname = "";
  let lastTarget: JoinTarget | undefined;
  let lastAssignment: JoinAssignment | null = null;
  let boosting = false;
  let autoFireTimer: ReturnType<typeof setInterval> | null = null;

  function stopAutoFire() {
    if (autoFireTimer) clearInterval(autoFireTimer);
    autoFireTimer = null;
  }

  function startAutoFire() {
    stopAutoFire();
    if (autoFire()) autoFireTimer = setInterval(() => game.shoot(), AUTO_FIRE_MS);
  }

  const handlers: IntentHandlers = {
    direction: (intent) => game.changeDirection(intent.direction),
    steer: (intent) => game.steer(intent.angle),
    shoot: () => {
      game.shoot();
      startAutoFire();
    },
    shootRelease: () => stopAutoFire(),
    boost: (intent) => {
      boosting = intent.active;
      game.boost(intent.active);
    },
    ability: () => game.useAbility(),
  };

  function handleIntent(intent: ControlIntent) {
    if (phase.value !== "playing") return;
    (handlers[intent.type] as (intent: ControlIntent) => void)(intent);
  }

  const keyboard = useKeyboardControls({
    target: keyboardTarget,
    onIntent: (intent) => {
      arbiter.noteKeyboard(intent, now());
      handleIntent(intent);
    },
    enabled: () => phase.value === "playing" && !profileModal.open.value,
  });

  const gamepad = useGamepadControls({
    onIntent: (intent) => {
      if (intent.type === "steer" && !arbiter.allowsGazeSteer(now())) return;
      arbiter.noteKeyboard(intent, now());
      handleIntent(intent);
    },
    enabled: () => phase.value === "playing" && !profileModal.open.value,
  });

  // The profile modal over the game: let go of what is held, so nothing keeps boosting or shooting behind it, and take the keys back after.
  watch(profileModal.open, (open) => {
    if (phase.value !== "playing") return;
    if (open) {
      if (boosting) handlers.boost({ type: "boost", active: false });
      stopAutoFire();
      keyboard.detach();
    } else keyboard.attach();
  });

  watch(
    game.death,
    (death) => {
      if (!death || phase.value !== "playing") return;
      if (boosting) handlers.boost({ type: "boost", active: false });
      stopAutoFire();
      phase.value = "dead";
    },
    { flush: "sync" }
  );

  watch(
    game.roomClosed,
    (closed) => {
      if (!closed || phase.value !== "playing") return;
      if (boosting) handlers.boost({ type: "boost", active: false });
      keyboard.detach();
      gamepad.detach();
      stopAutoFire();
      phase.value = "error";
      error.value = "The room was closed by an administrator";
    },
    { flush: "sync" }
  );

  /** Lets go of every control: nothing stays held while the page is not playing. */
  function releaseControls() {
    if (boosting) handlers.boost({ type: "boost", active: false });
    stopAutoFire();
    keyboard.detach();
    gamepad.detach();
  }

  function startPlaying() {
    phase.value = "playing";
    keyboard.attach();
    gamepad.attach();
    if (autoAbilities()) game.setAutoAbilities(true);
  }

  // The snake stepped away and left the world: the page stops playing and says whether the life is waiting.
  if (game.steppedAway)
    watch(game.steppedAway, (left) => {
      if (!left || phase.value !== "playing") return;
      releaseControls();
      away.value = left;
      phase.value = "away";
    }, { flush: "sync" });

  /**
   * Asks to step away (docs/GAME_DESIGN.md, 5d): the snake stays in the world for the countdown, then leaves with its life kept. Controls keep working
   * meanwhile: shooting or boosting does not call it off, and the snake can be hit all along, so it is never a free dodge.
   */
  async function stepAway(): Promise<StepAwayAnswer> {
    refusal.value = null;
    if (phase.value !== "playing" || !game.stepAway) return { started: false, reason: "notPlaying", seconds: 0 };
    const answer = await game.stepAway();
    refusal.value = answer.started ? null : (answer.reason ?? "notPlaying");
    return answer;
  }

  function cancelStepAway() {
    if (phase.value === "playing") game.cancelStepAway?.();
  }

  // The server is restarting: wait, and get back in by itself; the life comes back if it was kept.
  if (game.restarting)
    watch(game.restarting, (told) => {
      if (told) void rejoin({ expected: told.kept, afterRestart: true });
    });
  // The link came back but the snake is gone (it went into keeping): join afresh, which gives it back.
  if (game.notInRoom)
    watch(game.notInRoom, (gone) => {
      if (gone) void rejoin({ expected: true, afterRestart: false });
    });
  // The link is lost for good (the automatic reconnect gave up, or the server closed it).
  if (game.status)
    watch(game.status, (status) => {
      if (status === "error" || status === "closed") void rejoin({ expected: true, afterRestart: game.restarting?.value != null });
    });

  /**
   * Gets back into a game after a lost link or a restart (docs/GAME_DESIGN.md, 5c): the same room first (the life of an open room comes back into any open
   * room, a private room's only into that room), waiting longer between tries, and after a few minutes it stops and offers a button. Never a loop without end.
   */
  async function rejoin({ expected, afterRestart }: { expected: boolean; afterRestart: boolean }) {
    if (rejoining || phase.value !== "playing" || stopped) return;
    rejoining = true;
    releaseControls();
    phase.value = "rejoining";
    const startedAt = now();
    let target: JoinTarget | undefined = lastAssignment?.roomId ?? lastTarget;
    try {
      for (let attempt = 0; ; attempt++) {
        await wait(rejoinDelayMs(attempt, afterRestart));
        if (stopped) return;
        try {
          const assignment = await joiner.join(lastNickname, target);
          if (stopped) return;
          await game.connect(assignment);
          if (stopped) return;
          lastAssignment = assignment;
          notice.value = resumeNoticeOf(game.resumed?.value ?? null, expected);
          startPlaying();
          return;
        } catch (failure) {
          // The room is gone: an open room's life may come back in any open room; a private room's cannot.
          if (/does not exist/i.test(messageOf(failure)) && target !== lastTarget) target = lastTarget;
          else if (/does not exist/i.test(messageOf(failure))) return giveUp(messageOf(failure));
          if (!shouldKeepTrying(now() - startedAt)) return giveUp(null);
        }
      }
    } finally {
      rejoining = false;
    }
  }

  function giveUp(message: string | null) {
    phase.value = "error";
    error.value = message ?? "Could not get back into a game. Try again.";
  }

  const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : String(failure));

  async function start(nickname: string, target?: JoinTarget) {
    stopped = false;
    boosting = false;
    error.value = null;
    notice.value = null;
    refusal.value = null;
    away.value = null;
    phase.value = "joining";
    keyboard.detach();
    gamepad.detach();
    lastNickname = nickname.trim();
    lastTarget = target;
    lastAssignment = null;
    try {
      const assignment = await joiner.join(nickname.trim(), target);
      if (stopped) return;
      await game.connect(assignment);
      if (stopped) return;
      lastAssignment = assignment;
      notice.value = resumeNoticeOf(game.resumed?.value ?? null, false);
      startPlaying();
    } catch (failure) {
      if (stopped) return;
      phase.value = "error";
      error.value = failure instanceof Error ? failure.message : String(failure);
    }
  }

  async function stop() {
    stopped = true;
    keyboard.detach();
    gamepad.detach();
    stopAutoFire();
    phase.value = "idle";
    await joiner.cancel();
    await game.leave();
  }

  /** Tells the server whether to use the ready cooldown perks by itself. Only while playing; a new life asks again when it starts. */
  function setAutoAbilities(active: boolean) {
    if (phase.value === "playing") game.setAutoAbilities(active);
  }

  /** False while a recent keyboard turn should hold pointer and gaze steering back. */
  const allowsGazeSteer = (at: number) => arbiter.allowsGazeSteer(at);

  return { phase, error, notice, refusal, away, start, stop, stepAway, cancelStepAway, handleIntent, allowsGazeSteer, setAutoAbilities };
}
