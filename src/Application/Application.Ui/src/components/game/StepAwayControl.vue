<script setup lang="ts">
import { computed, onBeforeUnmount, shallowRef, watch } from "vue";
import { getText } from "@/helpers";
import { useConfirmClick } from "@/composables/useConfirmClick";
import { countdownSeconds, type StepAwayRefusal } from "@/game/lifeKeeping";

/**
 * Stepping away (docs/GAME_DESIGN.md, 5d): a button above Leave that takes two clicks and says what happens, then the countdown on the player's own HUD
 * with a button to call it off, and the reason when the server refused. Leave ends the life; this keeps it.
 */
const props = defineProps<{
  /** Milliseconds until the snake steps away; null while it is not stepping away. */
  left: number | null;
  /** Why the last ask was refused; null when it was not. */
  refusal: StepAwayRefusal | null;
}>();

const emit = defineEmits<{
  (event: "step-away"): void;
  (event: "cancel"): void;
}>();

const asking = useConfirmClick(4000);
const seconds = computed(() => countdownSeconds(props.left));

/** A refusal is said for a few seconds, then the button is back. */
const shownRefusal = shallowRef<StepAwayRefusal | null>(null);
let timer: ReturnType<typeof setTimeout> | null = null;
watch(
  () => props.refusal,
  (refusal) => {
    if (timer) clearTimeout(timer);
    shownRefusal.value = refusal;
    if (refusal) timer = setTimeout(() => (shownRefusal.value = null), 5000);
  }
);
onBeforeUnmount(() => timer && clearTimeout(timer));
</script>

<template>
  <div class="step-away">
    <template v-if="seconds !== null">
      <div class="step-away-countdown" role="status" data-test="step-away-countdown">
        {{ getText({ key: "game.stepAway.countdown", params: { seconds } }) }}
      </div>
      <button type="button" class="step-away-button" data-test="step-away-cancel" @click="emit('cancel')">
        {{ getText({ key: "game.stepAway.cancel" }) }}
      </button>
    </template>
    <template v-else>
      <div v-if="shownRefusal" class="step-away-countdown" role="status" data-test="step-away-refused">
        {{ getText({ key: `game.stepAway.refused.${shownRefusal}` }) }}
      </div>
      <div v-else-if="asking.armed.value" class="step-away-countdown" data-test="step-away-explain">
        {{ getText({ key: "game.stepAway.explain" }) }}
      </div>
      <button
        type="button"
        class="step-away-button"
        :class="{ 'is-armed': asking.armed.value }"
        data-test="step-away"
        :title="getText({ key: 'game.stepAway.key' })"
        @click="asking.click(() => emit('step-away'))"
      >
        {{ getText({ key: asking.armed.value ? "game.stepAway.confirm" : "game.stepAway.button" }) }}
      </button>
    </template>
  </div>
</template>

<style scoped>
.step-away {
  position: fixed;
  z-index: 11;
  bottom: 48px;
  left: 88px;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 4px;
  max-width: min(320px, calc(100vw - 104px));
}
.step-away-button {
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
.step-away-button:hover,
.step-away-button:focus-visible,
.step-away-button.is-armed {
  opacity: 1;
  border-color: #ffd23f;
}
.step-away-countdown {
  padding: 4px 8px;
  color: #ffffff;
  font-family: monospace;
  font-size: 12px;
  background: rgba(11, 13, 23, 0.85);
  border: 2px solid #ffd23f;
}
</style>
