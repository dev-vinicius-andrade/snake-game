<script setup lang="ts">
import { computed, onMounted, ref } from "vue";
import GameIcon from "@/components/game/GameIcon.vue";
import SortableHeader from "@/components/admin/SortableHeader.vue";
import { useSortableTable, type SortColumn } from "@/composables/useSortableTable";
import type { CustomEventListing, useAdminCustomEvents } from "@/composables/useAdminCustomEvents";
import type { AdminRoom } from "@/composables/useAdminRooms";
import { useLocale } from "@/composables/useLocale";
import { freeId, goldRushExample, isDangerous, newRecipe, recipeName, type CustomEventRecipe, type CustomEventStatus } from "@/game/customEventForm";
import { getText } from "@/helpers";
import CustomEventForm from "./CustomEventForm.vue";
import CustomEventStatusMenu from "./CustomEventStatusMenu.vue";
import StartNowDialog from "./StartNowDialog.vue";

/**
 * The Events tab (docs/CUSTOM_EVENTS.md, section 4): the custom world events, each with its icon, name, status and cost. An event is made
 * here (from scratch or from the gold rush example), checked, saved, put Off, Trial or Live, removed, or started now in a room to try it.
 * The built-in events stay on the Gameplay tab.
 */
const props = defineProps<{ events: ReturnType<typeof useAdminCustomEvents>; rooms: AdminRoom[] }>();
const emit = defineEmits<{ (event: "changed"): void; (event: "askKey"): void }>();

const { locale } = useLocale();
const editing = ref<CustomEventRecipe | null>(null);
const isNew = ref(false);
const confirmingDelete = ref<CustomEventRecipe | null>(null);
const starting = ref<CustomEventRecipe | null>(null);

const entries = computed(() => props.events.entries.value);
const takenIds = computed(() => entries.value.map((entry) => entry.event.id));
const isOwner = computed(() => props.events.isOwner.value);
const loading = computed(() => props.events.status.value === "loading");
const errorText = computed(() => {
  const code = props.events.error.value;
  return code ? getText({ key: `adminEvents.outcomes.${code}` }) : "";
});

const nameOf = (recipe: CustomEventRecipe) => recipeName(recipe, locale.value);

/** The table sorts by name, status (Off, Trial, Live) and cost (objects, then bytes a snapshot, then danger, as the line reads). */
const STATUS_ORDER: readonly CustomEventStatus[] = ["Off", "Trial", "Live"];
const columns: SortColumn<CustomEventListing>[] = [
  { key: "name", type: "text", value: (entry) => nameOf(entry.event) },
  { key: "status", type: "number", value: (entry) => STATUS_ORDER.indexOf(entry.event.status) },
  { key: "cost", type: "number", compare: (a, b) => a.cost.objects - b.cost.objects || a.cost.snapshotBytes - b.cost.snapshotBytes || a.cost.danger - b.cost.danger },
];
const table = useSortableTable(entries, columns);

function add() {
  isNew.value = true;
  editing.value = newRecipe(freeId(takenIds.value));
}

function addGoldRush() {
  isNew.value = true;
  editing.value = goldRushExample(freeId(takenIds.value, "gold-rush"));
}

function edit(recipe: CustomEventRecipe) {
  isNew.value = false;
  editing.value = JSON.parse(JSON.stringify(recipe));
}

function saved() {
  editing.value = null;
  emit("changed");
}

async function changeStatus(recipe: CustomEventRecipe, status: CustomEventStatus) {
  if ((await props.events.setStatus(recipe.id, status)).outcome === "done") emit("changed");
}

async function confirmDelete() {
  const target = confirmingDelete.value;
  confirmingDelete.value = null;
  if (target && (await props.events.remove(target.id)).outcome === "done") emit("changed");
}

onMounted(() => void props.events.load());
</script>

<template>
  <div data-test="events-editor">
    <p class="text-caption mb-2">{{ getText({ key: "adminEvents.hint" }) }}</p>
    <VAlert v-if="!isOwner" type="info" variant="tonal" density="compact" class="mb-3" data-test="events-not-owner">
      <div class="d-flex align-center flex-wrap ga-3">
        <span class="flex-grow-1">{{ getText({ key: "adminEvents.notOwner" }) }}</span>
        <VBtn size="small" color="primary" variant="flat" data-test="events-use-admin-key" @click="emit('askKey')">{{ getText({ key: "admin.useKey" }) }}</VBtn>
      </div>
    </VAlert>
    <div v-if="errorText" class="text-error mb-2" role="alert" data-test="events-error">{{ errorText }}</div>

    <div class="d-flex flex-wrap ga-2 mb-2">
      <VBtn size="small" color="primary" data-test="event-add" @click="add">{{ getText({ key: "adminEvents.add" }) }}</VBtn>
      <VBtn size="small" variant="tonal" data-test="event-gold-rush" @click="addGoldRush">{{ getText({ key: "adminEvents.fromGoldRush" }) }}</VBtn>
      <VSpacer />
      <VBtn size="small" variant="text" :loading="loading" @click="events.load">{{ getText({ key: "admin.refresh" }) }}</VBtn>
    </div>

    <div v-if="entries.length === 0 && !loading" class="my-3">{{ getText({ key: "adminEvents.empty" }) }}</div>
    <VTable v-else density="compact">
      <thead>
        <tr>
          <th />
          <SortableHeader :label="getText({ key: 'adminEvents.colName' })" v-bind="table.header('name')" @toggle="table.toggle('name')" />
          <SortableHeader :label="getText({ key: 'adminEvents.colStatus' })" v-bind="table.header('status')" @toggle="table.toggle('status')" />
          <SortableHeader :label="getText({ key: 'adminEvents.colCost' })" v-bind="table.header('cost')" @toggle="table.toggle('cost')" />
          <th />
        </tr>
      </thead>
      <tbody>
        <tr v-for="entry in table.sortedRows.value" :key="entry.event.id" :data-test="`event-row-${entry.event.id}`">
          <td><GameIcon :name="entry.event.icon" :size="24" :style="{ color: entry.event.colour }" /></td>
          <td>
            <div>{{ nameOf(entry.event) }}</div>
            <div class="text-caption id">{{ entry.event.id }}</div>
          </td>
          <td><CustomEventStatusMenu :status="entry.event.status" :is-owner="isOwner" @change="(status: CustomEventStatus) => changeStatus(entry.event, status)" /></td>
          <td class="text-caption">
            {{ getText({ key: "adminEvents.costLine", params: { objects: entry.cost.objects, bytes: entry.cost.snapshotBytes, danger: entry.cost.danger } }) }}
            <VChip v-if="isDangerous(entry.event)" size="x-small" label color="error" class="ml-1" :data-test="`event-dangerous-${entry.event.id}`">{{ getText({ key: "adminEvents.dangerous" }) }}</VChip>
          </td>
          <td class="actions">
            <VBtn size="small" :data-test="`event-edit-${entry.event.id}`" @click="edit(entry.event)">{{ getText({ key: "adminEvents.edit" }) }}</VBtn>
            <VBtn size="small" variant="tonal" :data-test="`event-start-${entry.event.id}`" @click="starting = entry.event">{{ getText({ key: "adminEvents.startNow" }) }}</VBtn>
            <VBtn size="small" color="error" :data-test="`event-delete-${entry.event.id}`" @click="confirmingDelete = entry.event">{{ getText({ key: "admin.delete" }) }}</VBtn>
          </td>
        </tr>
      </tbody>
    </VTable>

    <VDialog :model-value="editing !== null" max-width="860" scrollable persistent>
      <CustomEventForm v-if="editing" :recipe="editing" :is-new="isNew" :taken-ids="takenIds" :events="events" @close="editing = null" @saved="saved" />
    </VDialog>

    <StartNowDialog :recipe="starting" :label="starting ? nameOf(starting) : ''" :rooms="rooms" :events="events" @close="starting = null" />

    <VDialog :model-value="confirmingDelete !== null" max-width="420" @update:model-value="confirmingDelete = null">
      <VCard :title="getText({ key: 'admin.delete' })">
        <VCardText>{{ getText({ key: "adminEvents.confirmDelete", params: { name: confirmingDelete ? nameOf(confirmingDelete) : "" } }) }}</VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="confirmingDelete = null">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="error" data-test="event-confirm-delete" @click="confirmDelete">{{ getText({ key: "admin.delete" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VDialog>
  </div>
</template>

<style scoped>
.id {
  opacity: 0.7;
}
.actions {
  white-space: nowrap;
}
.actions > * + * {
  margin-left: 4px;
}
</style>
