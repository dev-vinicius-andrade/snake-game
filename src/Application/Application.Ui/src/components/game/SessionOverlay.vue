<script setup lang="ts">
import { computed } from "vue";
import CoinBalance from "@/components/shop/CoinBalance.vue";
import { getText } from "@/helpers";
import type { SessionPhase } from "@/composables/useSnakeSession";
import type { CoinsEarned } from "@/game/coins";

const props = defineProps<{
  phase: SessionPhase;
  score: number;
  error: string | null;
  /** The coins the life gave (docs/COSMETICS.md); left out until the server says, and for a guest. */
  coins?: CoinsEarned | null;
  /** True for a player without an account, who is told that an account earns coins. */
  guest?: boolean;
}>();

const emit = defineEmits<{
  (event: "play-again"): void;
  (event: "leave"): void;
}>();

const visible = computed(() => props.phase === "joining" || props.phase === "dead" || props.phase === "error");
const title = computed(() => {
  if (props.phase === "joining") return getText({ key: "game.joining" });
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
      <p v-if="phase === 'dead' && coins" class="overlay-text overlay-coins" data-test="coins-earned">
        {{ getText({ key: "shop.earned" }) }} <CoinBalance :coins="coins.earned" plus />
        <span class="overlay-muted">{{ getText({ key: "shop.earnedBalance", params: { coins: coins.balance } }) }}</span>
      </p>
      <p v-else-if="phase === 'dead' && guest" class="overlay-text overlay-muted" data-test="coins-guest">{{ getText({ key: "shop.guestHint" }) }}</p>
      <p v-if="phase === 'error' && error" class="overlay-text">{{ error }}</p>
      <div v-if="phase !== 'joining'" class="overlay-actions">
        <VBtn color="primary" @click="emit('play-again')">
          {{ getText({ key: phase === "dead" ? "game.playAgain" : "game.retry" }) }}
        </VBtn>
        <VBtn variant="text" @click="emit('leave')">{{ getText({ key: "game.back" }) }}</VBtn>
      </div>
    </div>
  </div>
</template>

<style scoped>
.overlay {
  position: fixed;
  inset: 0;
  z-index: 20;
  display: flex;
  align-items: center;
  justify-content: center;
  background: rgba(5, 6, 13, 0.78);
}
.overlay-card {
  box-sizing: border-box;
  width: min(420px, 92vw);
  padding: 24px;
  color: var(--snake-text);
  text-align: center;
  background: var(--snake-surface);
  border: 3px solid var(--snake-line);
  box-shadow: 4px 4px 0 rgba(0, 0, 0, 0.55);
}
.overlay-title {
  margin: 0 0 16px;
  font-family: var(--snake-pixel-font);
  font-size: 1rem;
  line-height: 1.5;
}
.overlay-text {
  margin: 0 0 16px;
}
.overlay-coins {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: center;
  gap: 6px;
}
.overlay-muted {
  color: var(--snake-muted);
  font-size: 0.9rem;
}
.overlay-actions {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: 12px;
}
</style>
