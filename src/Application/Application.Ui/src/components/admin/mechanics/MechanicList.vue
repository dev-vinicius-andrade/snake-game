<script setup lang="ts">
import SortableHeader from "@/components/admin/SortableHeader.vue";
import type { AriaSort, SortDirection } from "@/composables/useSortableTable";
import type { RuleListRow, RuleStatus } from "@/game/ruleMechanics";
import { getText } from "@/helpers";
import MechanicStatusMenu from "./MechanicStatusMenu.vue";
import { triggerLabel } from "./labels";

/** A small icon per trigger kind, so the column scans at a glance (F8); unknown kinds keep the chip text alone. */
const TRIGGER_ICONS: Record<string, string> = {
  Eat: "mdi-food-apple",
  Hit: "mdi-target",
  Hurt: "mdi-alert",
  Kill: "mdi-skull",
  Spawn: "mdi-star-four-points",
  Tick: "mdi-timer-outline",
  Boost: "mdi-speedometer",
  EnterEvent: "mdi-calendar-star",
  PickPerk: "mdi-gift",
  LevelUp: "mdi-trending-up",
};

/** The rule mechanics, one row each: name (or id), trigger, status (a menu) and what it does, each column sortable. A row picks the rule for the editor. */
const props = defineProps<{
  rows: RuleListRow[];
  selectedId: string | null;
  sortKey: string | null;
  sortDirection: SortDirection | null;
  /** A status change is on its way: no menu opens until it is done. */
  statusBusy?: boolean;
}>();
const emit = defineEmits<{ (event: "select", id: string): void; (event: "status", id: string, status: RuleStatus): void; (event: "toggleSort", key: string): void }>();

const headerProps = (key: string) => ({ active: props.sortKey === key, direction: props.sortKey === key ? props.sortDirection : null }) satisfies { active: boolean; direction: SortDirection | null };
const ariaSortOf = (key: string): AriaSort => (!props.sortKey || props.sortKey !== key || !props.sortDirection ? "none" : props.sortDirection === "asc" ? "ascending" : "descending");
</script>

<template>
  <VTable density="compact" class="mechanic-list" data-test="mechanic-list">
    <thead>
      <tr>
        <SortableHeader :label="getText({ key: 'admin.mechanics.colName' })" v-bind="headerProps('label')" :aria-sort="ariaSortOf('label')" @toggle="emit('toggleSort', 'label')" />
        <SortableHeader :label="getText({ key: 'admin.mechanics.colTrigger' })" v-bind="headerProps('trigger')" :aria-sort="ariaSortOf('trigger')" @toggle="emit('toggleSort', 'trigger')" />
        <SortableHeader :label="getText({ key: 'admin.mechanics.colStatus' })" v-bind="headerProps('status')" :aria-sort="ariaSortOf('status')" @toggle="emit('toggleSort', 'status')" />
        <SortableHeader :label="getText({ key: 'admin.mechanics.colEffects' })" v-bind="headerProps('effects')" :aria-sort="ariaSortOf('effects')" @toggle="emit('toggleSort', 'effects')" />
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
        <td>
          <VChip size="small" variant="outlined" label>
            <VIcon v-if="TRIGGER_ICONS[row.trigger]" start size="small" :icon="TRIGGER_ICONS[row.trigger]" aria-hidden="true" />
            {{ triggerLabel(row.trigger) }}
          </VChip>
        </td>
        <td><MechanicStatusMenu :status="row.status" :disabled="statusBusy" @change="(status: RuleStatus) => emit('status', row.id, status)" /></td>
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
