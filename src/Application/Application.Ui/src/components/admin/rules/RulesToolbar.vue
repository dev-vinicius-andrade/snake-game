<script setup lang="ts">
import { getText } from "@/helpers";

/** The top of the Rules tab: search, and the switches for advanced settings and for changed ones only. */
defineProps<{ query: string; advanced: boolean; changedOnly: boolean }>();
const emit = defineEmits<{ (event: "update:query", value: string): void; (event: "update:advanced", value: boolean): void; (event: "update:changedOnly", value: boolean): void }>();
</script>

<template>
  <div class="rules-toolbar">
    <VTextField
      :model-value="query"
      :label="getText({ key: 'admin.rules.search' })"
      prepend-inner-icon="mdi-magnify"
      clearable
      density="compact"
      hide-details
      class="rules-search"
      data-test="rules-search"
      @update:model-value="emit('update:query', $event ?? '')"
    />
    <VSwitch
      :model-value="advanced"
      :label="getText({ key: 'admin.rules.advanced' })"
      color="primary"
      density="compact"
      hide-details
      data-test="rules-advanced"
      @update:model-value="emit('update:advanced', $event === true)"
    />
    <VSwitch
      :model-value="changedOnly"
      :label="getText({ key: 'admin.rules.changedOnly' })"
      color="primary"
      density="compact"
      hide-details
      data-test="rules-changed-only"
      @update:model-value="emit('update:changedOnly', $event === true)"
    />
  </div>
</template>

<style scoped>
.rules-toolbar {
  display: flex;
  flex-wrap: wrap;
  gap: 8px 24px;
  align-items: center;
  margin-bottom: 16px;
}

.rules-search {
  flex: 1 1 260px;
}

.rules-toolbar :deep(.v-switch) {
  flex: 0 0 auto;
}
</style>
