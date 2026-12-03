<script setup lang="ts">
import type { FormulaInput } from "@/composables/useGameSettings";
import { parseNumber } from "@/game/rulesView";
import { getText } from "@/helpers";

/** One number field per input of a formula and what the formula gives for them. */
defineProps<{
  inputs: readonly FormulaInput[];
  values: Record<string, number>;
  output: number | null;
  labelOf: (input: FormulaInput) => string;
}>();

const emit = defineEmits<{ (event: "input", name: string, value: number | null): void }>();
</script>

<template>
  <div class="formula-calculator" data-test="formula-calculator">
    <VTextField
      v-for="input in inputs"
      :key="input.name"
      :model-value="String(values[input.name] ?? input.example)"
      type="number"
      :min="input.min"
      :max="input.max"
      step="any"
      :label="input.name"
      :title="labelOf(input)"
      density="compact"
      hide-details
      class="formula-input"
      :data-input="input.name"
      @update:model-value="emit('input', input.name, parseNumber($event))"
    />
    <div class="formula-output" role="status" data-test="formula-output">
      <span class="text-medium-emphasis">{{ getText({ key: "admin.rules.formula.result" }) }}</span>
      <code>{{ output ?? "–" }}</code>
    </div>
  </div>
</template>

<style scoped>
.formula-calculator {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  align-items: center;
}

.formula-input {
  flex: 0 1 120px;
  min-width: 96px;
}

.formula-input :deep(input) {
  font-family: monospace;
}

.formula-output {
  display: flex;
  gap: 6px;
  align-items: baseline;
}
</style>
