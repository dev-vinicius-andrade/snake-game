<script setup lang="ts">
import RuleFormulaField from "@/components/admin/rules/RuleFormulaField.vue";
import type { EvaluateAnswer, EvaluateRequest, SettingSchema } from "@/composables/useGameSettings";
import { useValuePicker } from "@/composables/useConditionBuilder";
import type { ConditionField } from "@/game/conditionBuilder";
import { getText } from "@/helpers";
import ConditionValuePicker from "./ConditionValuePicker.vue";

/**
 * An effect's amount: the condition builder's value picker (a number, or a number times a field), with "Edit as expression" for an advanced
 * amount in today's formula editor. Going back to the picker works only when the text fits it.
 */
const props = defineProps<{
  value: string;
  label: string;
  fields: ConditionField[];
  /** The formula field's setting of this amount (its inputs and the settings it may read). */
  setting: SettingSchema;
  error?: string;
  evaluate: (request: EvaluateRequest) => Promise<EvaluateAnswer | null>;
}>();
const emit = defineEmits<{ (event: "update", text: string): void }>();

const picker = useValuePicker({ get: () => props.value, set: (text) => emit("update", text) });
const toPicker = () => void picker.usePicker();
</script>

<template>
  <div class="amount-field" data-test="mechanic-amount" :data-mode="picker.asExpression.value ? 'text' : 'picker'">
    <template v-if="!picker.asExpression.value">
      <ConditionValuePicker :value="picker.value.value" :fields="fields" :label="label" :error="error ? [error] : []" @update="picker.set" />
      <VBtn size="small" variant="text" prepend-icon="mdi-code-tags" class="align-self-start" data-test="amount-edit-as-expression" @click="picker.editAsText">
        {{ getText({ key: "admin.mechanics.builder.editAsExpression" }) }}
      </VBtn>
    </template>
    <template v-else>
      <VBtn size="small" variant="text" prepend-icon="mdi-format-list-checks" class="align-self-start" data-test="amount-use-picker" @click="toPicker">
        {{ getText({ key: "admin.mechanics.builder.usePicker" }) }}
      </VBtn>
      <p v-if="picker.cannotShow.value" class="form-help text-warning" role="status" data-test="amount-cannot-show">
        {{ getText({ key: "admin.mechanics.builder.cannotShowAmount" }) }}
      </p>
      <RuleFormulaField :setting="setting" :label="label" :value="value" :error="error" :evaluate="evaluate" @update="(text: string) => emit('update', text)" />
    </template>
  </div>
</template>

<style scoped>
.amount-field {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.form-help {
  margin: 4px 0;
  font-size: 12px;
}
</style>
