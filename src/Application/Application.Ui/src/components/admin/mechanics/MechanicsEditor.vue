<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import type { useRuleMechanics } from "@/composables/useRuleMechanics";
import { useLocale } from "@/composables/useLocale";
import { useSortableTable, type SortColumn } from "@/composables/useSortableTable";
import { RULE_STATUSES, freeRuleId, listRows, newRule, type RuleListRow, type RuleMechanic, type RuleStatus } from "@/game/ruleMechanics";
import { getText } from "@/helpers";
import MechanicForm from "./MechanicForm.vue";
import MechanicList from "./MechanicList.vue";
import MechanicRulePicker from "./MechanicRulePicker.vue";
import { effectLabel, triggerLabel } from "./labels";

/**
 * The Mechanics tab (docs/RULE_MECHANICS.md): the rule mechanics in a list, each with its trigger, status and effects. Picking one, or making a
 * new one, opens its editor over the whole width, the list folded into a picker above it to go to another rule or back to the list. A rule is
 * tried as Trial in a room (switched on in Configure), then put Live.
 */
const props = defineProps<{ mechanics: ReturnType<typeof useRuleMechanics> }>();

const { locale } = useLocale();
const selectedId = ref<string | null>(null);
const creating = ref<RuleMechanic | null>(null);
/** Bumped to start the form again from the rule as the server has it. */
const formRound = ref(0);

/** The open editor has unsaved changes: leaving the page then would lose them. */
const dirty = ref(false);
const guardUnload = (event: BeforeUnloadEvent) => {
  if (!dirty.value) return;
  event.preventDefault();
  event.returnValue = "";
};
onMounted(() => window.addEventListener("beforeunload", guardUnload));
onBeforeUnmount(() => window.removeEventListener("beforeunload", guardUnload));

const rules = computed(() => props.mechanics.rules.value);
const takenIds = computed(() => rules.value.map((rule) => rule.id));
const rows = computed(() => listRows(rules.value, locale.value, effectLabel));
const columns: SortColumn<RuleListRow>[] = [
  { key: "label", type: "text" },
  { key: "trigger", type: "text", value: (row) => triggerLabel(row.trigger) },
  // Off, Trial, Live: the order the status menu lists them in.
  { key: "status", type: "number", value: (row) => RULE_STATUSES.indexOf(row.status) },
  { key: "effects", type: "text" },
];
const table = useSortableTable(rows, columns);
/** The status the list is filtered to, or null for all. */
const statusFilter = ref<RuleStatus | null>(null);
const filteredRows = computed(() => (statusFilter.value === null ? table.sortedRows.value : table.sortedRows.value.filter((row) => row.status === statusFilter.value)));
const loading = computed(() => props.mechanics.status.value === "loading");
const full = computed(() => rules.value.length >= props.mechanics.options.value.limits.maxRules);
const errorText = computed(() => {
  const code = props.mechanics.error.value;
  return code ? getText({ key: `admin.mechanics.outcomes.${code}` }) : "";
});

const editing = computed<RuleMechanic | null>(() => creating.value ?? rules.value.find((rule) => rule.id === selectedId.value) ?? null);

/** The rules most recently opened, newest first, so the picker offers them first (F11). */
const recency = ref<string[]>([]);
const pickerRows = computed(() => {
  const seen = new Set(recency.value);
  const recent = recency.value.flatMap((id) => filteredRows.value.filter((row) => row.id === id));
  return [...recent, ...filteredRows.value.filter((row) => !seen.has(row.id))];
});

function select(id: string) {
  creating.value = null;
  selectedId.value = id;
  recency.value = [id, ...recency.value.filter((entry) => entry !== id)];
  formRound.value++;
}

function add() {
  selectedId.value = null;
  creating.value = newRule(freeRuleId(takenIds.value), props.mechanics.options.value);
  formRound.value++;
}

function close() {
  creating.value = null;
  selectedId.value = null;
}

function saved(rule: RuleMechanic) {
  select(rule.id);
}

async function reload() {
  await props.mechanics.load();
  formRound.value++;
}

/** A status change is on its way: the status menus wait for it (F2). */
const statusBusy = ref(false);

/** Sets every mechanic the filter shows to one status, one call each (F10). */
async function bulkStatus(status: RuleStatus) {
  for (const row of [...filteredRows.value]) await changeStatus(row.id, status);
}
/** How the last status change from the list ended, so a failure is not silent (F1). */
const statusOutcome = ref<string>("");

async function changeStatus(id: string, status: RuleStatus) {
  statusBusy.value = true;
  statusOutcome.value = "";
  try {
    const result = await props.mechanics.setStatus(id, status);
    if (result.outcome === "done") {
      if (id === selectedId.value) formRound.value++;
    } else {
      statusOutcome.value = getText({ key: `admin.mechanics.outcomes.${result.outcome}` });
    }
  } finally {
    statusBusy.value = false;
  }
}

onMounted(() => void props.mechanics.load());
</script>

<template>
  <div data-test="mechanics-editor">
    <p class="text-caption mb-2">{{ getText({ key: "admin.mechanics.hint" }) }}</p>
    <div v-if="errorText" class="text-error mb-2" role="alert" data-test="mechanics-error">{{ errorText }}</div>

    <template v-if="editing">
      <MechanicRulePicker
        :rows="pickerRows"
        :selected-id="creating ? null : selectedId"
        :full="full"
        :max-rules="mechanics.options.value.limits.maxRules"
        class="mb-3"
        @select="select"
        @add="add"
        @back="close"
      />
      <MechanicForm
        :key="`${creating ? 'new' : editing.id}-${formRound}`"
        :rule="editing"
        :is-new="creating !== null"
        :taken-ids="takenIds"
        :mechanics="mechanics"
        @saved="saved"
        @deleted="close"
        @close="close"
        @reload="reload"
        @dirty="dirty = $event"
      />
    </template>
    <template v-else>
      <div v-if="statusOutcome" class="text-error mb-2" role="alert" data-test="mechanics-status-outcome">{{ statusOutcome }}</div>
      <div class="d-flex flex-wrap align-center ga-2 mb-2">
        <VBtn size="small" color="primary" :disabled="full" data-test="mechanic-add" @click="add">{{ getText({ key: "admin.mechanics.add" }) }}</VBtn>
        <span v-if="full" class="text-caption">{{ getText({ key: "admin.mechanics.full", params: { max: mechanics.options.value.limits.maxRules } }) }}</span>
        <VSpacer />
        <VBtn size="small" variant="text" :loading="loading" @click="mechanics.load">{{ getText({ key: "admin.refresh" }) }}</VBtn>
      </div>
      <VSelect
        v-if="rows.length > 0"
        v-model="statusFilter"
        :items="RULE_STATUSES"
        :label="getText({ key: 'admin.mechanics.filterStatus' })"
        density="compact"
        clearable
        max-width="220"
        class="mb-2"
        data-test="mechanic-status-filter"
      />
      <VMenu v-if="filteredRows.length > 0">
        <template #activator="{ props: activator }">
          <VBtn size="small" variant="text" :disabled="statusBusy" v-bind="activator" data-test="mechanic-bulk">
            {{ getText({ key: "admin.mechanics.bulkSet" }) }}
          </VBtn>
        </template>
        <VList density="compact">
          <VListItem v-for="choice in RULE_STATUSES" :key="choice" :data-test="`mechanic-bulk-${choice}`" @click="bulkStatus(choice)">
            <VListItemTitle>{{ getText({ key: `admin.mechanics.status.${choice}` }) }}</VListItemTitle>
          </VListItem>
        </VList>
      </VMenu>
      <div v-if="rows.length === 0 && !loading" class="my-3">{{ getText({ key: "admin.mechanics.emptyFirst" }) }}</div>
      <div v-else-if="filteredRows.length === 0" class="my-3" data-test="mechanics-filter-empty">{{ getText({ key: "admin.mechanics.filterEmpty" }) }}</div>
      <MechanicList
        v-else
        :rows="filteredRows"
        :selected-id="null"
        :sort-key="table.sortKey.value"
        :sort-direction="table.sortDirection.value"
        :status-busy="statusBusy"
        @select="select"
        @status="changeStatus"
        @toggle-sort="table.toggle"
      />
      <p class="text-caption my-3">{{ getText({ key: "admin.mechanics.pick" }) }}</p>
    </template>
  </div>
</template>
