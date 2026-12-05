<script lang="ts">
export default { inheritAttrs: false };
</script>

<script setup lang="ts">
import { computed, ref } from "vue";
import GameIcon from "@/components/game/GameIcon.vue";
import { filterIconGroups, iconGroups } from "@/game/iconPicker";
import { getText } from "@/helpers";

/**
 * Chooses an icon by its name. A text field holds the name (so a Material Design name such as `mdi-trophy` can be typed, and what is typed shows at once), and a
 * button opens a searchable grid of every icon that ships, by set: Game Icons, Pixelarticons and Phosphor, each with its name. Takes the name as `v-model`.
 */
const props = withDefaults(
  defineProps<{
    modelValue: string | null | undefined;
    label?: string;
    /** What to draw as the preview when it is not the name itself (a perk with no icon of its own shows its effect's). */
    preview?: string | null;
    /** The colour of the preview, such as the colour of an event. */
    color?: string;
    clearable?: boolean;
    hint?: string;
  }>(),
  { label: "" },
);

const emit = defineEmits<{ (event: "update:modelValue", value: string): void }>();

const SET_TITLES: Record<string, string> = { "game-icons:": "Game Icons", "pixelarticons:": "Pixelarticons", "ph:": "Phosphor" };

const ALL_GROUPS = iconGroups();
const open = ref(false);
const search = ref("");

const groups = computed(() => filterIconGroups(ALL_GROUPS, search.value));
const shownCount = computed(() => groups.value.reduce((total, group) => total + group.names.length, 0));
const previewName = computed(() => props.preview ?? props.modelValue);

const shortName = (group: string, name: string) => name.slice(group.length);

function pick(name: string) {
  emit("update:modelValue", name);
  open.value = false;
}
</script>

<template>
  <VTextField
    v-bind="$attrs"
    :model-value="modelValue ?? ''"
    :label="label"
    :hint="hint"
    :persistent-hint="hint !== undefined"
    :hide-details="hint === undefined"
    :clearable="clearable"
    density="compact"
    data-test="icon-picker"
    @update:model-value="(value: string | null) => emit('update:modelValue', value ?? '')"
  >
    <template #prepend-inner><GameIcon :name="previewName" :size="20" :style="color ? { color } : undefined" /></template>
    <template #append-inner>
      <VBtn icon="mdi-view-grid-outline" size="x-small" variant="text" :title="getText({ key: 'iconPicker.browse' })" :aria-label="getText({ key: 'iconPicker.browse' })" data-test="icon-picker-open" @click="open = true" />
    </template>
  </VTextField>

  <VDialog v-model="open" max-width="760" scrollable>
    <VCard :title="getText({ key: 'iconPicker.title' })" data-test="icon-picker-dialog">
      <VCardText>
        <VTextField
          v-model="search"
          :label="getText({ key: 'iconPicker.search' })"
          prepend-inner-icon="mdi-magnify"
          density="compact"
          clearable
          autofocus
          class="mb-2"
          data-test="icon-picker-search"
        />
        <p class="count">{{ getText({ key: "iconPicker.count", params: { n: shownCount } }) }}</p>
        <p v-if="shownCount === 0" class="count">{{ getText({ key: "iconPicker.none" }) }}</p>
        <section v-for="group in groups" :key="group.prefix" class="set">
          <h4 class="set-title">{{ SET_TITLES[group.prefix] ?? group.prefix }}</h4>
          <div class="grid">
            <button
              v-for="name in group.names"
              :key="name"
              type="button"
              class="cell"
              :class="{ chosen: name === modelValue }"
              :title="name"
              :aria-label="name"
              :data-test="`icon-${name}`"
              @click="pick(name)"
            >
              <GameIcon :name="name" :size="28" />
              <span class="cell-name">{{ shortName(group.prefix, name) }}</span>
            </button>
          </div>
        </section>
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn variant="text" @click="open = false">{{ getText({ key: "iconPicker.close" }) }}</VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>

<style scoped>
.count {
  font-size: 0.75rem;
  opacity: 0.7;
  margin: 0 0 8px;
}
.set + .set {
  margin-top: 12px;
}
.set-title {
  margin: 0 0 6px;
  font-size: 0.85rem;
}
.grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(84px, 1fr));
  gap: 6px;
}
.cell {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 4px;
  padding: 8px 4px;
  border: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
  border-radius: 4px;
  background: transparent;
  color: inherit;
  cursor: pointer;
}
.cell:hover,
.cell:focus-visible,
.cell.chosen {
  border-color: rgb(var(--v-theme-primary));
  outline: none;
}
.cell-name {
  max-width: 100%;
  font-size: 0.62rem;
  line-height: 1.1;
  text-align: center;
  overflow-wrap: anywhere;
}
</style>
