<script setup lang="ts">
import { getText } from "@/helpers";

/** What the server promises and what its keys cannot do, as the server says it (one place there: the page cannot say something else). */
defineProps<{ lines: string[] }>();
</script>

<template>
  <section v-if="lines.length > 0" data-test="mcp-guarantees">
    <h3 class="text-subtitle-1 mb-1">{{ getText({ key: "adminMcp.guaranteesTitle" }) }}</h3>
    <ul class="text-body-2 lines">
      <li v-for="(line, index) in lines" :key="index">{{ line }}</li>
    </ul>
  </section>
</template>

<style scoped>
.lines {
  padding-left: 1.25rem;
}
.lines li + li {
  margin-top: 4px;
}
</style>
