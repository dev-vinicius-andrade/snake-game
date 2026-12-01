<script setup lang="ts">
import { computed } from "vue";
import { TIME_STATS, formatPlayTime, type ConditionProgress } from "@/game/achievements";
import { getText } from "@/helpers";

/**
 * What an achievement asks for when it is more than one thing: each condition in words (never a stat key), and, over all lives, how far the player is in each.
 * For a one-life achievement it says the conditions must all be met in the same life, and shows no progress: the best single life is not kept, so it would be a guess.
 * Shows what it is given: the badges page, the own profile and the page of any player use it.
 */
const props = defineProps<{
  conditions: ConditionProgress[];
  /** Every condition must be met in the same single life. */
  oneLife: boolean;
  /** The player has the achievement: every condition counts as done. */
  unlocked: boolean;
  /** Whether to show how far the player is (a guest has no stats to show). */
  showProgress: boolean;
}>();

/** A value of a stat in words: a time as hours and minutes, anything else as a number. */
function valueText(stat: string, value: number): string {
  if (!TIME_STATS.includes(stat)) return String(value);
  const { hours, minutes, seconds } = formatPlayTime(value);
  if (hours > 0) return getText({ key: "profile.time.hoursMinutes", params: { hours, minutes } });
  if (minutes > 0) return getText({ key: "profile.time.minutes", params: { minutes } });
  return getText({ key: "profile.time.seconds", params: { seconds } });
}

const rows = computed(() =>
  props.conditions.map((condition) => ({
    key: condition.stat,
    label: getText({ key: "profile.conditions.atLeast", params: { stat: getText({ key: `profile.stats.${condition.stat}` }), value: valueText(condition.stat, condition.threshold) } }),
    met: props.unlocked || condition.met,
    // Only over all lives, and not once it is unlocked (everything is done then).
    percent: props.showProgress && !props.oneLife && !props.unlocked ? condition.percent : null,
    done: props.showProgress && !props.oneLife && !props.unlocked && condition.value !== null ? `${valueText(condition.stat, Math.min(condition.value, condition.threshold))}` : null,
  }))
);
</script>

<template>
  <div class="conditions" data-test="conditions">
    <div class="text-caption head">{{ getText({ key: "profile.conditions.allOf" }) }}</div>
    <ul>
      <li v-for="row in rows" :key="row.key" :class="{ met: row.met }" :data-test="`condition-${row.key}`" :data-met="row.met">
        <VIcon size="14" aria-hidden="true">{{ row.met ? "mdi-check-circle" : "mdi-circle-outline" }}</VIcon>
        <span class="label">{{ row.label }}</span>
        <span v-if="row.done !== null && !row.met" class="text-caption done" data-test="condition-done">({{ row.done }})</span>
        <VProgressLinear v-if="row.percent !== null && !row.met" :model-value="row.percent" height="4" color="primary" class="bar" :aria-label="row.label" />
      </li>
    </ul>
    <div v-if="oneLife" class="text-caption same-life" data-test="conditions-same-life">
      {{ getText({ key: "profile.conditions.sameLife" }) }}
      <template v-if="showProgress && !unlocked"> {{ getText({ key: "profile.conditions.sameLifeUnknown" }) }}</template>
    </div>
  </div>
</template>

<style scoped>
ul {
  padding: 0;
  margin: 2px 0;
  list-style: none;
}
li {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  align-items: center;
  font-size: 0.85rem;
}
li.met {
  color: var(--snake-amber);
}
.bar {
  flex-basis: 100%;
}
.head,
.same-life {
  opacity: 0.85;
}
.same-life {
  font-style: italic;
}
.done {
  opacity: 0.8;
}
</style>
