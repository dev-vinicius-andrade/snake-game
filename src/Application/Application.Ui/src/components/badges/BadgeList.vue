<script setup lang="ts">
import { computed, onMounted } from "vue";
import BadgeCard from "@/components/badges/BadgeCard.vue";
import { useBadges } from "@/composables/useBadges";
import { useLocale } from "@/composables/useLocale";
import { useProfile } from "@/composables/useProfile";
import { achievementText, conditionProgress, mergeAchievementTexts } from "@/game/achievements";
import { ACHIEVEMENT_TEXTS } from "@/game/achievementTexts";
import { buildBadgeViews, byTier, heldCount } from "@/game/badges";
import { getText } from "@/helpers";

/** Every badge of the game: held ones look held, the rest locked. A guest sees them all locked, with a way to sign in. */
const emit = defineEmits<{ (event: "sign-in"): void }>();

const { status, catalog, load } = useBadges();
const { locale } = useLocale();
// The stats of the player, for how far each badge is. Only asked once the list says the player is signed in; without them no progress is shown.
const account = useProfile();
const stats = computed(() => (signedIn.value ? (account.profile.value?.stats ?? null) : null));

const signedIn = computed(() => catalog.value?.signedIn ?? false);
const texts = computed(() => mergeAchievementTexts(ACHIEVEMENT_TEXTS, catalog.value?.badges ?? []));

function day(iso: string | null): string | null {
  const date = iso ? new Date(iso) : null;
  return date && !Number.isNaN(date.getTime()) ? date.toLocaleDateString(locale.value) : null;
}

const cards = computed(() =>
  (catalog.value ? byTier(buildBadgeViews(catalog.value)) : []).map((badge) => ({
    badge,
    ...achievementText(texts.value, locale.value, badge.id),
    since: badge.held ? day(badge.unlockedAt) : null,
    progress: stats.value ? conditionProgress(stats.value, badge, badge.held) : null,
  }))
);
const held = computed(() => heldCount(cards.value.map((card) => card.badge)));

onMounted(async () => {
  await load();
  if (signedIn.value) await account.load();
});
</script>

<template>
  <div data-test="badges">
    <p v-if="status === 'loading' || status === 'idle'" role="status" data-test="badges-loading">{{ getText({ key: "lobby.loading" }) }}</p>

    <template v-else-if="status === 'error'">
      <VAlert type="error" variant="tonal" role="alert" data-test="badges-error">{{ getText({ key: "lobby.unavailable" }) }}</VAlert>
      <VBtn class="mt-4" @click="load()">{{ getText({ key: "profile.retry" }) }}</VBtn>
    </template>

    <template v-else>
      <VAlert v-if="!signedIn" type="info" variant="tonal" class="mb-4" data-test="badges-guest">
        {{ getText({ key: "badges.signInHint" }) }}
        <template #append>
          <VBtn variant="outlined" size="small" data-test="badges-sign-in" @click="emit('sign-in')">{{ getText({ key: "account.title" }) }}</VBtn>
        </template>
      </VAlert>
      <p v-else class="text-body-2 mb-3" data-test="badges-count">
        {{ getText({ key: "badges.count", params: { held, total: cards.length } }) }}
      </p>

      <p v-if="cards.length === 0" data-test="badges-empty">{{ getText({ key: "badges.empty" }) }}</p>
      <ul v-else class="badges" data-test="badges-list">
        <BadgeCard v-for="card in cards" :key="card.badge.id" :badge="card.badge" :name="card.name" :description="card.description" :since="card.since" :progress="card.progress" />
      </ul>
    </template>
  </div>
</template>

<style scoped>
.badges {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(260px, 1fr));
  gap: 8px;
  padding: 0;
  margin: 0;
  list-style: none;
}
</style>
