<script setup lang="ts">
import { computed } from "vue";
import { amountRange, defaultAmount, type AreaEffectKind, type CustomEventEffect, type CustomEventLimits, type CustomEventLook } from "@/game/customEventForm";
import { getText } from "@/helpers";

/**
 * One effect of a custom event: when in the event it is on, and the numbers of its block (marked strikes, food rain or an area effect).
 * Every change is sent up as a new effect.
 */
const props = defineProps<{
  effect: CustomEventEffect;
  index: number;
  durationSeconds: number;
  limits: CustomEventLimits;
  kinds: AreaEffectKind[];
  looks: CustomEventLook[];
}>();
const emit = defineEmits<{ (event: "update", value: CustomEventEffect): void; (event: "remove"): void }>();

function set<Key extends keyof CustomEventEffect>(key: Key, value: CustomEventEffect[Key]) {
  emit("update", { ...props.effect, [key]: value });
}

/** A number field; an empty or bad entry is left as it was. */
function setNumber(key: "fromSecond" | "count" | "strikeRadius" | "warningMilliseconds" | "aimedShare" | "perSecond" | "valueFactor" | "amount", raw: unknown) {
  const value = Number(raw);
  if (raw !== "" && Number.isFinite(value)) set(key, value);
}

function setEnd(raw: unknown) {
  const value = Number(raw);
  set("toSecond", raw === "" || raw === null || !Number.isFinite(value) ? null : value);
}

const kind = computed(() => props.kinds.find((entry) => entry.effect === props.effect.effect));
const range = computed(() => amountRange(kind.value));

function setKind(effect: string | null) {
  const picked = props.kinds.find((entry) => entry.effect === effect);
  emit("update", { ...props.effect, effect, amount: picked ? defaultAmount(picked) : 0 });
}

const lookItems = computed(() => props.looks.map((look) => ({ value: look, title: getText({ key: `adminEvents.looks.${look}` }) })));
</script>

<template>
  <div class="effect-card" :data-test="`event-effect-${index}`" :data-block="effect.block">
    <div class="effect-head">
      <strong>{{ index + 1 }}. {{ getText({ key: `adminEvents.blocks.${effect.block}` }) }}</strong>
      <VChip v-if="effect.block === 'Strikes' && effect.headsToo" size="x-small" label color="error" class="ml-2">{{ getText({ key: "adminEvents.dangerous" }) }}</VChip>
      <VSpacer />
      <VBtn size="x-small" variant="text" color="error" :data-test="`event-effect-remove-${index}`" @click="emit('remove')">{{ getText({ key: "adminEvents.removeEffect" }) }}</VBtn>
    </div>
    <p class="effect-help">{{ getText({ key: `adminEvents.blockHints.${effect.block}` }) }}</p>

    <div class="field-grid">
      <VTextField
        :model-value="effect.fromSecond"
        type="number"
        min="0"
        :max="durationSeconds - 1"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.fromSecond' })"
        @update:model-value="(value: unknown) => setNumber('fromSecond', value)"
      />
      <VTextField
        :model-value="effect.toSecond ?? ''"
        type="number"
        min="1"
        :max="durationSeconds"
        density="compact"
        hide-details
        :placeholder="getText({ key: 'adminEvents.toEnd' })"
        persistent-placeholder
        :label="getText({ key: 'adminEvents.toSecond' })"
        @update:model-value="setEnd"
      />
    </div>

    <div v-if="effect.block === 'Strikes'" class="field-grid">
      <VTextField
        :model-value="effect.count"
        type="number"
        min="1"
        :max="limits.maxStrikesPerEvent"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.count' })"
        @update:model-value="(value: unknown) => setNumber('count', value)"
      />
      <VTextField
        :model-value="effect.strikeRadius"
        type="number"
        :min="limits.minStrikeRadius"
        :max="limits.maxStrikeRadius"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.strikeRadius' })"
        @update:model-value="(value: unknown) => setNumber('strikeRadius', value)"
      />
      <VTextField
        :model-value="effect.warningMilliseconds"
        type="number"
        :min="limits.minStrikeWarningMilliseconds"
        :max="limits.maxStrikeWarningMilliseconds"
        step="100"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.strikeWarning' })"
        @update:model-value="(value: unknown) => setNumber('warningMilliseconds', value)"
      />
      <VTextField
        :model-value="effect.aimedShare"
        type="number"
        min="0"
        max="1"
        step="0.05"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.aimedShare' })"
        @update:model-value="(value: unknown) => setNumber('aimedShare', value)"
      />
      <VSelect
        :model-value="effect.look"
        :items="lookItems"
        item-title="title"
        item-value="value"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.look' })"
        @update:model-value="(value: CustomEventLook) => set('look', value)"
      />
      <VSwitch
        :model-value="effect.headsToo"
        color="error"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.headsToo' })"
        :data-test="`event-effect-heads-${index}`"
        @update:model-value="(value: unknown) => set('headsToo', value === true)"
      />
    </div>
    <p v-if="effect.block === 'Strikes'" class="effect-help">{{ getText({ key: "adminEvents.headsTooHint" }) }}</p>

    <div v-if="effect.block === 'FoodRain'" class="field-grid">
      <VTextField
        :model-value="effect.perSecond"
        type="number"
        :min="limits.minFoodPerSecond"
        :max="limits.maxFoodPerSecond"
        step="0.5"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.perSecond' })"
        @update:model-value="(value: unknown) => setNumber('perSecond', value)"
      />
      <VTextField
        :model-value="effect.valueFactor"
        type="number"
        min="1"
        :max="limits.maxFoodValue"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.valueFactor' })"
        @update:model-value="(value: unknown) => setNumber('valueFactor', value)"
      />
    </div>

    <div v-if="effect.block === 'AreaEffect'" class="field-grid">
      <VSelect
        :model-value="effect.effect ?? null"
        :items="kinds.map((entry) => entry.effect)"
        density="compact"
        hide-details
        :label="getText({ key: 'adminEvents.areaEffect' })"
        :data-test="`event-effect-kind-${index}`"
        @update:model-value="setKind"
      />
      <VTextField
        v-if="range"
        :model-value="effect.amount"
        type="number"
        :min="range.min"
        :max="range.max"
        :step="range.step"
        density="compact"
        :hint="getText({ key: 'adminEvents.amountRange', params: { min: range.min, max: range.max } })"
        persistent-hint
        :label="getText({ key: 'adminEvents.amount' })"
        @update:model-value="(value: unknown) => setNumber('amount', value)"
      />
      <p v-else-if="kind" class="effect-help">{{ getText({ key: "adminEvents.switchEffect" }) }}</p>
    </div>
  </div>
</template>

<style scoped>
.effect-card {
  margin-top: 10px;
  padding: 8px 12px 12px;
  border: 1px solid var(--snake-line, currentColor);
}
.effect-head {
  display: flex;
  align-items: center;
}
.effect-help {
  margin: 2px 0 4px;
  font-size: 12px;
  opacity: 0.65;
}
.field-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(160px, 1fr));
  gap: 8px;
  align-items: center;
  margin-top: 8px;
}
</style>
