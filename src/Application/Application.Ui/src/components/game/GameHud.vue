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
/* DESIGN.md tokens enforced via CSS custom properties set by the Vuetify theme.
   All corners square (0px), hard offset shadows, Press Start 2P for labels,
   Roboto for body, 44px minimum touch targets, Wrap Never Clip. */
.hud-panel {
  position: fixed;
  z-index: 10;
  padding: var(--snake-spacing-sm, 8px) var(--snake-spacing-md, 16px);
  color: var(--snake-text, #e6e9f5);
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.65rem;
  line-height: 1.7;
  letter-spacing: 0.02em;
  white-space: normal;
  background: var(--snake-surface, #161a2b);
  border: 3px solid var(--snake-line, #2c3558);
  box-shadow: 4px 4px 0 rgba(0, 0, 0, 0.55);
  pointer-events: none;
}
.hud-left {
  position: fixed;
  z-index: 10;
  top: var(--snake-spacing-sm, 8px);
  left: var(--snake-spacing-sm, 8px);
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: var(--snake-spacing-sm, 8px);
}
.hud-left .hud-panel {
  position: static;
}
.hud-self {
  position: relative !important;
  display: flex;
  flex-direction: column;
  gap: var(--snake-spacing-xs, 4px);
  min-width: 150px;
  padding-right: 44px;
}
.hud-score,
.hud-ping,
.hud-place-line {
  display: flex;
  justify-content: space-between;
  gap: var(--snake-spacing-md, 16px);
}
.hud-place-line {
  font-family: Roboto, sans-serif;
  font-size: 0.8125rem;
  font-variant-numeric: tabular-nums;
}
.hud-label {
  color: var(--snake-muted, #8b93b8);
}
.hud-profile {
  position: absolute;
  top: 6px;
  right: 6px;
}
.hud-right {
  position: fixed;
  z-index: 10;
  top: var(--snake-spacing-sm, 8px);
  right: var(--snake-spacing-sm, 8px);
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: var(--snake-spacing-sm, 8px);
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
  bottom: var(--snake-spacing-sm, 8px);
  left: 88px;
  min-height: 44px;
  padding: 0 var(--snake-spacing-md, 16px);
  color: var(--snake-text, #e6e9f5);
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.65rem;
  line-height: 1.7;
  letter-spacing: 0.02em;
  white-space: normal;
  background: var(--snake-surface, #161a2b);
  border: 3px solid var(--snake-line, #2c3558);
  box-shadow: 0 4px 0 rgba(0, 0, 0, 0.55);
  cursor: pointer;
  opacity: 0.7;
}
.hud-leave:hover,
.hud-leave:focus-visible {
  opacity: 1;
  border-color: var(--snake-red, #f87171);
}
.hud-leave.is-armed {
  opacity: 1;
  color: var(--snake-text, #e6e9f5);
  background: var(--snake-red, #f87171);
  border-color: var(--snake-red, #f87171);
  box-shadow: 0 1px 0 rgba(0, 0, 0, 0.55);
  transform: translateY(3px);
}
.hud-sound-toggle {
  position: fixed;
  z-index: 11;
  top: var(--snake-spacing-sm, 8px);
  left: 50%;
  transform: translateX(-50%);
  min-width: 44px;
  min-height: 44px;
  padding: 0 var(--snake-spacing-sm, 8px);
  color: var(--snake-text, #e6e9f5);
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.65rem;
  line-height: 1.7;
  letter-spacing: 0.02em;
  background: var(--snake-surface, #161a2b);
  border: 3px solid var(--snake-line, #2c3558);
  box-shadow: 0 4px 0 rgba(0, 0, 0, 0.55);
  cursor: pointer;
  opacity: 0.7;
}
.hud-sound-toggle:hover,
.hud-sound-toggle:focus-visible {
  opacity: 1;
  border-color: var(--snake-green, #4ade80);
}
.hud-sound-toggle[aria-pressed="true"] {
  color: var(--snake-amber, #fbbf24);
}
.hud-volume {
  display: flex;
  align-items: center;
  gap: var(--snake-spacing-sm, 8px);
  margin-top: var(--snake-spacing-sm, 8px);
  pointer-events: auto;
}
.hud-volume input {
  width: 100px;
}
.hud-music {
  display: flex;
  align-items: center;
  gap: var(--snake-spacing-sm, 8px);
  margin-top: var(--snake-spacing-sm, 8px);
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
  bottom: var(--snake-spacing-sm, 8px);
  left: var(--snake-spacing-sm, 8px);
  width: 44px;
  height: 44px;
  color: var(--snake-text, #e6e9f5);
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.65rem;
  line-height: 1.7;
  letter-spacing: 0.02em;
  background: var(--snake-surface, #161a2b);
  border: 3px solid var(--snake-line, #2c3558);
  box-shadow: 0 4px 0 rgba(0, 0, 0, 0.55);
  cursor: pointer;
  opacity: 0.7;
}
/* Next to the details button, before the leave button: the three of them are a row in the bottom left corner. */
.hud-minimap-toggle {
  position: fixed;
  z-index: 11;
  bottom: var(--snake-spacing-sm, 8px);
  left: 56px;
  width: 44px;
  height: 44px;
  color: var(--snake-text, #e6e9f5);
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.65rem;
  line-height: 1.7;
  letter-spacing: 0.02em;
  background: var(--snake-surface, #161a2b);
  border: 3px solid var(--snake-line, #2c3558);
  box-shadow: 0 4px 0 rgba(0, 0, 0, 0.55);
  cursor: pointer;
  opacity: 0.7;
}
.hud-minimap-toggle[aria-pressed="true"],
.hud-minimap-toggle:hover,
.hud-minimap-toggle:focus-visible {
  opacity: 1;
  border-color: var(--snake-green, #4ade80);
}
.hud-details-toggle[aria-pressed="true"],
.hud-details-toggle:hover,
.hud-details-toggle:focus-visible {
  opacity: 1;
  border-color: var(--snake-green, #4ade80);
}
.hud-controls {
  bottom: 56px;
  left: var(--snake-spacing-sm, 8px);
  font-family: Roboto, sans-serif;
  font-size: 0.8125rem;
  opacity: 0.8;
}
.hud-toggle {
  margin-top: var(--snake-spacing-sm, 8px);
  padding: var(--snake-spacing-xs, 4px) var(--snake-spacing-sm, 8px);
  min-height: 44px;
  color: inherit;
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.65rem;
  line-height: 1.7;
  letter-spacing: 0.02em;
  white-space: normal;
  background: var(--snake-surface-2, #1f2540);
  border: 2px solid var(--snake-line, #2c3558);
  cursor: pointer;
  pointer-events: auto;
}
.hud-link {
  display: inline-block;
  text-decoration: none;
}
.hud-name {
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.65rem;
  line-height: 1.7;
  letter-spacing: 0.02em;
  white-space: normal;
  font-weight: bold;
}
.hud-title {
  margin-bottom: var(--snake-spacing-xs, 4px);
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.65rem;
  line-height: 1.7;
  letter-spacing: 0.02em;
  white-space: normal;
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
  gap: var(--snake-spacing-sm, 8px);
  padding: 0 var(--snake-spacing-xs, 4px);
}
.hud-place {
  flex: none;
  width: 2ch;
  text-align: right;
  color: var(--snake-muted, #8b93b8);
}
.hud-entry {
  display: inline-flex;
  flex: 1;
  align-items: center;
  min-width: 0;
  font-family: Roboto, sans-serif;
  font-size: 0.8125rem;
}
.hud-points {
  flex: none;
  font-family: Roboto, sans-serif;
  font-size: 0.8125rem;
}
/* The player's own row: always there, in its own colour, and set apart when it is below the biggest snakes. */
.hud-row.is-own {
  color: var(--snake-green, #4ade80);
  font-weight: bold;
  background: rgba(74, 222, 128, 0.12);
}
.hud-row.is-own .hud-place {
  color: var(--snake-green, #4ade80);
}
.hud-row.is-apart {
  margin-top: var(--snake-spacing-xs, 4px);
  padding-top: var(--snake-spacing-xs, 4px);
  border-top: 1px dashed var(--snake-line, #2c3558);
}
.hud-ping {
  font-family: Roboto, sans-serif;
  font-size: 0.8125rem;
}
.ping-good {
  color: var(--snake-green, #4ade80);
}
.ping-fair {
  color: var(--snake-amber, #fbbf24);
}
.ping-bad {
  color: var(--snake-red, #f87171);
}
.hud-notice {
  margin-top: var(--snake-spacing-xs, 4px);
  color: var(--snake-amber, #fbbf24);
}

@media (prefers-reduced-motion: reduce) {
  .hud-leave,
  .hud-sound-toggle,
  .hud-details-toggle,
  .hud-minimap-toggle {
    transition: none;
    transform: none !important;
    box-shadow: 0 4px 0 rgba(0, 0, 0, 0.55) !important;
  }
}

@media (max-width: 600px) {
  .hud-panel {
    padding: var(--snake-spacing-xs, 4px) var(--snake-spacing-sm, 8px);
    font-size: 0.65rem;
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
