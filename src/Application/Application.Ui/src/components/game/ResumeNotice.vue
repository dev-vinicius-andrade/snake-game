<script setup lang="ts">
import { computed, onBeforeUnmount, shallowRef, watch } from "vue";
import { getText } from "@/helpers";
import type { ResumeNotice } from "@/game/lifeKeeping";

/** Says once what came back after a lost link or a restart (docs/GAME_DESIGN.md, 5c), for a few seconds. */
const props = withDefaults(defineProps<{ notice: ResumeNotice | null; showMs?: number }>(), { showMs: 6000 });

const shown = shallowRef<ResumeNotice | null>(null);
let timer: ReturnType<typeof setTimeout> | null = null;

watch(
  () => props.notice,
  (notice) => {
    if (timer) clearTimeout(timer);
    shown.value = notice;
    if (notice) timer = setTimeout(() => (shown.value = null), props.showMs);
  },
  { immediate: true }
);
onBeforeUnmount(() => timer && clearTimeout(timer));

const text = computed(() => {
  const notice = shown.value;
  if (!notice) return "";
  if (notice.kind === "back")
    return notice.perks > 0
      ? getText({ key: "game.keeping.back", params: { score: notice.score, perks: notice.perks } })
      : getText({ key: "game.keeping.backNoPerks", params: { score: notice.score } });
  if (notice.kind === "fresh") return getText({ key: "game.keeping.fresh" });
  return getText({ key: notice.kept ? "game.keeping.restartingKept" : "game.keeping.restartingLost" });
});
</script>

<template>
  <div v-if="shown" class="resume-notice" role="status" data-test="resume-notice">{{ text }}</div>
</template>

<style scoped>
.resume-notice {
  position: fixed;
  top: 64px;
  left: 50%;
  transform: translateX(-50%);
  max-width: min(480px, calc(100vw - 32px));
  padding: 8px 14px;
  border-radius: 6px;
  background: rgb(var(--v-theme-surface), 0.92);
  color: rgb(var(--v-theme-on-surface));
  font-size: 0.9rem;
  text-align: center;
  pointer-events: none;
  z-index: 20;
}
</style>
