<script setup lang="ts">
import { getText } from "@/helpers";

/** The level of a player, next to its name. Shows nothing without a level (a snake that played without an account). */
defineProps<{ level?: number | null }>();
</script>

<template>
  <span v-if="level" class="level-tag" data-test="level-tag" :title="getText({ key: 'progress.levelTitle', params: { level } })">
    {{ getText({ key: "progress.levelShort", params: { level } }) }}
  </span>
</template>

<style scoped>
.level-tag {
  display: inline-block;
  padding: 0 4px;
  margin-left: 6px;
  font-size: 0.75em;
  line-height: 1.5;
  white-space: nowrap;
  vertical-align: middle;
  border: 1px solid currentColor;
  border-radius: 3px;
  opacity: 0.8;
}
</style>
