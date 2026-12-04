<script setup lang="ts">
import { getText } from "@/helpers";

/**
 * The settings of one part of a rule (a box of the chain, or the identity) in a dialog. The fields inside edit the rule being edited as they
 * change, so there is nothing to apply: Done, Escape, Ctrl+Enter or a click outside close it.
 */
defineProps<{ open: boolean; title: string; testKey: string }>();
const emit = defineEmits<{ (event: "close"): void }>();

function onKeydown(event: KeyboardEvent) {
  if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) {
    event.preventDefault();
    emit("close");
  }
}
</script>

<template>
  <VDialog :model-value="open" max-width="560" scrollable @update:model-value="(value: boolean) => !value && emit('close')" @keydown="onKeydown">
    <VCard :title="title" :data-test="`chain-dialog-${testKey}`">
      <VCardText>
        <slot />
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn :data-test="`chain-done-${testKey}`" :title="getText({ key: 'admin.mechanics.chain.doneHint' })" @click="emit('close')">{{ getText({ key: "admin.mechanics.chain.done" }) }}</VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>
