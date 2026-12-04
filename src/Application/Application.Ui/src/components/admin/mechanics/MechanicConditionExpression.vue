<script setup lang="ts">
import RuleFormulaField from "@/components/admin/rules/RuleFormulaField.vue";
import type { EvaluateAnswer, EvaluateRequest, SettingSchema } from "@/composables/useGameSettings";
import type { useConditionBuilder } from "@/composables/useConditionBuilder";
import { getText } from "@/helpers";

/**
 * Under the flow: the condition the builder wrote, in monospace and read only, with "Edit as expression" to change it as text in today's
 * formula editor (its chips, calculator and the server's check). Going back to the builder reads the text again; when the builder cannot show
 * it, it stays an expression and says why.
 */
const props = defineProps<{
  condition: ReturnType<typeof useConditionBuilder>;
  /** The formula field's setting of `when` (its inputs and the settings it may read). */
  setting: SettingSchema;
  error?: string;
  evaluate: (request: EvaluateRequest) => Promise<EvaluateAnswer | null>;
}>();
/** `update`: the expression as it is typed, for the rule's `when`. */
const emit = defineEmits<{ (event: "update", text: string): void }>();

const toBuilder = () => void props.condition.useBuilder();
</script>

<template>
  <div class="condition-expression" data-test="condition-expression">
    <div v-if="condition.mode.value === 'builder'" class="expression-line">
      <span class="text-caption">{{ getText({ key: "admin.mechanics.builder.expression" }) }}</span>
      <code class="expression-text" data-test="condition-expression-text">{{ condition.text.value || getText({ key: "admin.mechanics.builder.alwaysExpression" }) }}</code>
      <VBtn size="small" variant="text" prepend-icon="mdi-code-tags" data-test="condition-edit-as-expression" @click="condition.editAsText">
        {{ getText({ key: "admin.mechanics.builder.editAsExpression" }) }}
      </VBtn>
    </div>
    <template v-else>
      <div class="d-flex align-center flex-wrap ga-2">
        <h3>{{ getText({ key: "admin.mechanics.sectionCondition" }) }}</h3>
        <VSpacer />
        <VBtn size="small" variant="text" prepend-icon="mdi-format-list-checks" data-test="condition-use-builder" @click="toBuilder">
          {{ getText({ key: "admin.mechanics.builder.useBuilder" }) }}
        </VBtn>
      </div>
      <p v-if="condition.cannotShow.value" class="form-help text-warning" role="status" data-test="condition-cannot-show">
        {{ getText({ key: "admin.mechanics.builder.cannotShow" }) }}
      </p>
      <RuleFormulaField :setting="setting" :label="getText({ key: 'admin.mechanics.when' })" :value="condition.text.value" :error="error" :evaluate="evaluate" @update="(text: string) => emit('update', text)" />
    </template>
  </div>
</template>

<style scoped>
.condition-expression {
  margin-top: 12px;
}
.condition-expression h3 {
  margin: 0;
  font-size: 1rem;
}
.expression-line {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
.expression-text {
  flex: 1 1 200px;
  min-width: 0;
  padding: 4px 8px;
  font-family: monospace;
  font-size: 0.8125rem;
  overflow-x: auto;
  white-space: pre;
  border: 1px solid var(--snake-line, currentColor);
}
.form-help {
  margin: 4px 0;
  font-size: 12px;
}
</style>
