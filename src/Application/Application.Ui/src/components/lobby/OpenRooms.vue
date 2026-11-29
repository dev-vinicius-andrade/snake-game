<script setup lang="ts">
import { computed, onMounted } from "vue";
import { useRoomsSummary } from "@/composables/useRoomsSummary";
import { getText } from "@/helpers";

/** How many rooms are open and who plays in them. It only shows: a row is plain text, and nothing here joins a room. */
const { status, summary, start } = useRoomsSummary();
onMounted(start);

const rows = computed(() =>
  // Not called `room`: the auto-import plugin would mistake it for the default export of types/room.
  (summary.value?.list ?? []).map((open, index) => ({
    key: index,
    name: open.name ?? getText({ key: "lobby.rooms.unnamed", params: { number: index + 1 } }),
    players: open.maxPlayers > 0 ? `${open.players}/${open.maxPlayers}` : String(open.players),
  }))
);
const isEmpty = computed(() => summary.value?.rooms === 0);
</script>

<template>
  <section class="lobby-block pixel-card" data-test="open-rooms" :aria-label="getText({ key: 'lobby.rooms.title' })">
    <h2 class="lobby-title">{{ getText({ key: "lobby.rooms.title" }) }}</h2>

    <p v-if="status === 'loading'" class="lobby-note" role="status" data-test="open-rooms-loading">{{ getText({ key: "lobby.loading" }) }}</p>
    <p v-else-if="status === 'error'" class="lobby-note" role="status" data-test="open-rooms-error">{{ getText({ key: "lobby.unavailable" }) }}</p>
    <p v-else-if="isEmpty" class="lobby-note" data-test="open-rooms-empty">{{ getText({ key: "lobby.rooms.empty" }) }}</p>

    <template v-else-if="summary">
      <dl class="totals" aria-live="polite">
        <div class="total">
          <dt>{{ getText({ key: "lobby.rooms.rooms" }) }}</dt>
          <dd data-test="open-rooms-count">{{ summary.rooms }}</dd>
        </div>
        <div class="total">
          <dt>{{ getText({ key: "lobby.rooms.players" }) }}</dt>
          <dd data-test="open-rooms-players">{{ summary.players }}</dd>
        </div>
      </dl>
      <ul v-if="rows.length > 0" class="lobby-list" data-test="open-rooms-list">
        <li v-for="row in rows" :key="row.key" class="lobby-row">
          <span class="lobby-name">{{ row.name }}</span>
          <span class="lobby-value" :aria-label="getText({ key: 'lobby.rooms.playersIn', params: { players: row.players } })">{{ row.players }}</span>
        </li>
      </ul>
    </template>
  </section>
</template>

<style scoped src="./lobby.css"></style>
<style scoped>
.totals {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 8px;
  margin: 0;
}
.total {
  padding: 8px 12px;
  border: 1px solid var(--snake-line);
}
.total dt {
  color: var(--snake-muted);
  font-size: 0.8rem;
}
.total dd {
  margin: 0;
  font-size: 1.4rem;
}
</style>
