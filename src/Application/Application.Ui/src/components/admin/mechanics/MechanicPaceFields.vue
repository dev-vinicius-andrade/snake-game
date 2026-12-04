<script setup lang="ts">
import { fieldProblem, type RuleLimits, type RuleMechanic } from "@/game/ruleMechanics";
import { getText } from "@/helpers";

type Pace = Pick<RuleMechanic, "trigger" | "chance" | "cooldownSeconds" | "mostPerLife" | "everySeconds">;
type PaceNumber = "cooldownSeconds" | "mostPerLife" | "everySeconds";

/** The pace of a rule: its chance, cooldown and most per life, and how often a Tick rule runs, each with its problems of the check. */
const props = defineProps<{ rule: Pace; limits: RuleLimits; problems: Record<string, string[]> }>();
const emit = defineEmits<{ (event: "update", patch: Partial<Pace>): void }>();

const problemOf = (path: string) => fieldProblem(props.problems, path);

/** A number field; an empty or bad entry is left as it was. */
function setNumber(key: PaceNumber, raw: unknown) {
  const value = Number(raw);
  if (raw !== "" && raw !== null && Number.isFinite(value)) emit("update", { [key]: value });
}
</script>

<template>
  <div class="pace-fields">
    <VSlider
      :model-value="rule.chance"
      :min="0"
      :max="1"
      :step="0.05"
      density="compact"
      thumb-label
      :label="getText({ key: 'admin.mechanics.chance' })"
      :hint="getText({ key: 'admin.mechanics.chanceHint' })"
      persistent-hint
      :error-messages="problemOf('chance') ?? []"
      data-test="mechanic-chance"
      @update:model-value="(value: number) => emit('update', { chance: value })"
    />
    <VTextField
      :model-value="rule.cooldownSeconds"
      type="number"
      min="0"
      :max="limits.maxCooldownSeconds"
      density="compact"
      :label="getText({ key: 'admin.mechanics.cooldown' })"
      :hint="getText({ key: 'admin.mechanics.cooldownHint', params: { max: limits.maxCooldownSeconds } })"
      persistent-hint
      :error-messages="problemOf('cooldownSeconds') ?? []"
      data-test="mechanic-cooldown"
      @update:model-value="(value: unknown) => setNumber('cooldownSeconds', value)"
    />
    <VTextField
      :model-value="rule.mostPerLife"
      type="number"
      min="1"
      :max="limits.maxPerLife"
      density="compact"
      :label="getText({ key: 'admin.mechanics.mostPerLife' })"
      :hint="getText({ key: 'admin.mechanics.mostPerLifeHint', params: { max: limits.maxPerLife } })"
      persistent-hint
      :error-messages="problemOf('mostPerLife') ?? []"
      data-test="mechanic-most-per-life"
      @update:model-value="(value: unknown) => setNumber('mostPerLife', value)"
    />
    <VTextField
      v-if="rule.trigger === 'Tick'"
      :model-value="rule.everySeconds ?? ''"
      type="number"
      :min="limits.minEverySeconds"
      :max="limits.maxEverySeconds"
      density="compact"
      :label="getText({ key: 'admin.mechanics.everySeconds' })"
      :hint="getText({ key: 'admin.mechanics.everySecondsHint', params: { min: limits.minEverySeconds, max: limits.maxEverySeconds } })"
      persistent-hint
      :error-messages="problemOf('everySeconds') ?? []"
      data-test="mechanic-every"
      @update:model-value="(value: unknown) => setNumber('everySeconds', value)"
    />
  </div>
</template>

<style scoped>
.pace-fields {
  display: grid;
  gap: 12px;
}
</style>
