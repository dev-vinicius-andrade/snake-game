<script setup lang="ts">
import { computed } from "vue";
import type { ConditionField } from "@/game/conditionBuilder";
import { getText } from "@/helpers";

/**
 * The select of a field of the condition builder: the moment's inputs, then the game settings, each list under its header. A name the trigger
 * does not offer stays shown (by its name) so the row can be marked and changed, never dropped.
 */
const props = defineProps<{ name: string; fields: ConditionField[]; label: string; error?: string[] }>();
const emit = defineEmits<{ (event: "update", field: ConditionField): void }>();

const items = computed(() => {
  const listed = props.fields.map((field, index) => ({
    value: field.name,
    title: field.label,
    header:
      index === 0 || props.fields[index - 1].source !== field.source
        ? getText({ key: field.source === "moment" ? "admin.mechanics.builder.fieldsMoment" : "admin.mechanics.builder.fieldsSettings" })
        : "",
  }));
  return props.fields.some((field) => field.name === props.name) ? listed : [...listed, { value: props.name, title: `${props.name} (${getText({ key: "admin.mechanics.builder.unknownField" })})`, header: "" }];
});

function pick(name: string) {
  const field = props.fields.find((entry) => entry.name === name);
  if (field) emit("update", field);
}
</script>

<template>
  <VSelect
    :model-value="name"
    :items="items"
    item-title="title"
    item-value="value"
    density="compact"
    hide-details="auto"
    :label="label"
    :error-messages="error ?? []"
    data-field="condition-field"
    @update:model-value="pick"
  >
    <template #item="{ item, props: itemProps }">
      <VListSubheader v-if="item.raw.header">{{ item.raw.header }}</VListSubheader>
      <VListItem v-bind="itemProps" />
    </template>
  </VSelect>
</template>
