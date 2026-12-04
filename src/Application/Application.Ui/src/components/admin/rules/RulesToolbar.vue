<script setup lang="ts">
import type { PresetSummary } from "@/game/rulesTransfer";
import { getText } from "@/helpers";
import RulesPresetsMenu from "./RulesPresetsMenu.vue";

/** The top of the Rules tab: search, the switches for advanced settings and for changed ones only, presets, styles (slot `styles`), export and import. */
defineProps<{ query: string; advanced: boolean; changedOnly: boolean; presets: PresetSummary[]; presetsStored: boolean; presetsNote: string | null; busy: boolean }>();
const emit = defineEmits<{
  (event: "update:query", value: string): void;
  (event: "update:advanced", value: boolean): void;
  (event: "update:changedOnly", value: boolean): void;
  (event: "presets-open"): void;
  (event: "preset-apply", name: string): void;
  (event: "preset-delete", name: string): void;
  (event: "preset-save"): void;
  (event: "export"): void;
  (event: "import"): void;
}>();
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
    <div class="rules-transfer">
      <RulesPresetsMenu
        :presets="presets"
        :stored="presetsStored"
        :note="presetsNote"
        :busy="busy"
        @open="emit('presets-open')"
        @apply="emit('preset-apply', $event)"
        @delete="emit('preset-delete', $event)"
        @save="emit('preset-save')"
      />
      <!-- The game styles, next to the presets (RulesStyles.vue). -->
      <slot name="styles" />
      <VBtn variant="tonal" size="small" prepend-icon="mdi-download" :disabled="busy" data-test="rules-export" @click="emit('export')">
        {{ getText({ key: "admin.rules.transfer.export" }) }}
      </VBtn>
      <VBtn variant="tonal" size="small" prepend-icon="mdi-upload" :disabled="busy" data-test="rules-import" @click="emit('import')">
        {{ getText({ key: "admin.rules.transfer.import" }) }}
      </VBtn>
    </div>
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

.rules-transfer {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
</style>
