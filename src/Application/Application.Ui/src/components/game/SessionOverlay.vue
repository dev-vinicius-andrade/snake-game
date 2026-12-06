<script setup lang="ts">
import { computed } from "vue";
import LevelBar from "@/components/progress/LevelBar.vue";
import CoinBalance from "@/components/shop/CoinBalance.vue";
import { getText } from "@/helpers";
import type { SessionPhase } from "@/composables/useSnakeSession";
import { coinParts, type CoinsEarned } from "@/game/coins";
import { xpParts, type XpEarned } from "@/game/progress";
import type { DeathReportSnapshot } from "@/types/game";

const props = defineProps<{
  phase: SessionPhase;
  score: number;
  error: string | null;
  /** The coins the life gave (docs/COSMETICS.md); left out until the server says, and for a guest. */
  coins?: CoinsEarned | null;
  /** The experience the life gave (docs/PROGRESSION.md); left out until the server says, and for a guest. */
  xp?: XpEarned | null;
  /** True for a player without an account, who is told that an account earns coins. */
  guest?: boolean;
  /** While getting back in: what the server said when it went away (docs/GAME_DESIGN.md, 5c); null when the link was simply lost. */
  restarting?: { kept: boolean } | null;
  /** After stepping away: whether the life is waiting (docs/GAME_DESIGN.md, 5d). */
  away?: { kept: boolean } | null;
  /** What killed this snake by collision; left out when alive or died another way. */
  deathReport?: DeathReportSnapshot | null;
}>();

const directionLabel = (dir: string) => {
  const map: Record<string, string> = { left: "←", up: "↑", right: "→", down: "↓" };
  return map[dir] ?? dir;
};

const emit = defineEmits<{
  (event: "play-again"): void;
  (event: "leave"): void;
}>();

const visible = computed(() => props.phase === "joining" || props.phase === "rejoining" || props.phase === "away" || props.phase === "dead" || props.phase === "error");
const title = computed(() => {
  if (props.phase === "joining") return getText({ key: "game.joining" });
  if (props.phase === "rejoining") return getText({ key: "game.keeping.rejoining" });
  if (props.phase === "away") return getText({ key: "game.stepAway.awayTitle" });
  if (props.phase === "dead") return getText({ key: "game.died" });
  return getText({ key: "game.joinFailed" });
});
</script>

<template>
  <div v-if="visible" class="overlay">
    <div class="overlay-card">
      <h2 class="overlay-title">{{ title }}</h2>
      <p v-if="phase === 'dead'" class="overlay-text">
        {{ getText({ key: "game.finalScore", params: { score } }) }}
      </p>
      <div v-if="phase === 'dead' && deathReport" class="death-report" data-test="death-report">
        <p class="death-report-title">{{ getText({ key: "game.deathReport.title" }) }}</p>
        <dl class="death-report-grid">
          <dt>{{ getText({ key: "game.deathReport.direction" }) }}</dt>
          <dd>{{ directionLabel(deathReport.dir) }}</dd>
          <dt>{{ getText({ key: "game.deathReport.yourMass" }) }}</dt>
          <dd>{{ deathReport.myMass }}</dd>
          <dt>{{ getText({ key: "game.deathReport.theirMass" }) }}</dt>
          <dd>{{ deathReport.theirMass }}</dd>
          <dt>{{ getText({ key: "game.deathReport.hitType" }) }}</dt>
          <dd>{{ deathReport.headHit ? getText({ key: "game.deathReport.head" }) : getText({ key: "game.deathReport.body" }) }}</dd>
          <dt>{{ getText({ key: "game.deathReport.positions" }) }}</dt>
          <dd class="death-report-positions">
            <span>{{ getText({ key: "game.deathReport.yourHead" }) }} ({{ Math.round(deathReport.myHead.x) }}, {{ Math.round(deathReport.myHead.y) }})</span>
            <span>{{ getText({ key: "game.deathReport.theirSeg" }) }} ({{ Math.round(deathReport.theirSeg.x) }}, {{ Math.round(deathReport.theirSeg.y) }})</span>
          </dd>
        </dl>
      </div>
      <p v-if="phase === 'dead' && coins" class="overlay-text overlay-coins" data-test="coins-earned">
        {{ getText({ key: "shop.earned" }) }} <CoinBalance :coins="coins.earned" plus />
        <span class="overlay-muted">{{ getText({ key: "shop.earnedBalance", params: { coins: coins.balance } }) }}</span>
      </p>
      <p v-if="phase === 'dead' && coins && coinParts(coins).length > 0" class="overlay-text overlay-muted overlay-parts" data-test="coins-parts">
        <span v-for="entry in coinParts(coins)" :key="entry.part" :data-test="`coins-part-${entry.part}`">
          {{ getText({ key: `shop.earnedFor.${entry.part}`, params: { coins: entry.coins } }) }}
        </span>
      </p>
      <p v-else-if="phase === 'dead' && guest" class="overlay-text overlay-muted" data-test="coins-guest">{{ getText({ key: "shop.guestHint" }) }}</p>
      <div v-if="phase === 'dead' && xp" class="overlay-text overlay-xp" data-test="xp-earned">
        <p v-if="xp.leveledUp" class="overlay-level-up" role="status" data-test="level-up">
          {{ getText({ key: "progress.levelUp", params: { level: xp.level } }) }}
        </p>
        <p class="overlay-xp-line">{{ getText({ key: "progress.earned", params: { xp: xp.earned } }) }}</p>
        <p v-if="xpParts(xp).length > 0" class="overlay-muted overlay-parts" data-test="xp-parts">
          <span v-for="entry in xpParts(xp)" :key="entry.part" :data-test="`xp-part-${entry.part}`">
            {{ getText({ key: `progress.earnedFor.${entry.part}`, params: { xp: entry.xp } }) }}
          </span>
        </p>
        <LevelBar :standing="xp" />
      </div>
      <p v-if="phase === 'rejoining'" class="overlay-text" role="status" data-test="rejoining">
        {{ getText({ key: restarting ? (restarting.kept ? "game.keeping.restartingKept" : "game.keeping.restartingLost") : "game.keeping.linkLost" }) }}
      </p>
      <p v-if="phase === 'away'" class="overlay-text" data-test="stepped-away">
        {{ getText({ key: away?.kept ? "game.stepAway.awayKept" : "game.stepAway.awayLost" }) }}
      </p>
      <p v-if="phase === 'error' && error" class="overlay-text">{{ error }}</p>
      <div v-if="phase !== 'joining' && phase !== 'rejoining'" class="overlay-actions">
        <VBtn color="primary" @click="emit('play-again')">
          {{ getText({ key: phase === "dead" ? "game.playAgain" : phase === "away" ? "game.stepAway.continue" : "game.retry" }) }}
        </VBtn>
        <VBtn variant="text" @click="emit('leave')">{{ getText({ key: "game.back" }) }}</VBtn>
      </div>
    </div>
  </div>
</template>

<style scoped>
/* DESIGN.md tokens: Dark Cabinet, Hard Shadow, Wrap Never Clip, One Meaning Rule.
   Square corners (0px), Press Start 2P for display/labels, Roboto for body,
   spacing scale (xs=4, sm=8, md=16, lg=20), 44px minimum touch targets. */
.overlay {
  position: fixed;
  inset: 0;
  z-index: 20;
  display: flex;
  align-items: center;
  justify-content: center;
  background: rgba(5, 6, 13, 0.85);
}
.overlay-card {
  box-sizing: border-box;
  width: min(420px, 92vw);
  padding: var(--snake-spacing-lg, 20px);
  color: var(--snake-text, #e6e9f5);
  font-family: Roboto, sans-serif;
  font-size: 1rem;
  line-height: 1.5;
  text-align: center;
  background: var(--snake-surface, #161a2b);
  border: 3px solid var(--snake-line, #2c3558);
  box-shadow: 4px 4px 0 rgba(0, 0, 0, 0.55);
}
.overlay-title {
  margin: 0 0 var(--snake-spacing-md, 16px);
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.8rem;
  line-height: 1.6;
  letter-spacing: 0.02em;
  white-space: normal;
}
.overlay-text {
  margin: 0 0 var(--snake-spacing-md, 16px);
}
.overlay-coins {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: center;
  gap: var(--snake-spacing-xs, 4px) var(--snake-spacing-sm, 8px);
}
.overlay-xp p {
  margin: 0 0 var(--snake-spacing-xs, 4px);
}
.overlay-xp {
  text-align: left;
}
.overlay-xp-line {
  text-align: center;
}
.overlay-level-up {
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.8rem;
  line-height: 1.6;
  letter-spacing: 0.02em;
  white-space: normal;
  color: var(--snake-amber, #fbbf24);
  text-align: center;
}
.overlay-parts {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--snake-spacing-xs, 4px) var(--snake-spacing-md, 16px);
  margin-top: calc(-1 * var(--snake-spacing-sm, 8px));
}
.overlay-muted {
  color: var(--snake-muted, #8b93b8);
  font-size: 0.8125rem;
}
.overlay-actions {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: var(--snake-spacing-md, 16px);
}
.death-report {
  margin: 0 0 var(--snake-spacing-md, 16px);
  padding: var(--snake-spacing-md, 16px);
  text-align: left;
  background: var(--snake-surface-2, #1f2540);
  border: 2px solid var(--snake-line, #2c3558);
}
.death-report-title {
  margin: 0 0 var(--snake-spacing-sm, 8px);
  font-family: "Press Start 2P", ui-monospace, "Cascadia Mono", Consolas, monospace;
  font-size: 0.65rem;
  line-height: 1.7;
  letter-spacing: 0.02em;
  white-space: normal;
  color: var(--snake-amber, #fbbf24);
}
.death-report-grid {
  display: grid;
  grid-template-columns: auto 1fr;
  gap: var(--snake-spacing-xs, 4px) var(--snake-spacing-md, 16px);
  margin: 0;
  font-family: Roboto, sans-serif;
  font-size: 0.8125rem;
}
.death-report-grid dt {
  color: var(--snake-muted, #8b93b8);
}
.death-report-grid dd {
  margin: 0;
}
.death-report-positions {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
</style>
