import { computed, getCurrentScope, nextTick, onScopeDispose, shallowRef } from "vue";
import { parseUnlockedIds } from "@/game/achievements";
import { parseCoinsEarned, type CoinsEarned } from "@/game/coins";
import { parseXpEarned, type XpEarned } from "@/game/progress";
import { parseDamage } from "@/game/damage";
import { beginLook, endLook, noLooks, parseEventBegin, parseEventEnd, type EventLooks } from "@/game/customEvents";
import { recentDamage } from "@/render/damageNumbers";
import { markArrival } from "@/render/perfTiming";
import { applyFoodChanges, parseFoods, parseLeaderboard, parseRoomSize, parseSnapshot, type SnakesHeard } from "@/game/snapshot";
import { SwarmKeeper } from "@/game/swarm";
import { parseLifeResumed, parseServerRestarting, parseStepAwayAnswer, type ResumedLife, type StepAwayAnswer } from "@/game/lifeKeeping";
import { angleDistance } from "@/input/angles";
import { createHubClient, type HubClient, type HubClientFactory } from "@/services/hub";
import type {
  ControlDirection,
  GameConnectionStatus,
  FloatingDamage,
  FoodSnapshot,
  GameSnapshot,
  JoinAssignment,
  LeaderboardEntry,
  MinimapGrid,
  RoomSnapshot,
} from "@/types/game";

export interface UseGameConnectionOptions {
  createClient?: HubClientFactory;
  /** How often the round trip to the server is timed. Zero (the default) does not measure it. */
  pingIntervalMs?: number;
  /** Clock in milliseconds. Defaults to `performance.now`. */
  now?: () => number;
  /** The key of this device (docs/GAME_DESIGN.md, 5c): sent with every join so the server can give the snake back. None: nothing is sent. */
  keepKey?: () => string | null;
}

/** A new measurement counts this much against the earlier ones, so one slow answer does not make the number jump. */
const PING_SMOOTHING = 0.3;

type Handler = (...args: any[]) => void;

/** The view is told in steps of this many world units. */
const VIEW_STEP = 100;
/** At most about thirty steering updates per second, and none for changes under two degrees. */
const STEER_MIN_INTERVAL_MS = 33;
const STEER_MIN_DELTA_RADIANS = (2 * Math.PI) / 180;

const messageOf = (failure: unknown) => (failure instanceof Error ? failure.message : String(failure));

/**
 * One game hub session: joins a room, exposes the latest server state as `shallowRef`s
 * (replaced on every update, never deeply proxied) and sends player controls.
 */
/** Tells the frame meter (see GameStage, `?perf`) how long a message took, if it is there. */
function reportMessageCost(arrivedMs: number, parsedMs: number, reactedMs: number) {
  if (typeof window === "undefined") return;
  const now = performance.now();
  const meter = (window as unknown as { __snakePerf?: { message(at: number, ms: number): void; messageParts(at: number, parse: number, sync: number): void } }).__snakePerf;
  meter?.message(now, now - arrivedMs);
  meter?.messageParts(now, parsedMs - arrivedMs, reactedMs - parsedMs);
}

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null;

export function useGameConnection(options: UseGameConnectionOptions = {}) {
  const createClient: HubClientFactory = options.createClient ?? createHubClient;
  const pingIntervalMs = options.pingIntervalMs ?? 0;
  const now = options.now ?? (() => performance.now());
  const keepKey = options.keepKey ?? (() => null);

  const status = shallowRef<GameConnectionStatus>("idle");
  const error = shallowRef<string | null>(null);
  const snapshot = shallowRef<GameSnapshot | null>(null);
  const room = shallowRef<RoomSnapshot | null>(null);
  const leaderboard = shallowRef<LeaderboardEntry[]>([]);
  const score = shallowRef(0);
  const death = shallowRef<{ score: number } | null>(null);
  /** An administrator closed the room this session was playing in. */
  const roomClosed = shallowRef(false);
  const connectionId = shallowRef<string | null>(null);
  /** Round trip to the game server in milliseconds, smoothed; null until measured. */
  const ping = shallowRef<number | null>(null);
  /** The foods the server last told of; the snapshots of play come without them. */
  let foods: FoodSnapshot[] = [];
  /** What the server last said of each snake in what seldom changes; the snapshots in between come without it. */
  const snakesHeard: SnakesHeard = new Map();
  /** The enemies of a survival room, kept between the snapshots that tell of half of them each. */
  const swarmKept = new SwarmKeeper();
  /** The heads of the snakes of the room for the minimap, as the last snapshot that had them told, and when it arrived: about every fifteenth one has them. */
  const crowd = shallowRef<{ grid: MinimapGrid; at: number } | null>(null);
  let pingTimer: ReturnType<typeof setInterval> | null = null;
  /** Damage numbers still on their way up the screen, oldest first. */
  const damage = shallowRef<FloatingDamage[]>([]);
  /** Achievements the server unlocked for this player, one entry per event; a view shows a toast for each and does not need to clear them. */
  const unlocked = shallowRef<Array<{ seq: number; ids: string[] }>>([]);
  let unlockedSeq = 0;
  /** The coins the life that just ended gave the account (docs/COSMETICS.md); null until the server says, and for a guest. */
  const coins = shallowRef<CoinsEarned | null>(null);
  /** The experience the life that just ended gave the account (docs/PROGRESSION.md); null until the server says, and for a guest. */
  const xp = shallowRef<XpEarned | null>(null);
  /** How each custom event going on looks, told once by `EventBegin` and forgotten at `EventEnd` (docs/CUSTOM_EVENTS.md). */
  const eventLooks = shallowRef<EventLooks>(noLooks());
  /** The server said it is going away, and whether the life was kept (docs/GAME_DESIGN.md, 5c). */
  const restarting = shallowRef<{ kept: boolean } | null>(null);
  /** The kept life came back into this session's snake. */
  const resumed = shallowRef<ResumedLife | null>(null);
  /** The server has no snake to give back to this page after its link came back: join afresh. */
  const notInRoom = shallowRef(false);
  /** Milliseconds until the own snake steps away, from the last snapshot; null while it is not stepping away (docs/GAME_DESIGN.md, 5d). */
  const stepAwayLeft = shallowRef<number | null>(null);
  /** The own snake stepped away and left the world; `kept` says whether its life is waiting. */
  const steppedAway = shallowRef<{ kept: boolean } | null>(null);

  let client: HubClient | null = null;
  let session: JoinAssignment | null = null;
  let handlers: Record<string, Handler> = {};
  let lastDirection: ControlDirection | null = null;
  let lastBoost = false;
  let lastAutoAbilities = false;
  let lastSteer: number | null = null;
  let lastSteerAt = Number.NEGATIVE_INFINITY;
  let pendingSteer: number | null = null;
  let steerTimer: ReturnType<typeof setTimeout> | null = null;
  /** How much of the world the screen shows, and what the server was last told of it. */
  let wantedView: { width: number; height: number } | null = null;
  let toldView: string | null = null;

  const self = computed(
    () => snapshot.value?.snakes.find((snake) => snake.connectionId === connectionId.value) ?? null
  );

  function buildHandlers(): Record<string, Handler> {
    // The server also sends these, but the snapshot carries the same information. Listening keeps SignalR from warning.
    const ignored = () => undefined;
    return {
      PlayerJoined: ignored,
      PlayerLefted: ignored,
      ConnectedPlayersUpdated: ignored,
      FoodGenerated: ignored,
      FoodsUpdated: (raw: unknown) => {
        // Either every food, or what changed since the last message (the server sends changes because `SetView` asks for them).
        if (!isRecord(raw)) return;
        foods = "foods" in raw ? parseFoods(raw.foods) : applyFoodChanges(foods, raw);
      },
      Snapshot: (raw: unknown) => {
        const arrived = performance.now();
        markArrival(arrived);
        // The countdown of a step away is only ever in the player's own snapshot (docs/GAME_DESIGN.md, 5d).
        stepAwayLeft.value = isRecord(raw) && typeof raw.aw === "number" && raw.aw >= 0 ? raw.aw : null;
        const next = parseSnapshot(raw, snakesHeard, swarmKept);
        const parsed = performance.now();
        if (!next) return;
        // The foods seldom change, so the server tells of them when they do instead of with every snapshot.
        if (isRecord(raw) && "foods" in raw) foods = next.foods;
        else next.foods = foods;
        snapshot.value = next;
        room.value = next.room;
        if (next.minimap) crowd.value = { grid: next.minimap, at: now() };
        const reacted = performance.now();
        // After the page has been updated for it: what a message costs the phone, with the components that show it.
        void nextTick().then(() => reportMessageCost(arrived, parsed, reacted));
      },
      RoomDetailsUpdated: (raw: unknown) => {
        const size = parseRoomSize(raw);
        if (size) room.value = { guid: room.value?.guid ?? null, ...size };
      },
      ScoreUpdated: (raw: unknown) => {
        leaderboard.value = parseLeaderboard(raw);
      },
      PlayerScoreUpdated: (value: unknown) => {
        if (typeof value === "number") score.value = value;
      },
      RoomClosed: () => {
        roomClosed.value = true;
      },
      DamageDealt: (raw: unknown) => {
        const event = parseDamage(raw);
        if (event) {
          const now = performance.now();
          damage.value = [...recentDamage(damage.value, now), { ...event, bornMs: now }];
        }
      },
      AchievementsUnlocked: (raw: unknown) => {
        const ids = parseUnlockedIds(raw);
        if (ids.length > 0) unlocked.value = [...unlocked.value, { seq: ++unlockedSeq, ids }];
      },
      CoinsEarned: (raw: unknown) => {
        const earned = parseCoinsEarned(raw);
        if (earned) coins.value = earned;
      },
      XpEarned: (raw: unknown) => {
        const earned = parseXpEarned(raw);
        if (earned) xp.value = earned;
      },
      EventBegin: (raw: unknown) => {
        const look = parseEventBegin(raw);
        if (look) eventLooks.value = beginLook(eventLooks.value, look);
      },
      EventEnd: (raw: unknown) => {
        const id = parseEventEnd(raw);
        if (id !== null) eventLooks.value = endLook(eventLooks.value, id);
      },
      ServerRestarting: (raw: unknown) => {
        restarting.value = parseServerRestarting(raw);
      },
      LifeResumed: (raw: unknown) => {
        resumed.value = parseLifeResumed(raw);
      },
      SteppedAway: (raw: unknown) => {
        steppedAway.value = { kept: isRecord(raw) && raw.kept === true };
        stepAwayLeft.value = null;
      },
      NotInRoom: () => {
        notInRoom.value = true;
      },
      PlayerDied: (raw: { score?: number } | null) => {
        death.value = { score: typeof raw?.score === "number" ? raw.score : score.value };
      },
    };
  }

  function resetState() {
    snapshot.value = null;
    foods = [];
    snakesHeard.clear();
    swarmKept.clear();
    crowd.value = null;
    room.value = null;
    leaderboard.value = [];
    score.value = 0;
    death.value = null;
    roomClosed.value = false;
    damage.value = [];
    unlocked.value = [];
    coins.value = null;
    xp.value = null;
    eventLooks.value = noLooks();
    restarting.value = null;
    resumed.value = null;
    notInRoom.value = false;
    stepAwayLeft.value = null;
    steppedAway.value = null;
    ping.value = null;
    error.value = null;
    connectionId.value = null;
    toldView = null;
    lastDirection = null;
    lastBoost = false;
    lastAutoAbilities = false;
    cancelPendingSteer();
    lastSteer = null;
    lastSteerAt = Number.NEGATIVE_INFINITY;
  }

  function cancelPendingSteer() {
    if (steerTimer !== null) clearTimeout(steerTimer);
    steerTimer = null;
    pendingSteer = null;
  }

  async function detach() {
    cancelPendingSteer();
    stopPing();
    const previous = client;
    if (!previous) return;
    client = null;
    Object.entries(handlers).forEach(([event, handler]) => previous.off(event, handler));
    handlers = {};
    await previous.stop().catch(() => undefined);
  }

  function stopPing() {
    if (pingTimer !== null) clearInterval(pingTimer);
    pingTimer = null;
  }

  /** Times an empty call to the server now and every interval, for as long as this client is the current one. */
  function startPing(current: HubClient) {
    stopPing();
    if (pingIntervalMs <= 0) return;
    const measure = async () => {
      if (client !== current || current.state !== "connected") return;
      const started = now();
      try {
        await current.invoke("Ping");
      } catch {
        return;
      }
      if (client !== current) return;
      const sample = now() - started;
      ping.value = ping.value === null ? Math.round(sample) : Math.round(ping.value * (1 - PING_SMOOTHING) + sample * PING_SMOOTHING);
    };
    void measure();
    pingTimer = setInterval(measure, pingIntervalMs);
  }

  function watchLifecycle(current: HubClient) {
    const isCurrent = () => client === current;
    current.onClose((failure) => {
      if (!isCurrent()) return;
      status.value = failure ? "error" : "closed";
      error.value = failure ? failure.message : null;
    });
    current.onReconnecting(() => {
      if (isCurrent()) status.value = "reconnecting";
    });
    current.onReconnected((newConnectionId) => {
      if (!isCurrent()) return;
      const knownPlayerGuid = self.value?.guid;
      connectionId.value = newConnectionId ?? current.connectionId;
      lastDirection = null;
      lastBoost = false;
      lastAutoAbilities = false;
      status.value = "connected";
      send("JoinRoom", joinRequest(knownPlayerGuid));
      // The server keeps the view by connection, and this is a new one.
      toldView = null;
      tellView();
    });
  }

  function joinRequest(playerTrackableId?: string) {
    const key = keepKey();
    return { roomId: session!.roomId, nickname: session!.nickname, playerTrackableId, ...(key ? { keepKey: key } : {}) };
  }

  async function connect(assignment: JoinAssignment) {
    status.value = "connecting";
    await detach();
    resetState();
    session = assignment;

    const current = createClient(assignment.gameServerUrl);
    client = current;
    handlers = buildHandlers();
    Object.entries(handlers).forEach(([event, handler]) => current.on(event, handler));
    watchLifecycle(current);
    try {
      await current.start();
      connectionId.value = current.connectionId;
      await current.invoke("JoinRoom", joinRequest());
      status.value = "connected";
      tellView();
      startPing(current);
    } catch (failure) {
      status.value = "error";
      error.value = messageOf(failure);
      await detach();
      throw failure;
    }
  }

  const canSend = () => client !== null && status.value === "connected" && death.value === null;

  function send(method: string, payload: unknown) {
    client?.invoke(method, payload).catch((failure) => {
      error.value = messageOf(failure);
    });
  }

  function changeDirection(direction: ControlDirection) {
    if (!canSend() || direction === lastDirection) return;
    lastDirection = direction;
    // A keyboard turn moves the server heading, so the last steering angle no longer describes it.
    lastSteer = null;
    cancelPendingSteer();
    send("ChangeDirection", { direction });
  }

  /** Heading in radians (0 is right, positive turns clockwise on screen). Throttled, and tiny changes are dropped. */
  function steer(angle: number) {
    if (!Number.isFinite(angle) || !canSend()) return;
    if (lastSteer !== null && angleDistance(angle, lastSteer) < STEER_MIN_DELTA_RADIANS) {
      pendingSteer = null;
      return;
    }
    const wait = lastSteerAt + STEER_MIN_INTERVAL_MS - Date.now();
    if (wait <= 0) {
      sendSteer(angle);
      return;
    }
    pendingSteer = angle;
    steerTimer ??= setTimeout(flushSteer, wait);
  }

  function sendSteer(angle: number) {
    lastSteer = angle;
    lastSteerAt = Date.now();
    pendingSteer = null;
    send("Steer", { angle });
  }

  function flushSteer() {
    steerTimer = null;
    const angle = pendingSteer;
    pendingSteer = null;
    if (angle !== null) steer(angle);
  }

  function shoot() {
    if (canSend()) send("Shoot", {});
  }

  /**
   * Tells the server how much of the world the screen shows (world units), so it sends the snakes, shots and foods of that part and
   * not of the whole room. Rounded up to a coarse step: a fruit that widens the view a little is not worth a message.
   */
  function setView(width: number, height: number) {
    if (!(width > 0) || !(height > 0)) return;
    const step = (value: number) => Math.ceil(value / VIEW_STEP) * VIEW_STEP;
    wantedView = { width: step(width), height: step(height) };
    tellView();
  }

  function tellView() {
    if (!wantedView || client === null || status.value !== "connected") return;
    const key = `${wantedView.width}x${wantedView.height}`;
    if (key === toldView) return;
    toldView = key;
    send("SetView", { ...wantedView, foodChanges: true, snakeChanges: true });
  }

  function boost(active: boolean) {
    if (!canSend() || active === lastBoost) return;
    lastBoost = active;
    send("Boost", { active });
  }

  /** Uses the cooldown perks that are ready. */
  function useAbility() {
    if (canSend()) send("UseAbility", {});
  }

  /** Asks the server to use the ready cooldown perks by itself when they would help (for controls with no key for them). */
  function setAutoAbilities(active: boolean) {
    if (!canSend() || active === lastAutoAbilities) return;
    lastAutoAbilities = active;
    send("SetAutoAbilities", { active });
  }

  /** Asks to step away (docs/GAME_DESIGN.md, 5d). Answers whether the countdown runs, or why not. */
  async function stepAway(): Promise<StepAwayAnswer> {
    if (!canSend()) return { started: false, reason: "notPlaying", seconds: 0 };
    try {
      return parseStepAwayAnswer(await client!.invoke<unknown>("StepAway"));
    } catch (failure) {
      error.value = messageOf(failure);
      return { started: false, reason: "notPlaying", seconds: 0 };
    }
  }

  /** Calls a step away off: the snake plays on. */
  function cancelStepAway() {
    if (canSend()) client!.invoke("CancelStepAway").catch((failure) => (error.value = messageOf(failure)));
  }

  async function leave() {
    if (!client) return;
    await client.invoke("LeaveRoom", {}).catch(() => undefined);
    await detach();
    status.value = "closed";
  }

  async function dispose() {
    await detach();
  }

  if (getCurrentScope()) onScopeDispose(() => void dispose());

  return {
    status,
    error,
    snapshot,
    room,
    leaderboard,
    score,
    death,
    damage,
    unlocked,
    coins,
    xp,
    eventLooks,
    restarting,
    resumed,
    notInRoom,
    stepAwayLeft,
    steppedAway,
    stepAway,
    cancelStepAway,
    crowd,
    ping,
    roomClosed,
    connectionId,
    self,
    connect,
    changeDirection,
    steer,
    setView,
    shoot,
    boost,
    useAbility,
    setAutoAbilities,
    leave,
    dispose,
  };
}
