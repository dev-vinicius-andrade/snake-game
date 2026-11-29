<script setup lang="ts">
import { computed, onMounted } from "vue";
import { useLeaderboard } from "@/composables/useLeaderboard";
import { getText } from "@/helpers";

/** The highest scores of all time. Signed-in players only: a guest's score is not kept. */
const { status, entries, start } = useLeaderboard();
onMounted(start);

const rows = computed(() => (entries.value ?? []).map((entry, index) => ({ ...entry, key: index })));
</script>

<template>
  <section class="lobby-block pixel-card" data-test="top-scores" :aria-label="getText({ key: 'lobby.scores.title' })">
    <h2 class="lobby-title">{{ getText({ key: "lobby.scores.title" }) }}</h2>

    <p v-if="status === 'loading'" class="lobby-note" role="status" data-test="top-scores-loading">{{ getText({ key: "lobby.loading" }) }}</p>
    <p v-else-if="status === 'error'" class="lobby-note" role="status" data-test="top-scores-error">{{ getText({ key: "lobby.unavailable" }) }}</p>
    <p v-else-if="rows.length === 0" class="lobby-note" data-test="top-scores-empty">{{ getText({ key: "lobby.scores.empty" }) }}</p>

    <ol v-else class="lobby-list" data-test="top-scores-list">
      <li v-for="row in rows" :key="row.key" class="lobby-row">
        <span class="rank">{{ row.rank }}</span>
        <span class="lobby-name">{{ row.name }}</span>
        <span class="lobby-value">{{ row.score }}</span>
      </li>
    </ol>
    <p class="lobby-hint">{{ getText({ key: "lobby.scores.hint" }) }}</p>
  </section>
</template>

<style scoped src="./lobby.css"></style>
<style scoped>
.rank {
  flex: none;
  width: 2ch;
  color: var(--snake-muted);
  text-align: right;
}
</style>
