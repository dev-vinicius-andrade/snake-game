<script setup lang="ts">
import { computed } from "vue";
import { CONDITION_OPS, OP_SYMBOLS, withField, yesNoOf, yesNoRow, type ConditionField, type ConditionOp, type ConditionRow, type ConditionValue } from "@/game/conditionBuilder";
import { getText } from "@/helpers";
import ConditionFieldSelect from "./ConditionFieldSelect.vue";
import ConditionValuePicker from "./ConditionValuePicker.vue";

/**
 * One row of the condition: [field] [operator] [value] [remove]. A yes/no field reads "is [yes/no]". A row whose field the trigger does not offer
 * is marked, and the check's problems about the row show on it.
 */
const props = defineProps<{ row: ConditionRow; fields: ConditionField[]; unknown: boolean; problems?: string[]; testKey: string }>();
const emit = defineEmits<{ (event: "update", row: ConditionRow): void; (event: "remove"): void }>();

const field = computed(() => props.fields.find((entry) => entry.name === props.row.field));
const yesNo = computed(() => (field.value?.kind === "yesNo" ? yesNoOf(props.row) : null));
const opItems = CONDITION_OPS.map((op) => ({ value: op, title: OP_SYMBOLS[op] }));
const yesNoItems = computed(() => [
  { value: true, title: getText({ key: "admin.mechanics.builder.yes" }) },
  { value: false, title: getText({ key: "admin.mechanics.builder.no" }) },
]);
const fieldError = computed(() => [
  ...(props.unknown ? [getText({ key: "admin.mechanics.builder.unknownField" })] : []),
  ...(props.problems ?? []),
]);

const setField = (next: ConditionField) => emit("update", withField(props.row, next, field.value));
const setOp = (op: ConditionOp) => emit("update", { ...props.row, op });
const setValue = (value: ConditionValue) => emit("update", { ...props.row, value });
const setYesNo = (yes: boolean) => emit("update", yesNoRow(props.row.field, yes));
</script>

<template>
  <div class="condition-row" :class="{ 'condition-row--marked': fieldError.length > 0 }" :data-test="`condition-row-${testKey}`">
    <ConditionFieldSelect :name="row.field" :fields="fields" :label="getText({ key: 'admin.mechanics.builder.field' })" :error="fieldError" @update="setField" />
    <template v-if="yesNo !== null">
      <span class="condition-is">{{ getText({ key: "admin.mechanics.builder.is" }) }}</span>
      <VSelect
        :model-value="yesNo"
        :items="yesNoItems"
        item-title="title"
        item-value="value"
        density="compact"
        hide-details
        class="condition-yes-no"
        :label="getText({ key: 'admin.mechanics.builder.value' })"
        data-field="condition-yes-no"
        @update:model-value="setYesNo"
      />
    </template>
    <template v-else>
      <VSelect
        :model-value="row.op"
        :items="opItems"
        item-title="title"
        item-value="value"
        density="compact"
        hide-details
        class="condition-op"
        :label="getText({ key: 'admin.mechanics.builder.operator' })"
        data-field="condition-op"
        @update:model-value="setOp"
      />
      <ConditionValuePicker :value="row.value" :fields="fields" :label="getText({ key: 'admin.mechanics.builder.value' })" @update="setValue" />
    </template>
    <VBtn
      icon="mdi-close"
      size="small"
      variant="text"
      :aria-label="getText({ key: 'admin.mechanics.builder.removeCondition' })"
      :title="getText({ key: 'admin.mechanics.builder.removeCondition' })"
      :data-test="`condition-remove-${testKey}`"
      @click="emit('remove')"
    />
  </div>
</template>

<style scoped>
/* Field, operator, value and remove side by side; they wrap onto more lines as the column narrows. */
.condition-row {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  gap: 8px;
}
.condition-row > :first-child {
  flex: 2 1 160px;
  min-width: 0;
}
.condition-op {
  flex: 0 0 88px;
}
.condition-row > .value-picker,
.condition-row > .condition-yes-no {
  flex: 2 1 180px;
}
.condition-is {
  align-self: center;
  opacity: 0.8;
}
</style>
