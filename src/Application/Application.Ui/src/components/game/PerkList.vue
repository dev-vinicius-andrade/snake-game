<script setup lang="ts">
import { shallowRef, watch } from "vue";
import type { CatalogPerk } from "@/composables/usePerkCatalog";
import type { AbilitySnapshot, PowerUpSnapshot } from "@/types/game";
import { perkLabel } from "@/game/perks";
import { cooldownKey, cooldownOf as cooldownFrom, perksKey, type Cooldown } from "@/game/perkList";
import { perkIcon, perkIconOf, perkParams, perkTooltipKey, tierInfo, tierLabel } from "@/game/perkInfo";
import { powerUpsKey, powerUpsShown, type ShownPowerUp } from "@/game/powerUps";
import GameIcon from "@/components/game/GameIcon.vue";
import { getText } from "@/helpers";

const props = defineProps<{
  /** Ids of the perks the snake has, in the order it earned them. */
  perks: string[];
  /** The tier of each of `perks`, in the same order. Missing: the first for all. */
  tiers?: number[];
  /** What each perk is and does. Without it a perk is shown by its id. */
  catalog: CatalogPerk[];
  /** The cooldown perks of the snake, with the time left to recharge and to run out. */
  abilities?: AbilitySnapshot[];
  /** The power-ups a reward gave the snake, with the time each has left. */
  powerUps?: PowerUpSnapshot[];
  /** Extra lives the snake can still be saved with. */
  lives?: number;
}>();

interface Shown {
  id: string;
  icon: string;
  title: string;
  /** One sentence for each thing the perk does. */
  lines: string[];
  /** The roman numeral of the tier, only for a perk that has gone past the first. */
  badge: string;
  /** For a cooldown perk: ready, recharging or on, with the whole seconds left. */
  cooldown: Cooldown | null;
}

function cooldownLine(cooldown: Shown["cooldown"]): string[] {
  if (!cooldown) return [];
  const key = cooldown.state === "ready" ? "game.abilityReady" : cooldown.state === "active" ? "game.abilityActive" : "game.abilityRecharging";
  return [getText({ key, params: { seconds: cooldown.seconds } })];
}

function describe(id: string, index: number): Shown {
  const perk = props.catalog.find((candidate) => candidate.id === id);
  const tier = props.tiers?.[index] ?? 1;
  const cooldown = cooldownFrom(id, props.abilities);
  if (!perk) return { id, icon: perkIcon(""), title: perkLabel(id), lines: [], badge: tier > 1 ? tierLabel(tier) : "", cooldown };
  const { multiplier, nextFoods, nextRewardOnly } = tierInfo(perk, tier);
  const hasTiers = perk.tiers.length > 0;
  return {
    id,
    icon: perkIconOf(perk),
    title: hasTiers ? `${perk.name || perkLabel(id)} ${tierLabel(tier)}` : perk.name || perkLabel(id),
    lines: [
      ...(perk.description?.trim() ? [perk.description.trim()] : []),
      ...perk.effects.map((entry) =>
        getText({
          key: perkTooltipKey(entry.effect, entry.target),
          params: {
            ...perkParams(
              { ...entry, foodsRequired: perk.foodsRequired, cooldownSeconds: perk.cooldownSeconds, durationSeconds: perk.durationSeconds },
              multiplier
            ),
            event: entry.target ? getText({ key: `game.events.${entry.target}` }) : "",
          },
        })
      ),
      ...(nextFoods === null ? [] : [getText({ key: "game.perkNextTier", params: { foods: nextFoods } })]),
      ...(nextRewardOnly ? [getText({ key: "game.perkRewardTier" })] : []),
      ...cooldownLine(cooldown),
    ],
    badge: tier > 1 ? tierLabel(tier) : "",
    cooldown,
  };
}

/**
 * Worked out again only when the perks, a tier, a cooldown's whole seconds or the catalog change. Every snapshot (30 a second) brings
 * new arrays for the same perks, and describing a dozen perks with their tooltips that often is more than a phone can keep up with.
 */
const shown = shallowRef<Shown[]>([]);
watch(
  [() => perksKey(props.perks, props.tiers), () => cooldownKey(props.abilities), () => props.catalog],
  () => {
    shown.value = props.perks.map((id, index) => describe(id, index));
  },
  { immediate: true }
);

interface ShownPowerUpItem extends ShownPowerUp {
  title: string;
  line: string;
}

/** The power-ups, worked out again only when one comes or goes or a whole second goes by. */
const shownPowerUps = shallowRef<ShownPowerUpItem[]>([]);
watch(
  () => powerUpsKey(props.powerUps),
  () => {
    shownPowerUps.value = powerUpsShown(props.powerUps).map((powerUp) => ({
      ...powerUp,
      title: powerUp.nameKey ? getText({ key: powerUp.nameKey }) : powerUp.effect,
      line: getText({ key: "game.powerUpLeft", params: { seconds: powerUp.seconds } }),
    }));
  },
  { immediate: true }
);
</script>

<template>
  <section v-if="shown.length > 0 || shownPowerUps.length > 0 || (lives ?? 0) > 0" class="perk-list" :aria-label="getText({ key: 'game.perks' })">
    <span v-if="(lives ?? 0) > 0" class="lives" role="img" :aria-label="`${getText({ key: 'game.lives' })}: ${lives}`">
      <GameIcon name="game-icons:heart-plus" :size="18" />
      <span class="lives-count" aria-hidden="true">{{ lives }}</span>
    </span>
    <VTooltip v-for="perk in shown" :key="perk.id" location="top">
      <template #activator="{ props: activator }">
        <span
          class="perk"
          :class="perk.cooldown && `perk-${perk.cooldown.state}`"
          tabindex="0"
          :aria-label="`${perk.title}. ${perk.lines.join('. ')}`"
          v-bind="activator"
        >
          <GameIcon :name="perk.icon" :size="18" />
          <span v-if="perk.badge" class="perk-tier" aria-hidden="true">{{ perk.badge }}</span>
          <span v-if="perk.cooldown && perk.cooldown.state !== 'ready'" class="perk-seconds" aria-hidden="true">{{ perk.cooldown.seconds }}</span>
        </span>
      </template>
      <div class="perk-title">{{ perk.title }}</div>
      <div v-for="line in perk.lines" :key="line">{{ line }}</div>
    </VTooltip>
    <VTooltip v-for="powerUp in shownPowerUps" :key="`power-up-${powerUp.effect}`" location="top">
      <template #activator="{ props: activator }">
        <span class="perk perk-active" tabindex="0" data-power-up :aria-label="`${powerUp.title}. ${powerUp.line}`" v-bind="activator">
          <GameIcon :name="powerUp.icon" :size="18" />
          <span class="perk-seconds" aria-hidden="true">{{ powerUp.seconds }}</span>
        </span>
      </template>
      <div class="perk-title">{{ powerUp.title }}</div>
      <div>{{ powerUp.line }}</div>
    </VTooltip>
  </section>
</template>

<style scoped>
/* Bottom centre, inside the BottomDock (which places it, with the life bar above it): the top corners already hold the name, the room code and the ranking. */
.perk-list {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: 4px;
  width: max-content;
  max-width: 100%;
  /* The dock lets touches through; the perks take them back, for their tooltips. */
  pointer-events: auto;
}
.perk-tier {
  position: absolute;
  right: -4px;
  bottom: -6px;
  padding: 0 2px;
  color: #ffd23f;
  font-family: monospace;
  font-size: 9px;
  line-height: 11px;
  background: #1b1405;
  border: 1px solid #b8860b;
}
.perk {
  position: relative;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 28px;
  height: 28px;
  color: #1b1405;
  background: #ffd23f;
  border: 2px solid #b8860b;
  cursor: default;
}
.perk:focus-visible {
  outline: 2px solid #ffffff;
}
.perk-title {
  font-weight: bold;
}
.perk-recharging {
  color: #6b6b6b;
  background: #3a3a3a;
  border-color: #555555;
}
.perk-active {
  background: #7fe9ff;
  border-color: #2a8fa8;
}
.perk-ready {
  border-color: #ffffff;
}
.perk-seconds {
  position: absolute;
  top: -6px;
  left: -4px;
  padding: 0 2px;
  color: #ffffff;
  font-family: monospace;
  font-size: 9px;
  line-height: 11px;
  background: #0b0d17;
  border: 1px solid #555555;
}
.lives {
  position: relative;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 28px;
  height: 28px;
  color: #ffffff;
  background: #c0392b;
  border: 2px solid #7b241c;
}
.lives-count {
  position: absolute;
  right: -4px;
  bottom: -6px;
  padding: 0 2px;
  color: #ffffff;
  font-family: monospace;
  font-size: 9px;
  line-height: 11px;
  background: #1b0505;
  border: 1px solid #7b241c;
}
</style>
