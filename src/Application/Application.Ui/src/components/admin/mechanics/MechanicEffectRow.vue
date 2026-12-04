<script setup lang="ts">
import { computed } from "vue";
import RuleFormulaField from "@/components/admin/rules/RuleFormulaField.vue";
import type { EvaluateAnswer, EvaluateRequest, FormulaInput } from "@/composables/useGameSettings";
import type { ConditionField } from "@/game/conditionBuilder";
import {
  effectFieldsOf,
  fieldKindOf,
  fieldProblem,
  formulaSettingOf,
  withEffectName,
  type ExpressionField,
  type RuleEffect,
  type RuleMechanicOptions,
  type SwitchField,
} from "@/game/ruleMechanics";
import { getText } from "@/helpers";
import { effectLabel, fieldLabel, powerUpLabel, targetLabel } from "./labels";
import MechanicAmountField from "./MechanicAmountField.vue";

/**
 * One effect of a rule: which effect, on which snake, and only the fields that effect lists (numbers as formulas over the trigger's inputs,
 * on/off as switches, the power-up as a select). The amount uses the condition builder's value picker (a number, or a number times a field),
 * or an expression for an advanced one. Every change is sent up as a new effect.
 */
const props = defineProps<{
  effect: RuleEffect;
  index: number;
  options: RuleMechanicOptions;
  inputs: FormulaInput[];
  /** The fields the amount's picker offers: the trigger's inputs and the game settings. */
  fields: ConditionField[];
  problems: Record<string, string[]>;
  canRemove: boolean;
  evaluate: (request: EvaluateRequest) => Promise<EvaluateAnswer | null>;
}>();
const emit = defineEmits<{ (event: "update", value: RuleEffect): void; (event: "remove"): void }>();

const path = (field: string) => `effects[${props.index}]${field ? `.${field}` : ""}`;
const problemOf = (field: string) => fieldProblem(props.problems, path(field));

const fields = computed(() => effectFieldsOf(props.effect.effect, props.options));
const expressionFields = computed(() => fields.value.filter((field) => fieldKindOf(field) === "expression") as ExpressionField[]);
const switchFields = computed(() => fields.value.filter((field) => fieldKindOf(field) === "switch") as SwitchField[]);
const hasKind = computed(() => fields.value.includes("kind"));

const effectItems = computed(() => props.options.effects.map((entry) => ({ value: entry.name, title: effectLabel(entry.name) })));
const targetItems = computed(() => props.options.targets.map((target) => ({ value: target, title: targetLabel(target) })));
const kindItems = computed(() => props.options.powerUpKinds.map((kind) => ({ value: kind, title: powerUpLabel(kind) })));

const settingOf = (field: string) => formulaSettingOf(path(field), fieldLabel(field), props.inputs, props.options.settingInputs);

function set(patch: Partial<RuleEffect>) {
  emit("update", { ...props.effect, ...patch });
}

function setEffect(name: string | null) {
  if (name) emit("update", withEffectName(props.effect, name, props.options));
}
</script>

<template>
  <div class="effect-card" :data-test="`mechanic-effect-${index}`" :data-effect="effect.effect">
    <div class="effect-head">
      <strong>{{ index + 1 }}. {{ effectLabel(effect.effect) }}</strong>
      <VSpacer />
      <VBtn size="x-small" variant="text" color="error" :disabled="!canRemove" :data-test="`mechanic-effect-remove-${index}`" @click="emit('remove')">
        {{ getText({ key: "admin.mechanics.removeEffect" }) }}
      </VBtn>
    </div>
    <div v-if="problemOf('')" class="text-error text-caption" role="alert">{{ problemOf("") }}</div>

    <div class="field-grid">
      <VSelect
        :model-value="effect.effect"
        :items="effectItems"
        item-title="title"
        item-value="value"
        density="compact"
        :label="getText({ key: 'admin.mechanics.effect' })"
        :error-messages="problemOf('effect') ?? []"
        data-field="effect"
        @update:model-value="setEffect"
      />
      <VSelect
        :model-value="effect.target"
        :items="targetItems"
        item-title="title"
        item-value="value"
        density="compact"
        :label="getText({ key: 'admin.mechanics.target' })"
        :error-messages="problemOf('target') ?? []"
        data-field="target"
        @update:model-value="(value: string) => set({ target: value })"
      />
      <VSelect
        v-if="hasKind"
        :model-value="effect.kind"
        :items="kindItems"
        item-title="title"
        item-value="value"
        density="compact"
        :label="fieldLabel('kind')"
        :error-messages="problemOf('kind') ?? []"
        data-field="kind"
        @update:model-value="(value: string) => set({ kind: value })"
      />
      <VSwitch
        v-for="field in switchFields"
        :key="field"
        :model-value="effect[field]"
        color="primary"
        density="compact"
        :label="fieldLabel(field)"
        :error-messages="problemOf(field) ?? []"
        :data-field="field"
        @update:model-value="(value: unknown) => set({ [field]: value === true })"
      />
    </div>

    <div v-for="field in expressionFields" :key="field" class="effect-formula" :data-field="field">
      <MechanicAmountField
        v-if="field === 'amount'"
        :value="effect.amount ?? ''"
        :label="fieldLabel(field)"
        :fields="fields"
        :setting="settingOf(field)"
        :error="problemOf(field)"
        :evaluate="evaluate"
        @update="(value: string) => set({ amount: value })"
      />
      <RuleFormulaField v-else :setting="settingOf(field)" :label="fieldLabel(field)" :value="effect[field] ?? ''" :error="problemOf(field)" :evaluate="evaluate" @update="(value: string) => set({ [field]: value })" />
    </div>
  </div>
</template>

<style scoped>
.effect-card {
  margin-top: 8px;
  padding: 8px 12px;
  border: 1px solid var(--snake-line, currentColor);
}
.effect-head {
  display: flex;
  align-items: center;
}
.field-grid {
  display: grid;
  /* Two fixed columns in the 560px dialog, one on narrow screens: the count does not jump per effect kind (F28). */
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 8px;
  align-items: center;
  margin-top: 8px;
}
@media (max-width: 480px) {
  .field-grid {
    grid-template-columns: minmax(0, 1fr);
  }
}
.effect-formula {
  margin-top: 8px;
}
</style>
