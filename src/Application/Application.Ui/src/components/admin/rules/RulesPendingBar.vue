<script setup lang="ts">
import { pendingText } from "@/game/rulesView";
import { getText } from "@/helpers";

/** The bar at the bottom of the Rules tab while there are edits: how many, discard them, save them. */
defineProps<{ count: number; hasErrors: boolean; saving: boolean }>();
const emit = defineEmits<{ (event: "discard"): void; (event: "save"): void }>();
</script>

<template>
  <div class="rules-pending" role="region" data-test="rules-pending">
    <span data-test="rules-pending-count">{{ getText(pendingText(count)) }}</span>
    <span v-if="hasErrors" class="text-error text-caption">{{ getText({ key: "admin.rules.fixErrors" }) }}</span>
    <VSpacer />
    <VBtn :disabled="saving" data-test="rules-discard" @click="emit('discard')">{{ getText({ key: "admin.rules.discard" }) }}</VBtn>
    <VBtn color="primary" :disabled="hasErrors" :loading="saving" data-test="rules-save" @click="emit('save')">{{ getText({ key: "admin.rules.save" }) }}</VBtn>
  </div>
</template>

<style scoped>
.rules-pending {
  position: sticky;
  bottom: 0;
  z-index: 2;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px 12px;
  padding: 12px 16px;
  margin-top: 16px;
  background: rgb(var(--v-theme-surface));
  border-top: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
}
</style>
