<script setup lang="ts">
import { computed, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import PlayerBadge from "@/components/game/PlayerBadge.vue";
import PlayerRecord from "@/components/players/PlayerRecord.vue";
import LevelTag from "@/components/progress/LevelTag.vue";
import { useLocale } from "@/composables/useLocale";
import { usePlayers, type PlayerDetail } from "@/composables/usePlayers";
import { useProfile } from "@/composables/useProfile";
import { getText } from "@/helpers";

/** What anyone may see of one player: its place, its badge, its stats and every achievement with how far it is. */
const route = useRoute();
const router = useRouter();
const players = usePlayers();
const catalog = useProfile();
const { locale } = useLocale();

const status = ref<"loading" | "ready" | "missing" | "error">("loading");
const player = ref<PlayerDetail | null>(null);
const key = computed(() => String(route.params.key ?? ""));

const since = computed(() => {
  const date = player.value?.since ? new Date(player.value.since) : null;
  return date && !Number.isNaN(date.getTime()) ? date.toLocaleDateString(locale.value) : null;
});

async function load() {
  status.value = "loading";
  try {
    // The list of achievements is cached for the page; without it the stats still show.
    const [found] = await Promise.all([players.find(key.value), catalog.loadDefinitions().catch(() => undefined)]);
    player.value = found;
    status.value = found ? "ready" : "missing";
  } catch {
    status.value = "error";
  }
}

watch(key, load);
onMounted(load);
</script>

<template>
  <VRow no-gutters justify="center" class="pa-4">
    <VCol cols="12" md="10" lg="8">
      <VCard>
        <VCardText>
          <p v-if="status === 'loading'" role="status" data-test="player-loading">{{ getText({ key: "lobby.loading" }) }}</p>
          <VAlert v-else-if="status === 'missing'" type="warning" variant="tonal" role="alert" data-test="player-missing">
            {{ getText({ key: "players.notFound" }) }}
          </VAlert>
          <VAlert v-else-if="status === 'error'" type="error" variant="tonal" role="alert" data-test="player-error">
            {{ getText({ key: "lobby.unavailable" }) }}
          </VAlert>

          <template v-else-if="player">
            <h1 class="text-h5 mb-1" data-test="player-name">
              <PlayerBadge :icon="player.badge" :id="player.badgeId" :size="26" />{{ player.name }}<LevelTag :level="player.level" />
            </h1>
            <p class="text-body-2 mb-4" data-test="player-place">
              {{ getText({ key: "players.place", params: { rank: player.rank, score: player.score } }) }}
              <template v-if="since"> · {{ getText({ key: "players.since", params: { date: since } }) }}</template>
            </p>
            <PlayerRecord :stats="player.stats" :achievements="player.unlocked" :definitions="catalog.definitions.value" />
          </template>
        </VCardText>
        <VCardActions>
          <VBtn @click="router.push({ name: 'players' })">{{ getText({ key: "players.all" }) }}</VBtn>
          <VBtn @click="router.push({ name: 'home' })">{{ getText({ key: "account.back" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VCol>
  </VRow>
</template>
