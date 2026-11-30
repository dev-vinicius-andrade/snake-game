<script setup lang="ts">
import { computed, onMounted } from "vue";
import GameIcon from "@/components/game/GameIcon.vue";
import { useBadgeRarities } from "@/composables/useBadgeRarities";
import { useLocale } from "@/composables/useLocale";
import { useProfile } from "@/composables/useProfile";
import { badgeLabel, mergeAchievementTexts } from "@/game/achievements";
import { ACHIEVEMENT_TEXTS } from "@/game/achievementTexts";
import { BADGE_RARITY_COLORS } from "@/game/badges";
import { getText } from "@/helpers";

/**
 * The badge next to the name of a player: the icon of an achievement, which says its name and what it is for when pointed at (and to a
 * screen reader). Its colour is how rare it is. Without an icon it still takes its place, so the names of a list stay in line.
 */
const props = defineProps<{ icon?: string | null; id?: string | null; size?: number }>();

const { locale } = useLocale();
const catalog = useProfile();
const rarities = useBadgeRarities();
// Both lists are cached for the page, so asking again is free; a failure just leaves the badge without its words or its colour.
onMounted(() => {
  if (!props.id) return;
  void catalog.loadDefinitions().catch(() => undefined);
  void rarities.load();
});

const rarity = computed(() => (props.icon ? rarities.rarityOf(props.id) : null));
const color = computed(() => (rarity.value ? BADGE_RARITY_COLORS[rarity.value] : undefined));

const pixels = computed(() => `${props.size ?? 16}px`);
const label = computed(() => {
  if (!props.icon || !props.id) return null;
  const words = badgeLabel(mergeAchievementTexts(ACHIEVEMENT_TEXTS, catalog.definitions.value), locale.value, props.id);
  return rarity.value ? `${words} (${getText({ key: `badges.rarity.${rarity.value}` })})` : words;
});
</script>

<template>
  <span
    v-if="icon"
    class="player-badge"
    :style="color ? { color } : undefined"
    :title="label ?? undefined"
    :aria-label="label ?? undefined"
    :role="label ? 'img' : undefined"
    :data-rarity="rarity ?? undefined"
    data-test="player-badge"
  >
    <GameIcon :name="icon" :size="size ?? 16" />
  </span>
  <span v-else class="player-badge" aria-hidden="true" data-test="player-badge-none" />
</template>

<style scoped>
.player-badge {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: v-bind(pixels);
  height: v-bind(pixels);
  margin-right: 6px;
  color: var(--snake-amber);
  vertical-align: -0.2em;
}
.player-badge[title] {
  cursor: help;
}
</style>
