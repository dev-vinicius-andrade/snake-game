<script setup lang="ts">
import { computed } from "vue";
import type { useConditionBuilder } from "@/composables/useConditionBuilder";
import { applyEdit, unknownFieldRows, type ConditionEdit, type ConditionField } from "@/game/conditionBuilder";
import { getText } from "@/helpers";
import ConditionGroupBox from "./ConditionGroupBox.vue";

/**
 * The "Only if" column of a rule: the condition's boxes, with the check's problems on their rows (the rest under the box). While the condition
 * is edited as an expression, the column only says so; the expression's editor is under the flow.
 */
const props = defineProps<{
  condition: ReturnType<typeof useConditionBuilder>;
  fields: ConditionField[];
  /** The check's problems about `when`. */
  problems: string[];
}>();

const known = computed(() => new Set(props.fields.map((field) => field.name)));
const unknown = computed(() => unknownFieldRows(props.condition.model.value, (name) => known.value.has(name)));
const placed = computed(() => props.condition.place(props.problems));

function edit(change: ConditionEdit) {
  props.condition.change(applyEdit(props.condition.model.value, change, props.fields));
}
</script>

<template>
  <div data-test="mechanic-condition" :data-mode="condition.mode.value">
    <template v-if="condition.mode.value === 'builder'">
      <ConditionGroupBox :group="condition.model.value" :path="[]" :fields="fields" :unknown="unknown" :row-problems="placed.rows" @edit="edit" />
      <div v-if="placed.rest.length > 0" class="text-error text-caption mt-1" role="alert" data-test="condition-problems">{{ placed.rest.join(" ") }}</div>
    </template>
    <div v-else class="condition-box">
      <h3>{{ getText({ key: "admin.mechanics.builder.onlyIf" }) }}</h3>
      <p class="form-help">{{ getText({ key: "admin.mechanics.builder.textMode" }) }}</p>
    </div>
  </div>
</template>

<style scoped>
.condition-box {
  padding: 8px 12px 12px;
  border: 1px solid var(--snake-line, currentColor);
}
.condition-box h3 {
  margin: 0;
  font-size: 1rem;
}
.form-help {
  margin: 4px 0;
  font-size: 12px;
  opacity: 0.7;
}
</style>
