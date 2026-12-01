<script setup lang="ts">
import { computed } from "vue";
import { getText } from "@/helpers";
import type { VaultCompass } from "@/render/vault";

const props = defineProps<{ compass: VaultCompass | null }>();

/** The arrow glyph points right at angle 0; rotating by the angle points it at the vault. */
const arrowStyle = computed(() => ({ transform: `rotate(${props.compass?.angle ?? 0}rad)` }));
const text = computed(() =>
  getText({
    key: "game.vault.hint",
    params: {
      percent: Math.round((props.compass?.hpRatio ?? 0) * 100),
      meters: Math.round((props.compass?.distance ?? 0) / 10),
      seconds: Math.ceil((props.compass?.msLeft ?? 0) / 1000),
    },
  })
);
</script>

<template>
  <div v-if="compass" class="vault-hint" role="status">
    <span class="vault-arrow" :style="arrowStyle" aria-hidden="true">&#10148;</span>
    <span>{{ text }}</span>
  </div>
</template>

<style scoped>
.vault-hint {
  position: fixed;
  z-index: 10;
  top: 274px;
  left: 50%;
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 4px 10px;
  color: #ffe08a;
  font-family: monospace;
  font-size: 14px;
  background: rgba(11, 13, 23, 0.78);
  border: 2px solid #7f8aa1;
  transform: translateX(-50%);
  pointer-events: none;
}
.vault-arrow {
  display: inline-block;
  font-size: 18px;
}
</style>
