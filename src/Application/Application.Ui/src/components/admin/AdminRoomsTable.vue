<script setup lang="ts">
import SortableHeader from "./SortableHeader.vue";
import type { AdminRoom } from "@/composables/useAdminRooms";
import { useSortableTable, type SortColumn } from "@/composables/useSortableTable";
import { getText } from "@/helpers";

/** The rooms open now: name, code, players, age and server, each column sortable, with a room's configuration and delete. */
const props = defineProps<{ rooms: AdminRoom[] }>();
const emit = defineEmits<{ (event: "config", room: AdminRoom): void; (event: "delete", room: AdminRoom): void }>();

const nameOf = (entry: AdminRoom) => entry.name || getText({ key: entry.isPrivate ? "admin.private" : "admin.public" });

function ageOf(entry: AdminRoom) {
  const minutes = Math.max(0, Math.round((Date.now() - new Date(entry.createdAt).getTime()) / 60000));
  return getText({ key: "admin.minutes", params: { count: minutes } });
}

function playersOf(entry: AdminRoom) {
  return entry.maxPlayers > 0 ? `${entry.players} / ${entry.maxPlayers}` : String(entry.players);
}

const columns: SortColumn<AdminRoom>[] = [
  { key: "name", type: "text", value: nameOf },
  { key: "code", type: "text" },
  { key: "players", type: "number" },
  // Ascending is the youngest room first, as the age column reads: the later it was made, the smaller its age.
  { key: "age", type: "number", value: (entry) => -new Date(entry.createdAt).getTime() },
  { key: "server", type: "text" },
];
const table = useSortableTable(() => props.rooms, columns);
</script>

<template>
  <VTable density="compact">
    <thead>
      <tr>
        <SortableHeader :label="getText({ key: 'admin.colName' })" v-bind="table.header('name')" @toggle="table.toggle('name')" />
        <SortableHeader :label="getText({ key: 'admin.colCode' })" v-bind="table.header('code')" @toggle="table.toggle('code')" />
        <SortableHeader :label="getText({ key: 'admin.colPlayers' })" v-bind="table.header('players')" @toggle="table.toggle('players')" />
        <SortableHeader :label="getText({ key: 'admin.colAge' })" v-bind="table.header('age')" @toggle="table.toggle('age')" />
        <SortableHeader :label="getText({ key: 'admin.colServer' })" v-bind="table.header('server')" @toggle="table.toggle('server')" />
        <th />
        <th />
      </tr>
    </thead>
    <tbody>
      <tr v-for="entry in table.sortedRows.value" :key="entry.id">
        <td>{{ nameOf(entry) }}</td>
        <td>{{ entry.code ?? "-" }}</td>
        <td>{{ playersOf(entry) }}</td>
        <td>{{ ageOf(entry) }}</td>
        <td>{{ entry.server }}</td>
        <td><VBtn size="small" data-room-config @click="emit('config', entry)">{{ getText({ key: "gameplayPicker.button" }) }}</VBtn></td>
        <td><VBtn size="small" color="error" @click="emit('delete', entry)">{{ getText({ key: "admin.delete" }) }}</VBtn></td>
      </tr>
    </tbody>
  </VTable>
</template>
