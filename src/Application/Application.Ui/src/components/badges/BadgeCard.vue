<script setup lang="ts">
import { computed } from "vue";
import AchievementConditions from "@/components/badges/AchievementConditions.vue";
import GameIcon from "@/components/game/GameIcon.vue";
import { conditionsOf, isOneLife, type ConditionProgress } from "@/game/achievements";
import { BADGE_RARITY_COLORS, type BadgeView } from "@/game/badges";
import { getText } from "@/helpers";

/**
 * One badge of the list: its icon, its name, how to earn it, how rare it is, and whether the player holds it. Its icon and the word
 * for its rarity are in the colour of that rarity, as the badge is next to a name. Shows what it is given.
 */
const props = defineProps<{
  badge: BadgeView;
  name: string;
  description: string;
  /** The day the player unlocked it, already written for the language of the site; null when not held or not known. */
  since: string | null;
  /** How far the player is in each condition (`conditionProgress`); left out for a guest, whose progress is not known. */
  progress?: ConditionProgress[] | null;
}>();

/** It asks for more than one thing, or for all of it in one life: the card lists the conditions instead of leaving it to the description alone. */
const listsConditions = computed(() => conditionsOf(props.badge).length > 1 || isOneLife(props.badge));
const conditions = computed(() => props.progress ?? conditionsOf(props.badge).map(({ stat, threshold }) => ({ stat, threshold, value: null, percent: null, met: false })));
/** One thing over all lives that the player has not got yet: a bar says how far it is. */
const single = computed(() => (!listsConditions.value && !props.badge.held && props.progress?.length === 1 ? props.progress[0] : null));

const state = computed(() => getText({ key: props.badge.worn ? "badges.worn" : props.badge.held ? "badges.held" : "badges.locked" }));
const color = computed(() => BADGE_RARITY_COLORS[props.badge.rarity]);
const rarityName = computed(() => getText({ key: `badges.rarity.${props.badge.rarity}` }));
const unique = computed(() => props.badge.rarity === "unique");
const rarity = computed(() => {
  if (props.badge.share === null) return null;
  if (props.badge.share === 0) return getText({ key: "badges.nobody" });
  // A unique one has a single holder: a share of the players would say nothing.
  return unique.value ? getText({ key: "badges.oneHolder" }) : getText({ key: "badges.share", params: { percent: props.badge.share } });
});
/** What makes a unique one unique: kept by the first to get there, or passed on to whoever beats the record. */
const uniqueRule = computed(() => (unique.value ? getText({ key: props.badge.title ? "badges.uniqueTitle" : "badges.uniqueFirst" }) : null));
</script>

<template>
  <li
    class="badge"
    :class="{ held: badge.held, locked: !badge.held, worn: badge.worn, unique }"
    :style="{ '--badge-rarity': color }"
    :data-test="`badge-${badge.id}`"
    :data-held="badge.held"
    :data-rarity="badge.rarity"
  >
    <span class="icon"><GameIcon :name="badge.icon" :size="40" /></span>
    <div class="body">
      <div class="title">
        <span class="name">{{ name }}</span>
        <span class="state" :title="badge.worn ? getText({ key: 'badges.wornHint' }) : undefined" data-test="badge-state">
          <VIcon size="14" aria-hidden="true">{{ badge.held ? "mdi-check-circle" : "mdi-lock" }}</VIcon>
          {{ state }}
        </span>
      </div>
      <div class="text-body-2">{{ description }}</div>
      <AchievementConditions v-if="listsConditions" :conditions="conditions" :one-life="isOneLife(badge)" :unlocked="badge.held" :show-progress="progress != null" />
      <div v-else-if="single && single.percent !== null" data-test="badge-progress">
        <VProgressLinear :model-value="single.percent" height="4" color="primary" class="my-1" :aria-label="name" />
        <div class="text-caption">{{ getText({ key: "profile.progress", params: { value: Math.min(single.value ?? 0, single.threshold), threshold: single.threshold } }) }}</div>
      </div>
      <div class="text-caption rarity" data-test="badge-rarity">
        <span class="rarity-name" data-test="badge-rarity-name">{{ rarityName }}</span>
        <template v-if="rarity"> · {{ rarity }}</template>
      </div>
      <div v-if="uniqueRule" class="text-caption unique-rule" data-test="badge-unique-rule">{{ uniqueRule }}</div>
      <div v-if="since" class="text-caption" data-test="badge-since">{{ getText({ key: "badges.heldSince", params: { date: since } }) }}</div>
    </div>
  </li>
</template>

<style scoped>
.badge {
  display: flex;
  gap: 12px;
  padding: 10px 12px;
  border: 1px solid currentColor;
  border-radius: 4px;
}
.badge.locked {
  border-style: dashed;
  opacity: 0.55;
}
.badge.worn {
  border-color: var(--snake-amber);
  box-shadow: inset 0 0 0 1px var(--snake-amber);
}
.badge.unique {
  border-color: var(--badge-rarity);
  border-width: 2px;
}
.unique-rule {
  font-style: italic;
  opacity: 0.85;
}
.icon {
  display: inline-flex;
  flex: none;
  align-items: flex-start;
}
.icon,
.rarity-name {
  color: var(--badge-rarity);
}
.rarity-name {
  font-weight: 600;
}
.body {
  flex: 1;
  min-width: 0;
}
.title {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 8px;
}
.name {
  font-weight: 600;
}
.state {
  display: inline-flex;
  flex: none;
  gap: 4px;
  align-items: center;
  font-size: 0.7rem;
  text-transform: uppercase;
  white-space: nowrap;
}
.badge.held .state {
  color: var(--snake-amber);
}
.rarity {
  margin-top: 4px;
  opacity: 0.85;
}
</style>
