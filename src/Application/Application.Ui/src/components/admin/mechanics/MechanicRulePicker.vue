<script setup lang="ts">
import { computed } from "vue";
import type { RuleListRow } from "@/game/ruleMechanics";
import { getText } from "@/helpers";

/**
 * The list folded above the editor while a rule is open: a select of the rules (name and status, in the order of the list) to go to another,
 * "New mechanic", and "Back to list", which closes the editor and shows the list again.
 */
const props = defineProps<{ rows: RuleListRow[]; selectedId: string | null; full: boolean; maxRules: number }>();
const emit = defineEmits<{ (event: "select", id: string): void; (event: "add"): void; (event: "back"): void }>();

const items = computed(() =>
  props.rows.map((row) => ({ value: row.id, title: row.label, subtitle: getText({ key: `admin.mechanics.status.${row.status}` }) }))
);

function pick(id: string | null) {
  if (id && id !== props.selectedId) emit("select", id);
}
</script>

<template>
  <div class="rule-picker" data-test="mechanic-picker">
    <VAutocomplete
      :model-value="selectedId"
      :items="items"
      item-title="title"
      item-value="value"
      density="compact"
      hide-details
      class="rule-picker__select"
      :label="getText({ key: 'admin.mechanics.picker' })"
      data-test="mechanic-picker-select"
      @update:model-value="pick"
    >
      <template #item="{ props: itemProps, item }">
        <VListItem v-bind="itemProps" :subtitle="item.raw.subtitle" :data-test="`mechanic-picker-item-${item.raw.value}`" />
      </template>
    </VAutocomplete>
    <VBtn size="small" color="primary" :disabled="full" data-test="mechanic-add" @click="emit('add')">{{ getText({ key: "admin.mechanics.add" }) }}</VBtn>
    <VBtn size="small" variant="tonal" prepend-icon="mdi-arrow-left" data-test="mechanic-back" @click="emit('back')">{{ getText({ key: "admin.mechanics.backToList" }) }}</VBtn>
    <span v-if="full" class="text-caption">{{ getText({ key: "admin.mechanics.full", params: { max: maxRules } }) }}</span>
  </div>
</template>

<style scoped>
.rule-picker {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
.rule-picker__select {
  flex: 1 1 240px;
  min-width: 0;
}
</style>
