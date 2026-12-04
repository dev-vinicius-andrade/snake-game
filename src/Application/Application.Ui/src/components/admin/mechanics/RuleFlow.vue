<script setup lang="ts">
/**
 * The rule as a fixed flow, left to right: When (the trigger) → Only if (the condition) → Then (the effects), with arrows between. When the flow
 * is narrower than 900px the columns stack top to bottom and the arrows point down. No canvas, nothing to drag.
 */
</script>

<template>
  <div class="rule-flow-frame">
    <div class="rule-flow" data-test="rule-flow">
      <section class="flow-column" data-section="trigger"><slot name="when" /></section>
      <VIcon class="flow-arrow" icon="mdi-arrow-right" aria-hidden="true" />
      <section class="flow-column" data-section="condition"><slot name="condition" /></section>
      <VIcon class="flow-arrow" icon="mdi-arrow-right" aria-hidden="true" />
      <section class="flow-column" data-section="effects"><slot name="then" /></section>
    </div>
  </div>
</template>

<style scoped>
.rule-flow-frame {
  container-type: inline-size;
  margin-top: 16px;
}
.rule-flow {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto minmax(0, 2fr) auto minmax(0, 1.6fr);
  align-items: start;
  gap: 8px;
}
.flow-column {
  min-width: 0;
}
.flow-arrow {
  align-self: start;
  margin-top: 12px;
  opacity: 0.6;
}
@container (max-width: 899px) {
  .rule-flow {
    grid-template-columns: minmax(0, 1fr);
  }
  .flow-arrow {
    justify-self: center;
    transform: rotate(90deg);
  }
}
</style>
