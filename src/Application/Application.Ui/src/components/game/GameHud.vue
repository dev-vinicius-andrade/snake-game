<script setup lang="ts">
import ProfileButton from "@/components/account/ProfileButton.vue";
import PlayerBadge from "@/components/game/PlayerBadge.vue";
import { computed } from "vue";
import { useConfirmClick } from "@/composables/useConfirmClick";
import { rankingRows } from "@/game/ranking";
import { getText } from "@/helpers";
import LifeTally from "@/components/game/LifeTally.vue";
import type { LifeTally as LifeTallyCounts } from "@/game/lifeTally";
import type { GameConnectionStatus, LeaderboardEntry } from "@/types/game";

const props = defineProps<{
  nickname: string;
  score: number;
  /** Round trip to the game server in ms, or null before it is known. */
  ping: number | null;
  /** What the own snake has done in this life (snakes killed, turrets, vaults, prizes, bounties); left out or empty while nothing. */
  tally?: LifeTallyCounts | null;
  /** Where the own snake is, in whole world units; null while it has none. */
  place?: { x: number; y: number } | null;
  /** The size of the map, already written (5760 x 3240); null while it is not known. */
  mapSize?: string | null;
  leaderboard: LeaderboardEntry[];
  status: GameConnectionStatus;
  mouseAim: boolean;
  /** Controls and settings are shown only when asked for, so the screen stays clear. */
  details: boolean;
  /** Sound is off. */
  muted: boolean;
  /** The minimap is shown; the button next to the details button turns it on and off. Left out: shown. */
  minimap?: boolean;
  /** Sound volume, 0 to 1. */
  volume: number;
  /** The music (docs/SOUND.md) is off. Its controls show when the page gives its volume. */
  musicMuted?: boolean;
  /** Music volume, 0 to 1. */
  musicVolume?: number;
}>();

const emit = defineEmits<{
  (event: "toggle-mouse-aim"): void;
  (event: "toggle-details"): void;
  (event: "toggle-sound"): void;
  (event: "toggle-minimap"): void;
  (event: "set-volume", volume: number): void;
  (event: "toggle-music"): void;
  (event: "set-music-volume", volume: number): void;
  (event: "leave"): void;
}>();

/** Leaving ends the snake, so it takes two clicks. */
const leaving = useConfirmClick();

const connectionNotice = computed(() => {
  if (props.status === "reconnecting") return getText({ key: "game.reconnecting" });
  if (props.status === "closed" || props.status === "error") return getText({ key: "game.disconnected" });
  return "";
});

/** Green while it feels instant, amber while it is noticeable, red when it hurts. */
const pingClass = computed(() => {
  if (props.ping === null) return "";
  if (props.ping < 80) return "ping-good";
  return props.ping < 150 ? "ping-fair" : "ping-bad";
});

/** The ranking with the place of each snake and the player's own row marked. */
const ranking = computed(() => rankingRows(props.leaderboard, props.nickname));

const controls = computed(() => [
  getText({ key: "game.controls.move" }),
  getText({ key: "game.controls.shoot" }),
  getText({ key: "game.controls.boost" }),
  getText({ key: "game.controls.ability" }),
]);
</script>

<template>
  <!-- Top left: the player panel, and under it whatever the screen adds (the invite of a private room), so they never overlap. -->
  <div class="hud-left">
    <section class="hud-panel hud-self" data-test="hud-self">
      <ProfileButton variant="icon" class="hud-profile" />
      <div class="hud-name" data-test="hud-name">{{ nickname }}</div>
      <div class="hud-score" data-test="hud-score">
        <span class="hud-label">{{ getText({ key: "game.score" }) }}</span>
        <span class="hud-value">{{ score }}</span>
      </div>
      <LifeTally :tally="tally" />
      <div v-if="ping !== null" class="hud-ping" :class="pingClass" data-test="hud-ping">
        <span class="hud-label">{{ getText({ key: "game.ping" }) }}</span>
        <span class="hud-value">{{ ping }} ms</span>
      </div>
      <div v-if="place" class="hud-place-line" data-test="hud-place">
        <span class="hud-label">{{ getText({ key: "game.position" }) }}</span>
        <span class="hud-value">{{ place.x }}, {{ place.y }}</span>
      </div>
      <div v-if="mapSize" class="hud-place-line" data-test="hud-map">
        <span class="hud-label">{{ getText({ key: "game.mapSize" }) }}</span>
        <span class="hud-value">{{ mapSize }}</span>
      </div>
      <div v-if="connectionNotice" class="hud-notice">{{ connectionNotice }}</div>
    </section>
    <slot name="below-player" />
  </div>

  <!-- Top right: the ranking, and under it whatever the screen adds (an unlocked achievement), so they never overlap. -->
  <div class="hud-right">
    <section class="hud-panel hud-ranking">
      <div class="hud-title">{{ getText({ key: "game.leaderboard" }) }}</div>
      <ol class="hud-list" data-test="hud-ranking">
        <li
          v-for="entry in ranking"
          :key="`${entry.place}:${entry.nickname}`"
          class="hud-row"
          :class="{ 'is-own': entry.own, 'is-apart': entry.apart }"
          :data-own="entry.own || undefined"
          data-test="hud-ranking-row"
        >
          <span class="hud-place">{{ entry.place }}</span>
          <span class="hud-entry"><PlayerBadge :icon="entry.badge" :id="entry.badgeId" :size="14" />{{ entry.nickname }}</span>
          <span class="hud-points">{{ entry.currentScore }}</span>
        </li>
      </ol>
    </section>
    <slot name="below-ranking" />
  </div>

  <button
    type="button"
    class="hud-details-toggle"
    :aria-pressed="details"
    :aria-label="getText({ key: 'game.details' })"
    :title="getText({ key: 'game.details' })"
    @click="emit('toggle-details')"
  >
    ?
  </button>

  <button
    type="button"
    class="hud-minimap-toggle"
    data-test="minimap-toggle"
    :aria-pressed="minimap !== false"
    :aria-label="getText({ key: minimap !== false ? 'game.minimap.hide' : 'game.minimap.show' })"
    :title="getText({ key: minimap !== false ? 'game.minimap.hide' : 'game.minimap.show' })"
    @click="emit('toggle-minimap')"
  >
    &#9638;
  </button>

  <button
    type="button"
    class="hud-sound-toggle"
    data-test="sound-toggle"
    :aria-pressed="muted"
    :aria-label="getText({ key: muted ? 'game.sound.unmute' : 'game.sound.mute' })"
    :title="getText({ key: muted ? 'game.sound.unmute' : 'game.sound.mute' })"
    @click="emit('toggle-sound')"
  >
    {{ muted ? "♪×" : "♪" }}
  </button>

  <button
    type="button"
    class="hud-leave"
    :class="{ 'is-armed': leaving.armed.value }"
    data-test="leave"
    @click="leaving.click(() => emit('leave'))"
  >
    {{ getText({ key: leaving.armed.value ? "game.leaveConfirm" : "game.leave" }) }}
  </button>

  <section v-if="details" class="hud-panel hud-controls">
    <div v-for="line in controls" :key="line">{{ line }}</div>
    <button type="button" class="hud-toggle" :aria-pressed="mouseAim" @click="emit('toggle-mouse-aim')">
      {{ getText({ key: mouseAim ? "game.mouseAimOn" : "game.mouseAimOff" }) }}
    </button>
    <RouterLink class="hud-toggle hud-link" :to="{ name: 'controls' }" target="_blank" data-test="controls-link">
      {{ getText({ key: "controls.openFromGame" }) }}
    </RouterLink>
    <label class="hud-volume">
      {{ getText({ key: "game.sound.volume" }) }}
      <input
        type="range"
        min="0"
        max="1"
        step="0.05"
        data-test="volume"
        :value="volume"
        :aria-label="getText({ key: 'game.sound.volume' })"
        @input="emit('set-volume', Number(($event.target as HTMLInputElement).value))"
      />
    </label>
    <div v-if="musicVolume !== undefined" class="hud-music" data-test="music-controls">
      <button
        type="button"
        class="hud-toggle"
        data-test="music-toggle"
        :aria-pressed="!!musicMuted"
        :aria-label="getText({ key: musicMuted ? 'game.sound.unmuteMusic' : 'game.sound.muteMusic' })"
        @click="emit('toggle-music')"
      >
        {{ musicMuted ? getText({ key: "game.sound.musicOff" }) : getText({ key: "game.sound.music" }) }}
      </button>
      <input
        type="range"
        min="0"
        max="1"
        step="0.05"
        data-test="music-volume"
        :value="musicVolume"
        :aria-label="getText({ key: 'game.sound.musicVolume' })"
        @input="emit('set-music-volume', Number(($event.target as HTMLInputElement).value))"
      />
    </div>
  </section>
</template>

<style scoped>
.hud-panel {
  position: fixed;
  z-index: 10;
  padding: 8px 12px;
  color: #ffffff;
  font-family: monospace;
  font-size: 14px;
  background: rgba(11, 13, 23, 0.78);
  border: 2px solid var(--snake-line);
  pointer-events: none;
}
.hud-left {
  position: fixed;
  z-index: 10;
  top: 8px;
  left: 8px;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 8px;
}
.hud-left .hud-panel {
  position: static;
}
.hud-self {
  position: relative !important;
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 150px;
  padding-right: 44px;
}
.hud-score,
.hud-ping,
.hud-place-line {
  display: flex;
  justify-content: space-between;
  gap: 12px;
}
.hud-place-line {
  font-size: 12px;
  font-variant-numeric: tabular-nums;
}
.hud-label {
  opacity: 0.7;
}
.hud-profile {
  position: absolute;
  top: 6px;
  right: 6px;
}
.hud-right {
  position: fixed;
  z-index: 10;
  top: 8px;
  right: 8px;
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: 8px;
}
.hud-right .hud-panel {
  position: static;
}
.hud-ranking {
  min-width: 160px;
}
.hud-leave {
  position: fixed;
  z-index: 11;
  bottom: 8px;
  left: 88px;
  height: 32px;
  padding: 0 12px;
  color: #ffffff;
  font-family: monospace;
  font-size: 12px;
  background: rgba(11, 13, 23, 0.78);
  border: 2px solid var(--snake-line);
  cursor: pointer;
  opacity: 0.7;
}
.hud-leave:hover,
.hud-leave:focus-visible {
  opacity: 1;
  border-color: #ff5a5a;
}
.hud-leave.is-armed {
  opacity: 1;
  color: #ffffff;
  background: #b3262e;
  border-color: #ff5a5a;
}
.hud-sound-toggle {
  position: fixed;
  z-index: 11;
  top: 8px;
  left: 50%;
  transform: translateX(-50%);
  min-width: 40px;
  height: 32px;
  padding: 0 8px;
  color: #ffffff;
  font-family: monospace;
  font-size: 16px;
  font-weight: bold;
  background: rgba(11, 13, 23, 0.78);
  border: 2px solid var(--snake-line);
  cursor: pointer;
  opacity: 0.7;
}
.hud-sound-toggle:hover,
.hud-sound-toggle:focus-visible {
  opacity: 1;
  border-color: var(--snake-green);
}
.hud-sound-toggle[aria-pressed="true"] {
  color: var(--snake-amber);
}
.hud-volume {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 6px;
  pointer-events: auto;
}
.hud-volume input {
  width: 100px;
}
.hud-music {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 6px;
  pointer-events: auto;
}
.hud-music .hud-toggle {
  margin-top: 0;
}
.hud-music input {
  width: 100px;
}
.hud-details-toggle {
  position: fixed;
  z-index: 11;
  bottom: 8px;
  left: 8px;
  width: 32px;
  height: 32px;
  color: #ffffff;
  font-family: monospace;
  font-size: 16px;
  font-weight: bold;
  background: rgba(11, 13, 23, 0.78);
  border: 2px solid var(--snake-line);
  cursor: pointer;
  opacity: 0.7;
}
/* Next to the details button, before the leave button: the three of them are a row in the bottom left corner. */
.hud-minimap-toggle {
  position: fixed;
  z-index: 11;
  bottom: 8px;
  left: 48px;
  width: 32px;
  height: 32px;
  color: #ffffff;
  font-family: monospace;
  font-size: 16px;
  font-weight: bold;
  background: rgba(11, 13, 23, 0.78);
  border: 2px solid var(--snake-line);
  cursor: pointer;
  opacity: 0.7;
}
.hud-minimap-toggle[aria-pressed="true"],
.hud-minimap-toggle:hover,
.hud-minimap-toggle:focus-visible {
  opacity: 1;
  border-color: var(--snake-green);
}
.hud-details-toggle[aria-pressed="true"],
.hud-details-toggle:hover,
.hud-details-toggle:focus-visible {
  opacity: 1;
  border-color: var(--snake-green);
}
.hud-controls {
  bottom: 48px;
  left: 8px;
  font-size: 12px;
  opacity: 0.8;
}
.hud-toggle {
  margin-top: 6px;
  padding: 2px 8px;
  color: inherit;
  font: inherit;
  background: var(--snake-surface-2);
  border: 2px solid var(--snake-line);
  cursor: pointer;
  pointer-events: auto;
}
.hud-link {
  display: inline-block;
  text-decoration: none;
}
.hud-name {
  font-weight: bold;
}
.hud-title {
  margin-bottom: 4px;
  font-weight: bold;
}
.hud-list {
  margin: 0;
  padding: 0;
  list-style: none;
}
.hud-row {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 0 4px;
}
.hud-place {
  flex: none;
  width: 2ch;
  text-align: right;
  opacity: 0.6;
}
.hud-entry {
  display: inline-flex;
  flex: 1;
  align-items: center;
  min-width: 0;
}
.hud-points {
  flex: none;
}
/* The player's own row: always there, in its own colour, and set apart when it is below the biggest snakes. */
.hud-row.is-own {
  color: var(--snake-green);
  font-weight: bold;
  background: rgba(95, 214, 122, 0.12);
}
.hud-row.is-own .hud-place {
  opacity: 1;
}
.hud-row.is-apart {
  margin-top: 4px;
  padding-top: 4px;
  border-top: 1px dashed var(--snake-line);
}
.hud-ping {
  font-size: 12px;
}
.ping-good {
  color: var(--snake-green);
}
.ping-fair {
  color: var(--snake-amber);
}
.ping-bad {
  color: #ff5a5a;
}
.hud-notice {
  margin-top: 4px;
  color: var(--snake-amber);
}

@media (max-width: 600px) {
  .hud-panel {
    padding: 6px 8px;
    font-size: 11px;
  }
  .hud-ranking {
    min-width: 0;
    max-width: 44vw;
  }
  /* A phone has no keyboard to read the keys for. */
  .hud-controls div {
    display: none;
  }
}
</style>
