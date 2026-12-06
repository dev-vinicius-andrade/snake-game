<script setup lang="ts">
import { useScrollLock } from "@vueuse/core";
import { computed, onBeforeUnmount, onBeforeUpdate, onMounted, onUpdated, ref, shallowRef, watch } from "vue";
import { hudPlace, mapSizeLabel, samePlace, type HudPlace } from "@/game/hudPlace";
import { lifeBar, lifePeak } from "@/game/lifeBar";
import { enemyCountOf } from "@/game/survivalDev";
import { getText } from "@/helpers";
import { useRoute, useRouter } from "vue-router";
import InviteBadge from "@/components/rooms/InviteBadge.vue";
import type { JoinTarget } from "@/composables/useManagerJoin";
import AchievementToast from "@/components/game/AchievementToast.vue";
import PowerUpToast from "@/components/game/PowerUpToast.vue";
import { usePowerUpCue } from "@/composables/usePowerUpCue";
import GameStage from "@/components/game/GameStage.vue";
import TouchControls from "@/components/game/TouchControls.vue";
import PerkList from "@/components/game/PerkList.vue";
import BottomDock from "@/components/game/BottomDock.vue";
import LifeBar from "@/components/game/LifeBar.vue";
import { tallyKey } from "@/game/lifeTally";
import BossHint from "@/components/game/BossHint.vue";
import ZoneHint from "@/components/game/ZoneHint.vue";
import BountyHint from "@/components/game/BountyHint.vue";
import MazeHint from "@/components/game/MazeHint.vue";
import VaultHint from "@/components/game/VaultHint.vue";
import TimedEventHint from "@/components/game/TimedEventHint.vue";
import StrikeHint from "@/components/game/StrikeHint.vue";
import PrizeHint from "@/components/game/PrizeHint.vue";
import EventHint from "@/components/game/EventHint.vue";
import MiniMap from "@/components/game/MiniMap.vue";
import { freshGrid, type MinimapInput } from "@/game/minimap";
import { useMinimapSwitch } from "@/composables/useMinimapSwitch";
import { eventBanners } from "@/game/customEvents";
import { useLocale } from "@/composables/useLocale";
import { readStoredAccountToken, tokenRejected, useAccount } from "@/composables/useAccount";
import { useAchievementToasts } from "@/composables/useAchievementToasts";
import { useEyeControl } from "@/composables/useEyeControl";
import { useGameConnection } from "@/composables/useGameConnection";
import { usePerkCatalog } from "@/composables/usePerkCatalog";
import { useStableValue } from "@/composables/useStableValue";
import { cooldownKey, perksKey } from "@/game/perkList";
import { powerUpsKey } from "@/game/powerUps";
import { useGazeControls } from "@/composables/useGazeControls";
import FaceFallbackNotice from "@/components/controls/FaceFallbackNotice.vue";
import { cameraOf, faceModeOf, useControlPreferences } from "@/composables/useControlPreferences";
import { gameStartPlan } from "@/input/steeringWays";
import { useGameSounds } from "@/composables/useGameSounds";
import { useGameMusic } from "@/composables/useGameMusic";
import { useManagerJoin } from "@/composables/useManagerJoin";
import { useSnakeSession } from "@/composables/useSnakeSession";
import { HEAD_CALIBRATION_KEY, createCalibrationStorage } from "@/input/gaze/calibrationStorage";
import { createMediaPipeGazeSource } from "@/input/gaze/mediapipeGazeSource";
import { createPointerSource } from "@/input/gaze/pointerSource";
import { targetOnScreen } from "@/render/camera";
import { strikeWarning } from "@/render/strikes";
import { bossCompass } from "@/render/boss";
import { zoneWarning } from "@/render/zone";
import { bountyWarning } from "@/render/bounty";
import { mazeWarning } from "@/render/maze";
import { vaultCompass } from "@/render/vault";
import { timedEvents } from "@/render/timedEvents";
import { prizeCompass } from "@/render/prizeCompass";
import { DEFAULT_HEAD_SIZE } from "@/render/pixelRenderer";
import { usePerfReporting } from "@/composables/usePerfReporting";
import { currentPerfMode } from "@/render/perfMode";
import { perfSwitches, presetPerfSwitches } from "@/render/perfSwitches";
import { sinceArrival } from "@/render/perfTiming";
import { usePlayerStore } from "@/store/usePlayerStore";
import { hasAccountToken } from "@/composables/useAccount";
import { useCosmetics } from "@/composables/useCosmetics";
import { useWallet } from "@/composables/useWallet";
import { floorOf } from "@/render/cosmetics";
import { readKeepKey } from "@/game/lifeKeeping";
import ResumeNotice from "@/components/game/ResumeNotice.vue";
import StepAwayControl from "@/components/game/StepAwayControl.vue";
import LoadingOverlay from "@/components/game/LoadingOverlay.vue";
import { isStepAwayKey } from "@/game/lifeKeeping";

const router = useRouter();
const route = useRoute();
const playerStore = usePlayerStore();
/** How the player prefers to play, kept on the device and on the account (docs/ACCOUNTS.md); the game starts that way. */
const preferences = useControlPreferences();
/** The key of this device that owns a guest's kept life and takes the snake back after a lost link (docs/GAME_DESIGN.md, 5c). */
const keepKey = readKeepKey();
const game = useGameConnection({ pingIntervalMs: 2000, keepKey: () => keepKey });
/** Own snake, read from the latest snapshot; the session asks whether the auto fire perk is on. */
const ownAutoFire = () => !!game.snapshot.value?.snakes.find((snake) => snake.guid === game.self.value?.guid)?.autoFire;
const session = useSnakeSession({ joiner: useManagerJoin(), game, autoFire: ownAutoFire, autoAbilities: () => eye.phase.value === "active" });

const toasts = useAchievementToasts({ events: game.unlocked });
/** What snakes wear is looked up in the shop; the floor is the background the player wears, on its own screen only (docs/COSMETICS.md). */
const shop = useCosmetics();
const wallet = useWallet();
const floor = computed(() => (shop.cosmetics.value.length > 0 ? floorOf(shop.lookup(wallet.wallet.value?.equipped.background, "background")) : {}));
onMounted(() => {
  void shop.load();
  void wallet.load();
});
const sounds = useGameSounds({ snapshot: game.snapshot, damage: game.damage, death: game.death, selfGuid: () => game.self.value?.guid, eventLooks: game.eventLooks, initial: preferences.preferences.value.sound, onChange: (sound) => preferences.update({ sound }) });
/** The sounds and the music this player wears, and the music's own volume (docs/SOUND.md): heard here, never sent anywhere. */
const music = useGameMusic({
  engine: sounds.engine,
  shop,
  wallet,
  playing: () => !!game.snapshot.value?.snakes.some((snake) => snake.guid === game.self.value?.guid && snake.isAlive),
});
const perkCatalog = usePerkCatalog();
const stage = ref<InstanceType<typeof GameStage> | null>(null);
const ownSnake = computed(() => game.snapshot.value?.snakes.find((snake) => snake.guid === game.self.value?.guid) ?? null);
/** What PerkList shows changes seldom, so it is handed the same arrays until it does and is not rebuilt with every snapshot. */
const ownPerks = useStableValue(() => ownSnake.value?.perks ?? [], (perks) => perksKey(perks, undefined));
const ownTiers = useStableValue(() => ownSnake.value?.perkTiers, (tiers) => (tiers ?? []).join(","));
const ownAbilities = useStableValue(() => ownSnake.value?.abilities, cooldownKey);
const ownPowerUps = useStableValue(() => ownSnake.value?.powerUps, powerUpsKey);
/** A short cue, under the ranking, when the own snake gets a power-up: the small icon by the perks alone is easy to miss. */
const powerUpCue = usePowerUpCue(computed(() => ownSnake.value?.powerUps));
/**
 * Where the own snake is, for the HUD. Read four times a second and told only when a number changed: the head moves with every
 * snapshot, and the HUD has no need to be drawn again thirty times a second for it.
 */
const place = shallowRef<HudPlace | null>(null);
/** How many enemies of the swarm are near, in a survival room; null in any other. */
const enemyCount = computed(() => enemyCountOf(game.snapshot.value));
const placeTimer = window.setInterval(() => {
  const next = hudPlace(ownSnake.value?.head);
  if (!samePlace(place.value, next)) place.value = next;
}, 250);
onBeforeUnmount(() => window.clearInterval(placeTimer));
const mapSize = computed(() => mapSizeLabel(game.room.value));
/** The life bar of the HUD: the mass of now against the most this life has had. A new life starts the count again. */
const lifeBest = ref(0);
watch(() => game.score.value, (mass) => (lifeBest.value = lifePeak(lifeBest.value, mass)));
watch(() => game.death.value, (death) => death && (lifeBest.value = 0));
// Whether there is a snake is read by itself: the snake changes with every snapshot, the bar only when the mass does.
const alive = computed(() => ownSnake.value !== null);
const life = computed(() => (alive.value ? lifeBar(game.score.value, lifeBest.value) : null));
/** What the own life has done (the server says it in `me`); handed on only when a number changed, not with every snapshot. */
const tally = useStableValue(() => game.snapshot.value?.me ?? null, tallyKey);
const compass = computed(() => (game.snapshot.value ? prizeCompass(game.snapshot.value, game.self.value?.guid) : null));
const boss = computed(() => (game.snapshot.value ? bossCompass(game.snapshot.value, game.self.value?.guid) : null));
const zone = computed(() => (game.snapshot.value ? zoneWarning(game.snapshot.value, game.self.value?.guid) : null));
const strikes = computed(() => (game.snapshot.value ? strikeWarning(game.snapshot.value, game.self.value?.guid) : null));
const bounty = computed(() => (game.snapshot.value ? bountyWarning(game.snapshot.value, game.self.value?.guid) : null));
const maze = computed(() => (game.snapshot.value ? mazeWarning(game.snapshot.value, game.self.value?.guid) : null));
const vault = computed(() => (game.snapshot.value ? vaultCompass(game.snapshot.value, game.self.value?.guid) : null));
const timed = computed(() => (game.snapshot.value ? timedEvents(game.snapshot.value) : []));
const { locale } = useLocale();
/** The banners of the custom events going on whose look arrived (docs/CUSTOM_EVENTS.md). */
const customEvents = computed(() =>
  game.snapshot.value ? eventBanners(game.snapshot.value, game.eventLooks.value, game.self.value?.guid, locale.value, getText({ key: "customEvent.event" })) : []
);
const eyeCalibration = createCalibrationStorage();
const headCalibration = createCalibrationStorage(undefined, HEAD_CALIBRATION_KEY);
/** What the preferences ask for at the start: mouse aim on, or face control (when this device can and has a calibration), else the keyboard. */
const startPlan = gameStartPlan(preferences.preferences.value, {
  calibrated: { head: headCalibration.load() !== null, eyes: eyeCalibration.load() !== null },
  cameraSupported: typeof navigator !== "undefined" && !!navigator.mediaDevices?.getUserMedia,
});
const mouseAim = ref(startPlan.mouseAim);
/** Why the face control the player prefers did not start, told once; null when nothing is to be told. */
const faceNotice = ref<"noCameraApi" | "notCalibrated" | "refused" | null>(startPlan.fallback);
/** Controls, mouse aim and face control settings: out of the way until asked for. */
const showDetails = computed({
  get: () => preferences.preferences.value.hud.details,
  set: (open: boolean) => preferences.update({ hud: { details: open } }),
});
/** The minimap: shown or not (storage key `snake.minimap`), and the M key. */
const minimap = useMinimapSwitch(
  computed({
    get: () => preferences.preferences.value.hud.minimap,
    set: (shown: boolean) => preferences.update({ hud: { minimap: shown } }),
  })
);
/** What the minimap is drawn from, read by it four times a second: nothing here follows the snapshots for it. */
const readMinimap = (): MinimapInput | null => {
  const snapshot = game.snapshot.value;
  if (!snapshot) return null;
  const camera = stage.value?.getCamera();
  return {
    snapshot,
    crowd: freshGrid(game.crowd.value, performance.now()),
    selfGuid: game.self.value?.guid,
    screen: camera ? { origin: camera.origin, size: camera.size } : null,
    looks: game.eventLooks.value,
  };
};

/**
 * The camera follows the own snake, so what the aim sources see as "the room" is the part of the world on screen,
 * and the head is measured from the top-left of that part. Steering only depends on the difference between the two.
 */
const visibleRoom = () => stage.value?.getCamera()?.size ?? null;
const headOnScreen = () => {
  const camera = stage.value?.getCamera();
  if (!camera || !game.self.value) return null;
  // The screen shows the world slightly in the past and the camera follows a little behind: measure from what is on screen.
  const head = targetOnScreen(camera);
  return { x: head.x - DEFAULT_HEAD_SIZE / 2, y: head.y - DEFAULT_HEAD_SIZE / 2 };
};
const aim = useGazeControls({
  source: createPointerSource({ target: window, getRect: () => stage.value?.getRect() ?? null }),
  getHead: headOnScreen,
  getRoom: visibleRoom,
  onIntent: session.handleIntent,
  canSteer: session.allowsGazeSteer,
  enabled: () => mouseAim.value && session.phase.value === "playing",
});

const faceMode = faceModeOf(preferences);
const eye = useEyeControl({
  source: createMediaPipeGazeSource(),
  storage: eyeCalibration,
  headStorage: headCalibration,
  modeStorage: faceMode,
  mode: faceMode.load() ?? "head",
  cameraStorage: cameraOf(preferences),
  getRoom: visibleRoom,
  getHead: headOnScreen,
  onIntent: session.handleIntent,
  canSteer: session.allowsGazeSteer,
});

// Eye and face control have no spare gesture for cooldown perks: while they steer, the server uses them by itself when they would help.
watch(
  () => eye.phase.value === "active",
  (active) => session.setAutoAbilities(active)
);

/** Mouse aim and eye control both steer, so only one of them can be on. What the player picks in the game is remembered as the preference. */
function toggleMouseAim() {
  mouseAim.value = !mouseAim.value;
  if (mouseAim.value) eye.disable();
  preferences.setSteering(mouseAim.value ? "mouse" : "keyboard");
}

function enableEyeControl() {
  mouseAim.value = false;
  faceNotice.value = null;
  return eye.enable();
}

/** The player turned face control off: the preference goes back to the keyboard. */
function disableEyeControl() {
  eye.disable();
  const steering = preferences.preferences.value.steering;
  if (steering === "head" || steering === "eyes") preferences.setSteering("keyboard");
}

// Face control running (or being calibrated) is the way the player now plays: remember it.
watch(
  () => eye.phase.value,
  (phase) => (phase === "active" || phase === "calibrating") && preferences.setSteering(eye.mode.value)
);

/**
 * Starts the way the preferences ask for. The camera is asked for once; a refusal or a missing camera leaves the keyboard (and controller, touch) playing,
 * and the panel and the notice say so. The preference itself is left as it is.
 */
async function startPreferredWay() {
  if (!startPlan.face) return;
  await eye.enable();
  if (eye.phase.value === "error") faceNotice.value = "refused";
}

const accounts = useAccount();
/** A signed-in player joins under the display name (the manager sets it anyway, and never uses the tag); a guest under the nickname. */
const nickname = computed(() => accounts.account.value?.displayName ?? playerStore.data?.nickname?.trim() ?? "");

// The manager refused the token on join: this view is a guest from now on.
watch(tokenRejected, (rejected) => rejected && void accounts.logout());

/** A host or a friend arrives with the room id and the invite code in the address. */
const inviteCode = computed(() => (typeof route.query.code === "string" ? route.query.code : ""));
const joinTarget = computed<JoinTarget | undefined>(() => {
  if (typeof route.query.room === "string" && route.query.room) return route.query.room;
  return inviteCode.value ? { code: inviteCode.value } : undefined;
});

function play() {
  return session.start(nickname.value || "Player", joinTarget.value);
}

async function leave() {
  await session.stop();
  await router.replace({ name: "home" });
}

// The game fills the screen: the page behind it must not scroll.
const scrollLock = useScrollLock(document.body);

onMounted(() => {
  scrollLock.value = true;
  void perkCatalog.load();
  void aim.start();
  void preferences.sync();
  void startPreferredWay();
  return start();
});

async function start() {
  // Find out who the stored token belongs to; a refused token is forgotten and the player is a guest again.
  if (readStoredAccountToken()) await accounts.loadMe();
  return nickname.value || readStoredAccountToken() ? play() : router.replace({ name: "home" });
}
if (currentPerfMode() !== "off") presetPerfSwitches(window.location.search);
usePerfReporting(() => ({ score: game.score.value, ping: game.ping.value, switches: { ...perfSwitches } }));
// With `?perf`: when, after a snapshot arrived, this view starts and ends its update.
onBeforeUpdate(() => sinceArrival("view update starts"));
onUpdated(() => sinceArrival("view update ends"));
watch(game.snapshot, () => sinceArrival("post flush begins"), { flush: "post" });
/** Used in the template, in the first and the last element, to tell when the render of this view starts and ends. */
function mark(name: string): undefined {
  sinceArrival(name);
  return undefined;
}
/** P asks to step away; P again during the countdown calls it off (docs/GAME_DESIGN.md, 5d). Not while typing. */
function onStepAwayKey(event: KeyboardEvent) {
  if (session.phase.value !== "playing" || !isStepAwayKey(event)) return;
  if (game.stepAwayLeft.value !== null) session.cancelStepAway();
  else void session.stepAway();
}
onMounted(() => window.addEventListener("keydown", onStepAwayKey));
onBeforeUnmount(() => window.removeEventListener("keydown", onStepAwayKey));
onBeforeUnmount(() => {
  scrollLock.value = false;
  void session.stop();
});
</script>

<template>
  <div class="snake-view" :data-perf="mark('render starts')">
    <LoadingOverlay :status="game.status.value" />
    <GameStage
      ref="stage"
      :snapshot="game.snapshot.value"
      :self-guid="game.self.value?.guid"
      :damage="game.damage.value"
      :cosmetics="shop.lookup"
      :floor="floor"
      :event-looks="game.eventLooks.value"
      @view="(size) => game.setView(size.width, size.height)"
    />
    <GameHud
      v-if="perfSwitches.hud"
      :nickname="nickname"
      :score="game.score.value"
      :ping="game.ping.value"
      :tally="tally"
      :place="place"
      :map-size="mapSize"
      :leaderboard="game.leaderboard.value"
      :status="game.status.value"
      :mouse-aim="mouseAim"
      :details="showDetails"
      :muted="sounds.muted.value"
      :volume="sounds.volume.value"
      :minimap="minimap.shown.value"
      :music-muted="music.musicMuted.value"
      :music-volume="music.musicVolume.value"
      @toggle-mouse-aim="toggleMouseAim"
      @toggle-details="showDetails = !showDetails"
      @toggle-sound="sounds.toggleMute"
      @toggle-minimap="minimap.toggle"
      @set-volume="sounds.setVolume"
      @toggle-music="music.toggleMusicMute"
      @set-music-volume="music.setMusicVolume"
      @leave="leave"
    >
      <template #below-player>
        <InviteBadge v-if="inviteCode" :code="inviteCode" />
        <div v-if="enemyCount !== null" class="swarm-count" role="status" data-test="swarm-count">
          {{ getText({ key: "survival.enemies", params: { count: enemyCount } }) }}
        </div>
        <MiniMap v-if="minimap.shown.value && session.phase.value === 'playing'" :read="readMinimap" :label="getText({ key: 'game.minimap.label' })" />
      </template>
      <template #below-ranking>
        <AchievementToast :id="toasts.current.value" />
        <PowerUpToast :gained="powerUpCue.gained.value" />
      </template>
    </GameHud>
    <BottomDock>
      <template #life>
        <LifeBar v-if="life && perfSwitches.hud" :life="life" :mass="game.score.value" />
      </template>
      <PerkList
        v-if="perfSwitches.perks"
        :perks="ownPerks"
        :tiers="ownTiers"
        :catalog="perkCatalog.perks.value"
        :abilities="ownAbilities"
        :power-ups="ownPowerUps"
        :lives="ownSnake?.lives"
      />
    </BottomDock>
    <template v-if="perfSwitches.hints">
      <PrizeHint :compass="compass" />
      <StrikeHint :warning="strikes" />
      <BossHint :compass="boss" />
      <ZoneHint :warning="zone" />
      <BountyHint :warning="bounty" />
      <MazeHint :warning="maze" />
      <VaultHint :compass="vault" />
      <TimedEventHint :events="timed" />
      <EventHint :banners="customEvents" />
    </template>
    <TouchControls v-if="perfSwitches.touch && session.phase.value === 'playing'" :abilities="(ownSnake?.abilities?.length ?? 0) > 0" @intent="session.handleIntent" />
    <EyeControlPanel
      v-if="showDetails || eye.phase.value === 'error'"
      :phase="eye.phase.value"
      :mode="eye.mode.value"
      :tracking="eye.tracking.value"
      :error-kind="eye.errorKind.value"
      :cameras="eye.cameras.value"
      :active-camera-id="eye.activeCamera.value?.id ?? null"
      :virtual-camera-warning="eye.virtualCameraWarning.value"
      @enable="enableEyeControl"
      @disable="disableEyeControl"
      @recalibrate="eye.recalibrate"
      @select-camera="eye.selectCamera"
      @set-mode="eye.setMode"
    />
    <ResumeNotice :notice="session.notice.value" />
    <StepAwayControl
      v-if="perfSwitches.hud && session.phase.value === 'playing'"
      :left="game.stepAwayLeft.value"
      :refusal="session.refusal.value"
      @step-away="session.stepAway"
      @cancel="session.cancelStepAway"
    />
    <FaceFallbackNotice v-if="faceNotice" :reason="faceNotice" @dismiss="faceNotice = null" />
    <CalibrationOverlay
      v-if="eye.phase.value === 'calibrating'"
      :target="eye.calibrationTarget.value"
      :progress="eye.calibrationProgress.value"
      :failed="eye.calibrationFailed.value"
      :mode="eye.mode.value"
      :tracking="eye.tracking.value"
      @cancel="disableEyeControl"
    />
    <SessionOverlay
      :data-perf="mark('render ends')"
      :phase="session.phase.value"
      :score="game.death.value?.score ?? 0"
      :error="session.error.value"
      :coins="game.coins.value"
      :xp="game.xp.value"
      :guest="!hasAccountToken"
      :restarting="game.restarting.value"
      :away="session.away.value"
      :death-report="ownSnake?.deathReport"
      @play-again="play"
      @leave="leave"
    />
  </div>
</template>

<style scoped>
.swarm-count {
  margin-top: 6px;
  font-size: 0.85rem;
  color: #e0457b;
  text-shadow: 1px 1px 0 #000;
}
.snake-view {
  position: fixed;
  inset: 0;
  overflow: hidden;
  background: var(--snake-bg);
}
</style>
