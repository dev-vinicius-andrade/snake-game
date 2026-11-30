<script setup lang="ts">
import { computed } from "vue";
import GameIcon from "@/components/game/GameIcon.vue";
import type { BadgeView } from "@/game/badges";
import { getText } from "@/helpers";

/** One badge of the list: its icon, its name, how to earn it, how rare it is, and whether the player holds it. Shows what it is given. */
const props = defineProps<{
  badge: BadgeView;
  name: string;
  description: string;
  /** The day the player unlocked it, already written for the language of the site; null when not held or not known. */
  since: string | null;
}>();

const state = computed(() => getText({ key: props.badge.worn ? "badges.worn" : props.badge.held ? "badges.held" : "badges.locked" }));
const rarity = computed(() => {
  if (props.badge.share === null) return null;
  return props.badge.share === 0 ? getText({ key: "badges.nobody" }) : getText({ key: "badges.share", params: { percent: props.badge.share } });
});
</script>

<template>
  <li class="badge" :class="{ held: badge.held, locked: !badge.held, worn: badge.worn }" :data-test="`badge-${badge.id}`" :data-held="badge.held">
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
      <div v-if="rarity" class="text-caption rarity" data-test="badge-rarity">{{ rarity }}</div>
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
.icon {
  display: inline-flex;
  flex: none;
  align-items: flex-start;
}
.badge.held .icon {
  color: var(--snake-amber);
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
