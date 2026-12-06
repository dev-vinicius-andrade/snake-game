<script setup lang="ts">
import { getText } from "@/helpers";
import type { ChainBoxView, ChainPart } from "@/game/ruleChain";

/**
 * The settings of one part of a rule (a box of the chain, or the identity) in a dialog. The fields inside edit the rule being edited as they
 * change, so there is nothing to apply: Done, Escape, Ctrl+Enter or a click outside close it. When the chain is passed, a mini strip of it
 * stays visible under the title, with the open part marked, so editing one part never hides the whole rule (F18).
 */
defineProps<{ open: boolean; title: string; testKey: string; steps?: ChainBoxView[]; pace?: ChainBoxView; selected?: ChainPart | null }>();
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
        <div v-if="steps && pace" class="mini-chain" data-test="mini-chain">
          <template v-for="(box, index) in [...steps, pace]" :key="box.part">
            <span v-if="index > 0" class="mini-arrow" aria-hidden="true">→</span>
            <button
              type="button"
              class="mini-box"
              :class="{ 'mini-box--open': box.part === selected, 'mini-box--problem': box.problem }"
              :data-test="`mini-box-${box.part}`"
              @click="emit('close')"
            >
              {{ box.caption }}
            </button>
          </template>
        </div>
        <slot />
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn :data-test="`chain-done-${testKey}`" :title="getText({ key: 'admin.mechanics.chain.doneHint' })" @click="emit('close')">{{ getText({ key: "admin.mechanics.chain.done" }) }}</VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>

<style scoped>
.mini-chain {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  margin-bottom: 12px;
}
.mini-arrow {
  color: var(--snake-muted);
  font-size: 0.8125rem;
}
.mini-box {
  padding: 2px 8px;
  border: 2px solid var(--snake-line);
  background: none;
  color: inherit;
  font-family: var(--snake-pixel-font);
  font-size: 0.65rem;
  cursor: pointer;
}
.mini-box--open {
  border-color: rgb(var(--v-theme-primary));
}
.mini-box--problem {
  border-color: var(--snake-red);
}
</style>
