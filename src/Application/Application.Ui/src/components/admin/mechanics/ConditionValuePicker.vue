<script setup lang="ts">
import { computed } from "vue";
import { withValueKind, type ConditionField, type ConditionValue } from "@/game/conditionBuilder";
import { parseNumber } from "@/game/rulesView";
import { getText } from "@/helpers";
import ConditionFieldSelect from "./ConditionFieldSelect.vue";

/**
 * A value of the builder: a number, or, through the small toggle, a number times a field ("2 × My mass"; 1 × a field is the field alone). Used by
 * the rows of the condition and by an effect's amount. A number field left empty or not a number changes nothing.
 */
const props = defineProps<{ value: ConditionValue | null; fields: ConditionField[]; label: string; error?: string[] }>();
const emit = defineEmits<{ (event: "update", value: ConditionValue): void }>();

const kind = computed(() => props.value?.kind ?? "number");
const number = computed(() => (props.value?.kind === "number" ? props.value.n : props.value?.kind === "field" ? props.value.factor : ""));

function setKind(next: ConditionValue["kind"] | null) {
  if (next && next !== kind.value) emit("update", withValueKind(props.value, next, props.fields));
}

function setNumber(raw: unknown) {
  const n = parseNumber(raw);
  if (n === null) return;
  emit("update", props.value?.kind === "field" ? { ...props.value, factor: n } : { kind: "number", n });
}

function setField(field: ConditionField) {
  if (props.value?.kind === "field") emit("update", { ...props.value, name: field.name });
}
</script>

<template>
  <div class="value-picker" data-test="value-picker" :data-kind="kind">
    <VBtnToggle
      :model-value="kind"
      mandatory
      density="compact"
      variant="outlined"
      divided
      :aria-label="getText({ key: 'admin.mechanics.builder.valueKind' })"
      @update:model-value="setKind"
    >
      <VBtn value="number" size="small" data-kind="number">{{ getText({ key: "admin.mechanics.builder.valueNumber" }) }}</VBtn>
      <VBtn value="field" size="small" data-kind="field">{{ getText({ key: "admin.mechanics.builder.valueField" }) }}</VBtn>
    </VBtnToggle>
    <div class="value-inputs">
      <VTextField
        :model-value="number"
        type="number"
        density="compact"
        hide-details="auto"
        class="value-number"
        :label="kind === 'field' ? getText({ key: 'admin.mechanics.builder.times' }) : label"
        :error-messages="kind === 'number' ? error ?? [] : []"
        data-field="value-number"
        @update:model-value="setNumber"
      />
      <template v-if="value?.kind === 'field'">
        <span class="value-times" aria-hidden="true">×</span>
        <ConditionFieldSelect class="value-field" :name="value.name" :fields="fields" :label="label" :error="error" @update="setField" />
      </template>
    </div>
  </div>
</template>

<style scoped>
.value-picker {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}
.value-inputs {
  display: flex;
  align-items: center;
  gap: 4px;
  min-width: 0;
}
.value-number {
  flex: 1 1 72px;
  min-width: 64px;
}
.value-field {
  flex: 3 1 140px;
  min-width: 0;
}
.value-times {
  opacity: 0.7;
}
</style>
