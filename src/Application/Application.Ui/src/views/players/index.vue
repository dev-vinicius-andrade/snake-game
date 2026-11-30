<script setup lang="ts">
import { computed, onMounted, ref, watch } from "vue";
import { RouterLink, useRouter } from "vue-router";
import PlayerBadge from "@/components/game/PlayerBadge.vue";
import LevelTag from "@/components/progress/LevelTag.vue";
import { PLAYERS_PAGE_SIZE, usePlayers, type PlayersPage } from "@/composables/usePlayers";
import { getText } from "@/helpers";

/** Every player of the game by best score, a page at a time, with a search by name. A row opens the page of its player. */
const router = useRouter();
const players = usePlayers();

const status = ref<"loading" | "ready" | "error">("loading");
const result = ref<PlayersPage | null>(null);
const page = ref(1);
const search = ref("");
const pages = computed(() => Math.max(1, Math.ceil((result.value?.total ?? 0) / (result.value?.pageSize ?? PLAYERS_PAGE_SIZE))));

let asked = 0;
async function load() {
  const mine = ++asked;
  status.value = result.value ? status.value : "loading";
  try {
    const answer = await players.list(page.value, search.value);
    // An older answer that comes late must not replace a newer one.
    if (mine !== asked) return;
    result.value = answer;
    page.value = answer.page;
    status.value = "ready";
  } catch {
    if (mine === asked) status.value = "error";
  }
}

let typing: ReturnType<typeof setTimeout> | undefined;
watch(search, () => {
  clearTimeout(typing);
  typing = setTimeout(() => {
    page.value = 1;
    void load();
  }, 300);
});
watch(page, (now, before) => {
  if (now !== before && now !== result.value?.page) void load();
});
onMounted(load);
</script>

<template>
  <VRow no-gutters justify="center" class="pa-4">
    <VCol cols="12" md="10" lg="8">
      <VCard :title="getText({ key: 'players.title' })" :subtitle="getText({ key: 'players.subtitle' })">
        <VCardText>
          <VTextField
            v-model="search"
            :label="getText({ key: 'players.search' })"
            maxlength="32"
            density="compact"
            clearable
            hide-details
            class="mb-4"
            data-test="players-search"
          />

          <p v-if="status === 'loading'" role="status" data-test="players-loading">{{ getText({ key: "lobby.loading" }) }}</p>
          <VAlert v-else-if="status === 'error'" type="error" variant="tonal" role="alert" data-test="players-error">
            {{ getText({ key: "lobby.unavailable" }) }}
          </VAlert>
          <p v-else-if="result && result.players.length === 0" data-test="players-empty">{{ getText({ key: "players.empty" }) }}</p>

          <template v-else-if="result">
            <VTable density="comfortable" data-test="players-list">
              <thead>
                <tr>
                  <th scope="col" class="num">{{ getText({ key: "players.rank" }) }}</th>
                  <th scope="col">{{ getText({ key: "players.player" }) }}</th>
                  <th scope="col" class="num">{{ getText({ key: "players.bestScore" }) }}</th>
                  <th scope="col" class="num">{{ getText({ key: "players.achievements" }) }}</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="row in result.players" :key="row.key">
                  <td class="num">{{ row.rank }}</td>
                  <td>
                    <PlayerBadge :icon="row.badge" :id="row.badgeId" :size="18" />
                    <RouterLink :to="{ name: 'player', params: { key: row.key } }" class="player-link">{{ row.name }}</RouterLink>
                    <LevelTag :level="row.level" />
                  </td>
                  <td class="num">{{ row.score }}</td>
                  <td class="num">{{ row.achievements }}</td>
                </tr>
              </tbody>
            </VTable>
            <VPagination v-if="pages > 1" v-model="page" :length="pages" :total-visible="7" class="mt-4" data-test="players-pages" />
            <p class="text-caption mt-2">{{ getText({ key: "players.count", params: { total: result.total } }) }}</p>
          </template>
        </VCardText>
        <VCardActions>
          <VBtn data-test="players-badges" @click="router.push({ name: 'badges' })">{{ getText({ key: "badges.link" }) }}</VBtn>
          <VBtn @click="router.push({ name: 'home' })">{{ getText({ key: "account.back" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VCol>
  </VRow>
</template>

<style scoped>
.num {
  width: 1%;
  text-align: right;
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
}
.player-link {
  color: inherit;
}
</style>
