<script setup lang="ts">
import type { RuleListRow, RuleStatus } from "@/game/ruleMechanics";
import { getText } from "@/helpers";
import MechanicStatusMenu from "./MechanicStatusMenu.vue";
import { triggerLabel } from "./labels";

/** The rule mechanics, one row each: name (or id), trigger, status (a menu) and what it does. A row picks the rule for the editor. */
defineProps<{ rows: RuleListRow[]; selectedId: string | null }>();
const emit = defineEmits<{ (event: "select", id: string): void; (event: "status", id: string, status: RuleStatus): void }>();
</script>

<template>
  <VTable density="compact" class="mechanic-list" data-test="mechanic-list">
    <thead>
      <tr>
        <th>{{ getText({ key: "admin.mechanics.colName" }) }}</th>
        <th>{{ getText({ key: "admin.mechanics.colTrigger" }) }}</th>
        <th>{{ getText({ key: "admin.mechanics.colStatus" }) }}</th>
        <th>{{ getText({ key: "admin.mechanics.colEffects" }) }}</th>
      </tr>
    </thead>
    <tbody>
      <tr
        v-for="row in rows"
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
