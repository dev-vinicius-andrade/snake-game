<script setup lang="ts">
import { computed } from "vue";
import { getText } from "@/helpers";
import { useConfirmClick } from "@/composables/useConfirmClick";
import type { WaitingLife } from "@/game/lifeKeeping";

/** "You have a snake waiting" on the lobby (docs/GAME_DESIGN.md, 5d), with Continue and Start fresh (two clicks: it ends the snake for good). */
const props = defineProps<{ life: WaitingLife }>();
const emit = defineEmits<{ (event: "continue"): void; (event: "start-fresh"): void }>();

const fresh = useConfirmClick(4000);
const until = computed(() =>
  props.life.keptUntil.toLocaleString(undefined, { weekday: "short", hour: "2-digit", minute: "2-digit" })
);
</script>

<template>
  <section class="waiting-life" role="status" data-test="waiting-life">
    <p>{{ getText({ key: "home.waitingLife.text", params: { score: life.score, perks: life.perks, until } }) }}</p>
    <div class="waiting-life-actions">
      <VBtn color="primary" data-test="waiting-continue" @click="emit('continue')">{{ getText({ key: "home.waitingLife.continue" }) }}</VBtn>
      <VBtn variant="text" data-test="waiting-fresh" @click="fresh.click(() => emit('start-fresh'))">
        {{ getText({ key: fresh.armed.value ? "home.waitingLife.freshConfirm" : "home.waitingLife.fresh" }) }}
      </VBtn>
    </div>
  </section>
</template>

<style scoped>
.waiting-life {
  margin-bottom: 12px;
  padding: 8px 12px;
  border: 2px solid #ffd23f;
}
.waiting-life-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
</style>
