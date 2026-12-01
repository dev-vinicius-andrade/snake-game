<script setup lang="ts">
/**
 * The bottom centre of the screen: the life bar right above whatever the default slot holds (the perks). It is its own block, so the
 * bar stays where it is while the perks wrap into more rows (they grow upward from the bottom, the bar rides above them), and it is
 * there with no perk at all. It lets touches through, so it never takes the thumb of the stick under it; what inside it must be
 * touched or hovered (the perk tooltips) asks for it.
 */
</script>

<template>
  <div class="dock" data-test="bottom-dock">
    <slot name="life" />
    <slot />
  </div>
</template>

<style scoped>
.dock {
  position: fixed;
  z-index: 10;
  bottom: 8px;
  left: 50%;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 6px;
  width: max-content;
  max-width: min(60vw, 520px);
  transform: translateX(-50%);
  pointer-events: none;
}
/* On a phone the round buttons of the touch controls take 96 px at the right, and the leave button the left: the dock stays between them. */
@media (max-width: 600px) {
  .dock {
    max-width: calc(100vw - 216px);
  }
}
</style>
