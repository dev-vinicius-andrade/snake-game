<script setup lang="ts">
import { useLocale } from "@/composables/useLocale";
import { whenLabel } from "@/game/mcpTab";
import { presetDetail, type PresetSummary } from "@/game/rulesTransfer";
import { getText } from "@/helpers";

/** The Presets menu of the Rules tab: the saved presets (name, who saved it, when, how many settings), each to apply or delete, and saving the current settings as one. */
defineProps<{ presets: PresetSummary[]; stored: boolean; note: string | null; busy: boolean }>();
const emit = defineEmits<{ (event: "open"): void; (event: "apply", name: string): void; (event: "delete", name: string): void; (event: "save"): void }>();

const { locale } = useLocale();

const detail = (preset: PresetSummary) =>
  getText({ key: "admin.rules.transfer.presetDetail", params: presetDetail(preset, (iso) => whenLabel(iso, locale.value)) });

function opened(open: boolean) {
  if (open) emit("open");
}
</script>

<template>
  <VMenu location="bottom end" :close-on-content-click="true" @update:model-value="opened">
    <template #activator="{ props: menu }">
      <VBtn v-bind="menu" variant="tonal" size="small" prepend-icon="mdi-bookmark-multiple-outline" data-test="rules-presets">
        {{ getText({ key: "admin.rules.transfer.presets" }) }}
      </VBtn>
    </template>
    <VCard min-width="320" max-width="440">
      <VList density="compact" data-test="rules-presets-list">
        <VListItem v-if="!stored" :subtitle="note ?? getText({ key: 'admin.rules.transfer.notKept' })" data-test="rules-presets-not-kept" />
        <VListItem v-else-if="presets.length === 0" :subtitle="getText({ key: 'admin.rules.transfer.noPresets' })" data-test="rules-presets-empty" />
        <VListItem v-for="preset in presets" :key="preset.name" :title="preset.name" :subtitle="detail(preset)" :data-preset="preset.name">
          <template #append>
            <VBtn
              icon="mdi-check"
              size="small"
              variant="text"
              :disabled="busy"
              :title="getText({ key: 'admin.rules.transfer.apply' })"
              :aria-label="getText({ key: 'admin.rules.transfer.apply' })"
              data-test="rules-preset-apply"
              @click="emit('apply', preset.name)"
            />
            <VBtn
              icon="mdi-delete-outline"
              size="small"
              variant="text"
              :disabled="busy"
              :title="getText({ key: 'admin.rules.transfer.delete' })"
              :aria-label="getText({ key: 'admin.rules.transfer.delete' })"
              data-test="rules-preset-delete"
              @click="emit('delete', preset.name)"
            />
          </template>
        </VListItem>
        <VDivider class="my-1" />
        <VListItem
          prepend-icon="mdi-content-save-outline"
          :title="getText({ key: 'admin.rules.transfer.saveAs' })"
          :disabled="!stored || busy"
          data-test="rules-preset-save"
          @click="emit('save')"
        />
      </VList>
    </VCard>
  </VMenu>
</template>
