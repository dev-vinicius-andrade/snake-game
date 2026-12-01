<script setup lang="ts">
import { computed } from "vue";
import { getText } from "@/helpers";
import { keySources, type McpStatus } from "@/game/mcpTab";

/**
 * Whether the MCP server is on, how many keys of each level it accepts and where they come from (the deploy settings or this page; numbers only), and what to
 * do when it is off.
 */
const props = defineProps<{ status: McpStatus }>();

const sources = computed(() => keySources(props.status));
</script>

<template>
  <section data-test="mcp-status">
    <h3 class="text-subtitle-1 mb-1">{{ getText({ key: "adminMcp.statusTitle" }) }}</h3>
    <div class="d-flex align-center ga-2 mb-1">
      <VChip size="small" label :color="status.on ? 'success' : undefined" data-test="mcp-on-off">
        {{ getText({ key: status.on ? "adminMcp.on" : "adminMcp.off" }) }}
      </VChip>
      <span class="text-body-2" data-test="mcp-keys">{{ getText({ key: "adminMcp.keysLine", params: { read: status.keys.read, admin: status.keys.admin } }) }}</span>
    </div>
    <p class="text-caption mb-1" data-test="mcp-key-sources">
      {{ getText({ key: "adminMcp.keySources", params: { settings: sources.fromSettings, stored: sources.stored } }) }}
    </p>
    <VAlert v-if="!status.on" type="info" variant="tonal" density="compact" class="mb-2" data-test="mcp-off-help">
      {{ getText({ key: "adminMcp.offHelp", params: { read: "MCP_READ_KEY", admin: "MCP_ADMIN_KEY" } }) }}
    </VAlert>
    <div v-if="status.notes.length > 0" data-test="mcp-notes">
      <div class="text-caption">{{ getText({ key: "adminMcp.notesTitle" }) }}</div>
      <ul class="text-body-2 notes">
        <li v-for="(note, index) in status.notes" :key="index">{{ note }}</li>
      </ul>
    </div>
  </section>
</template>

<style scoped>
.notes {
  padding-left: 1.25rem;
}
</style>
