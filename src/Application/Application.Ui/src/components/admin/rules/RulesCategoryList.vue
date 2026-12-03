<script setup lang="ts">
import { getText } from "@/helpers";

export interface RulesCategoryItem {
  category: string;
  label: string;
  /** Settings of the category that differ from default. */
  changed: number;
}

/** The categories of the Rules tab, each with how many of its settings differ from default. */
defineProps<{ items: RulesCategoryItem[]; selected: string | null }>();
const emit = defineEmits<{ (event: "select", category: string): void }>();
</script>

<template>
  <VList density="compact" nav :aria-label="getText({ key: 'admin.rules.categories' })" data-test="rules-categories">
    <VListItem v-for="item in items" :key="item.category" :active="item.category === selected" :value="item.category" color="primary" @click="emit('select', item.category)">
      <VListItemTitle>{{ item.label }}</VListItemTitle>
      <template v-if="item.changed > 0" #append>
        <VChip size="x-small" label :title="getText({ key: 'admin.rules.changedCount', params: { count: item.changed } })">{{ item.changed }}</VChip>
      </template>
    </VListItem>
  </VList>
</template>
