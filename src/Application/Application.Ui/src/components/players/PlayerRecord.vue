<script setup lang="ts">
import { computed } from "vue";
import AchievementConditions from "@/components/badges/AchievementConditions.vue";
import GameIcon from "@/components/game/GameIcon.vue";
import { useLocale } from "@/composables/useLocale";
import {
  STAT_KEYS,
  TIME_STATS,
  achievementText,
  buildAchievementViews,
  formatPlayTime,
  mergeAchievementTexts,
  sortAchievements,
  type AchievementDefinition,
  type AchievementUnlock,
} from "@/game/achievements";
import { ACHIEVEMENT_TEXTS } from "@/game/achievementTexts";
import { getText } from "@/helpers";

/** The stats of a player and every achievement with how far the player is in it. Shows what it is given: the own profile and any player's page use it. */
const props = defineProps<{
  stats: Record<string, number>;
  achievements: AchievementUnlock[];
  definitions: AchievementDefinition[];
}>();

const { locale } = useLocale();

const views = computed(() => sortAchievements(buildAchievementViews(props.definitions, props.achievements, props.stats)));
const unlockedCount = computed(() => views.value.filter((view) => view.unlocked).length);

function statValue(key: string): string {
  const value = props.stats[key] ?? 0;
  if (!TIME_STATS.includes(key)) return String(value);
  const { hours, minutes, seconds } = formatPlayTime(value);
  if (hours > 0) return getText({ key: "profile.time.hoursMinutes", params: { hours, minutes } });
  if (minutes > 0) return getText({ key: "profile.time.minutes", params: { minutes } });
  return getText({ key: "profile.time.seconds", params: { seconds } });
}

const texts = computed(() => mergeAchievementTexts(ACHIEVEMENT_TEXTS, props.definitions));
function name(id: string) {
  return achievementText(texts.value, locale.value, id).name;
}
function description(id: string) {
  return achievementText(texts.value, locale.value, id).description;
}
</script>

<template>
  <div data-test="player-record">
    <h2 class="text-h6 mb-2">{{ getText({ key: "profile.statsTitle" }) }}</h2>
    <dl class="stats" data-test="stats">
      <div v-for="key in STAT_KEYS" :key="key" class="stat">
        <dt>{{ getText({ key: `profile.stats.${key}` }) }}</dt>
        <dd :data-test="`stat-${key}`">{{ statValue(key) }}</dd>
      </div>
    </dl>

    <h2 class="text-h6 mt-6 mb-1">{{ getText({ key: "profile.achievementsTitle" }) }}</h2>
    <p class="text-caption mb-2">
      {{ getText({ key: "profile.achievementsCount", params: { unlocked: unlockedCount, total: views.length } }) }}
    </p>
    <ul class="achievements" data-test="achievements">
      <li v-for="view in views" :key="view.id" class="achievement" :class="{ locked: !view.unlocked }" :data-test="`achievement-${view.id}`">
        <GameIcon :name="view.icon" :size="36" />
        <div class="body">
          <div class="title">
            {{ name(view.id) }}
            <span class="state">{{ getText({ key: view.unlocked ? "profile.stateUnlocked" : "profile.stateLocked" }) }}</span>
          </div>
          <div class="text-caption">{{ description(view.id) }}</div>
          <AchievementConditions
            v-if="view.conditions.length > 1 || view.oneLife"
            :conditions="view.conditions"
            :one-life="view.oneLife"
            :unlocked="view.unlocked"
            :show-progress="true"
          />
          <template v-else>
            <VProgressLinear
              :model-value="view.percent"
              :color="view.unlocked ? 'success' : 'primary'"
              height="6"
              class="my-1"
              :aria-label="name(view.id)"
            />
            <div class="text-caption">
              {{ getText({ key: "profile.progress", params: { value: Math.min(view.value, view.threshold), threshold: view.threshold } }) }}
            </div>
          </template>
        </div>
      </li>
    </ul>
  </div>
</template>

<style scoped>
.stats {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(150px, 1fr));
  gap: 8px;
  margin: 0;
}
.stat {
  padding: 8px 12px;
  border: 1px solid currentColor;
  border-radius: 4px;
}
.stat dt {
  font-size: 0.8rem;
  opacity: 0.75;
}
.stat dd {
  margin: 0;
  font-size: 1.25rem;
}
.achievements {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(260px, 1fr));
  gap: 8px;
  padding: 0;
  margin: 0;
  list-style: none;
}
.achievement {
  display: flex;
  gap: 12px;
  padding: 10px 12px;
  border: 1px solid currentColor;
  border-radius: 4px;
}
.achievement.locked {
  opacity: 0.6;
}
.body {
  flex: 1;
  min-width: 0;
}
.title {
  display: flex;
  justify-content: space-between;
  gap: 8px;
}
.state {
  font-size: 0.7rem;
  text-transform: uppercase;
  opacity: 0.8;
}
</style>
