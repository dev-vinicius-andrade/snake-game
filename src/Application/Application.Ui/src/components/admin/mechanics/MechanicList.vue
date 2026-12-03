<script setup lang="ts">
import SortableHeader from "@/components/admin/SortableHeader.vue";
import { useSortableTable, type SortColumn } from "@/composables/useSortableTable";
import { RULE_STATUSES, type RuleListRow, type RuleStatus } from "@/game/ruleMechanics";
import { getText } from "@/helpers";
import MechanicStatusMenu from "./MechanicStatusMenu.vue";
import { triggerLabel } from "./labels";

/** The rule mechanics, one row each: name (or id), trigger, status (a menu) and what it does, each column sortable. A row picks the rule for the editor. */
const props = defineProps<{ rows: RuleListRow[]; selectedId: string | null }>();
const emit = defineEmits<{ (event: "select", id: string): void; (event: "status", id: string, status: RuleStatus): void }>();

const columns: SortColumn<RuleListRow>[] = [
  { key: "label", type: "text" },
  { key: "trigger", type: "text", value: (row) => triggerLabel(row.trigger) },
  // Off, Trial, Live: the order the status menu lists them in.
  { key: "status", type: "number", value: (row) => RULE_STATUSES.indexOf(row.status) },
  { key: "effects", type: "text" },
];
const table = useSortableTable(() => props.rows, columns);
</script>

<template>
  <VTable density="compact" class="mechanic-list" data-test="mechanic-list">
    <thead>
      <tr>
        <SortableHeader :label="getText({ key: 'admin.mechanics.colName' })" v-bind="table.header('label')" @toggle="table.toggle('label')" />
        <SortableHeader :label="getText({ key: 'admin.mechanics.colTrigger' })" v-bind="table.header('trigger')" @toggle="table.toggle('trigger')" />
        <SortableHeader :label="getText({ key: 'admin.mechanics.colStatus' })" v-bind="table.header('status')" @toggle="table.toggle('status')" />
        <SortableHeader :label="getText({ key: 'admin.mechanics.colEffects' })" v-bind="table.header('effects')" @toggle="table.toggle('effects')" />
      </tr>
    </thead>
    <tbody>
      <tr
        v-for="row in table.sortedRows.value"
        :key="row.id"
        :class="{ selected: row.id === selectedId }"
        :aria-selected="row.id === selectedId"
        tabindex="0"
        :data-test="`mechanic-row-${row.id}`"
        @click="emit('select', row.id)"
        @keyup.enter="emit('select', row.id)"
      >
        <td>
          <div>{{ row.label }}</div>
          <div v-if="row.label !== row.id" class="text-caption muted">{{ row.id }}</div>
        </td>
        <td><VChip size="small" variant="outlined" label>{{ triggerLabel(row.trigger) }}</VChip></td>
        <td><MechanicStatusMenu :status="row.status" @change="(status: RuleStatus) => emit('status', row.id, status)" /></td>
        <td class="text-caption" data-test="mechanic-effects">{{ row.effects }}</td>
      </tr>
    </tbody>
  </VTable>
</template>

<style scoped>
.mechanic-list tbody tr {
  cursor: pointer;
}
.mechanic-list tbody tr.selected {
  background: rgba(var(--v-theme-primary), 0.12);
}
.muted {
  opacity: 0.7;
}
</style>
