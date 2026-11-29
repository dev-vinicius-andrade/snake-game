<script setup lang="ts">
import { computed, onMounted } from "vue";
import GameIcon from "@/components/game/GameIcon.vue";
import { useLeaderboard, type LeaderboardEntry } from "@/composables/useLeaderboard";
import { getText } from "@/helpers";

/** The highest scores of all time and of today, a card each, ten places at most. One ask feeds both. */
const { status, entries, today, start } = useLeaderboard();
onMounted(start);

function rowsOf(list: LeaderboardEntry[] | null) {
  return (list ?? []).slice(0, 10).map((entry, index) => ({ ...entry, key: index }));
}

const boards = computed(() => [
  { id: "top-scores", title: "lobby.scores.title", empty: "lobby.scores.empty", hint: "lobby.scores.hint", rows: rowsOf(entries.value) },
  { id: "top-scores-today", title: "lobby.scores.todayTitle", empty: "lobby.scores.todayEmpty", hint: "lobby.scores.todayHint", rows: rowsOf(today.value) },
]);
</script>

<template>
  <section v-for="board in boards" :key="board.id" class="lobby-block pixel-card" :data-test="board.id" :aria-label="getText({ key: board.title })">
    <h2 class="lobby-title">{{ getText({ key: board.title }) }}</h2>

    <p v-if="status === 'loading'" class="lobby-note" role="status" :data-test="`${board.id}-loading`">{{ getText({ key: "lobby.loading" }) }}</p>
    <p v-else-if="status === 'error'" class="lobby-note" role="status" :data-test="`${board.id}-error`">{{ getText({ key: "lobby.unavailable" }) }}</p>
    <p v-else-if="board.rows.length === 0" class="lobby-note" :data-test="`${board.id}-empty`">{{ getText({ key: board.empty }) }}</p>

    <ol v-else class="lobby-list" :data-test="`${board.id}-list`">
      <li v-for="row in board.rows" :key="row.key" class="lobby-row">
        <span class="rank">{{ row.rank }}</span>
        <span class="lobby-name"><GameIcon v-if="row.badge" :name="row.badge" :size="16" class="badge" data-test="score-badge" />{{ row.name }}</span>
        <span class="lobby-value">{{ row.score }}</span>
      </li>
    </ol>
    <p class="lobby-hint">{{ getText({ key: board.hint }) }}</p>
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
.badge {
  margin-right: 6px;
  color: var(--snake-amber);
}
</style>
