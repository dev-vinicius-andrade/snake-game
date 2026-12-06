<script setup lang="ts">
import { computed, onMounted } from "vue";
import type { McpKeysHttp } from "@/composables/useAdminMcpKeys";
import type { useAdminMcp } from "@/composables/useAdminMcp";
import { useAdminMcpKeys } from "@/composables/useAdminMcpKeys";
import { getText } from "@/helpers";
import McpAddressCard from "./McpAddressCard.vue";
import McpGuarantees from "./McpGuarantees.vue";
import McpHistoryTable from "./McpHistoryTable.vue";
import McpKeysSection from "./McpKeysSection.vue";
import McpStatusCard from "./McpStatusCard.vue";
import McpToolList from "./McpToolList.vue";

/**
 * The MCP tab (docs/MCP.md): everything the MCP server offers an AI assistant, its keys, and what it has changed. It shows the status, the keys (made and revoked
 * here by the owner only), the address, the tools in two groups, the guarantees, and the history of changes. Only the keys can be changed here.
 */
const props = defineProps<{ mcp: ReturnType<typeof useAdminMcp>; keysHttp?: McpKeysHttp }>();
const emit = defineEmits<{ (event: "askKey"): void }>();

const keys = useAdminMcpKeys(props.keysHttp ? { http: props.keysHttp } : {});

const data = computed(() => props.mcp.data.value);
const loading = computed(() => props.mcp.status.value === "loading");
const errorText = computed(() => (props.mcp.error.value ? getText({ key: `adminMcp.errors.${props.mcp.error.value}` }) : ""));

function refresh() {
  void props.mcp.load();
  void keys.load();
}

onMounted(refresh);
</script>

<template>
  <div data-test="mcp-tab">
    <div class="d-flex align-center ga-2 mb-2">
      <p class="text-caption flex-grow-1 mb-0">{{ getText({ key: "adminMcp.hint" }) }}</p>
      <VBtn size="small" variant="text" :loading="loading" data-test="mcp-refresh" @click="refresh">{{ getText({ key: "admin.refresh" }) }}</VBtn>
    </div>
    <div v-if="errorText" class="text-error mb-2" role="alert" data-test="mcp-error">{{ errorText }}</div>
    <div v-if="!data && loading" role="status">{{ getText({ key: "adminMcp.loading" }) }}</div>
    <div v-if="data" class="d-flex flex-column ga-6">
      <McpStatusCard :status="data.status" />
      <McpKeysSection :keys="keys" :path="data.address" @changed="mcp.load" @ask-key="emit('askKey')" />
      <McpAddressCard :path="data.address" />
      <McpToolList :tools="data.tools" />
      <McpGuarantees :lines="data.guarantees" />
      <McpHistoryTable :history="data.history" :loading="mcp.loadingMore.value" @more="mcp.loadMore" />
    </div>
  </div>
</template>
