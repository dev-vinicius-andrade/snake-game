<script setup lang="ts">
import { computed } from "vue";
import { ariaSortOf, type SortDirection } from "@/composables/useSortableTable";
import { getText } from "@/helpers";

/** The header cell of a sortable column: its label as a button that asks for the next sort, and an arrow for the sort it has. */
const props = defineProps<{ label: string; active: boolean; direction: SortDirection | null }>();
const emit = defineEmits<{ (event: "toggle"): void }>();

const ariaSort = computed(() => ariaSortOf(props.active, props.direction));
const indicator = computed(() => (ariaSort.value === "ascending" ? "▲" : ariaSort.value === "descending" ? "▼" : "↕"));
</script>

<template>
  <th :aria-sort="ariaSort">
    <button type="button" class="sort-button" :aria-label="getText({ key: 'admin.sortBy', params: { column: label } })" @click="emit('toggle')">
      <span>{{ label }}</span>
      <span class="sort-indicator" :class="{ idle: ariaSort === 'none' }" aria-hidden="true">{{ indicator }}</span>
    </button>
  </th>
</template>

<style scoped>
.sort-button {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 0;
  border: 0;
  background: none;
  color: inherit;
  font: inherit;
  text-align: inherit;
  letter-spacing: inherit;
  text-transform: inherit;
  cursor: pointer;
}
.sort-button:focus-visible {
  outline: 2px solid rgb(var(--v-theme-primary));
  outline-offset: 2px;
  border-radius: 2px;
}
.sort-indicator {
  font-size: 0.7em;
}
.sort-indicator.idle {
  opacity: 0;
}
.sort-button:hover .sort-indicator.idle,
.sort-button:focus-visible .sort-indicator.idle {
  opacity: 0.5;
}
</style>
