<script setup lang="ts">
import { computed, ref } from "vue";
import SortableHeader from "@/components/admin/SortableHeader.vue";
import type { useAdminMcpKeys } from "@/composables/useAdminMcpKeys";
import { useSortableTable, type SortColumn } from "@/composables/useSortableTable";
import { useLocale } from "@/composables/useLocale";
import { canRevoke, ownerChip, sortKeys, type McpKeyEntry } from "@/game/mcpKeys";
import { whenLabel } from "@/game/mcpTab";
import { getText } from "@/helpers";
import McpNewKeyDialog from "./McpNewKeyDialog.vue";
import McpRevokeKeyDialog from "./McpRevokeKeyDialog.vue";

/**
 * The keys of the MCP server: the list (label, level, how the key starts, dates, state) for any administrator, and for the owner (the site admin key) a new key
 * and revoking one. An admin key the owner made carries the owner chip: it acts as the owner. A key of the deploy settings is listed but changed there.
 * Nothing secret is ever in the list.
 */
const props = defineProps<{ keys: ReturnType<typeof useAdminMcpKeys>; path: string }>();
const emit = defineEmits<{ (event: "changed"): void; (event: "askKey"): void }>();

const { locale } = useLocale();

const list = computed(() => props.keys.list.value);
const entries = computed(() => sortKeys(list.value?.keys ?? []));
const canManage = computed(() => list.value?.canManage === true && list.value.available);
const hasSettingsKeys = computed(() => entries.value.some((entry) => entry.source === "settings"));
const errorText = computed(() => (props.keys.error.value ? getText({ key: `adminMcp.keys.errors.${props.keys.error.value}` }) : ""));

/**
 * The table sorts by every column but the revoke button. A key of the deploy settings has no dates, and a key that never expires no
 * expiry: those cells are empty, so last. Its own order (`sortKeys`) is the one a third click puts back.
 */
const columns: SortColumn<McpKeyEntry>[] = [
  { key: "label", type: "text" },
  { key: "level", type: "text", value: (entry) => getText({ key: `adminMcp.keys.level.${entry.level}` }) },
  { key: "prefix", type: "text" },
  { key: "createdAt", type: "date", value: (entry) => (entry.source === "page" ? entry.createdAt : null) },
  { key: "lastUsedAt", type: "date", value: (entry) => (entry.source === "page" ? entry.lastUsedAt : null) },
  { key: "expiresAt", type: "date", value: (entry) => (entry.source === "page" ? entry.expiresAt : null) },
  { key: "state", type: "text", value: (entry) => getText({ key: `adminMcp.keys.state.${entry.state}` }) },
];
const table = useSortableTable(entries, columns);

const creating = ref(false);
const revoking = ref<McpKeyEntry | null>(null);

const date = (iso: string | null, empty: string) => (iso ? whenLabel(iso, locale.value) : getText({ key: `adminMcp.keys.${empty}` }));

function openNew() {
  props.keys.clearError();
  creating.value = true;
}

function openRevoke(entry: McpKeyEntry) {
  props.keys.clearError();
  revoking.value = entry;
}

async function confirmRevoke() {
  const entry = revoking.value;
  if (!entry?.id) return;
  if (await props.keys.revoke(entry.id)) {
    revoking.value = null;
    emit("changed");
  }
}
</script>

<template>
  <section data-test="mcp-keys-section">
    <div class="d-flex align-center ga-2 mb-1">
      <h3 class="text-subtitle-1 flex-grow-1">{{ getText({ key: "adminMcp.keys.title" }) }}</h3>
      <VBtn v-if="canManage" size="small" color="primary" variant="tonal" data-test="mcp-new-key" @click="openNew">
        {{ getText({ key: "adminMcp.keys.newKey" }) }}
      </VBtn>
    </div>
    <p class="text-caption mb-2">{{ getText({ key: "adminMcp.keys.hint" }) }}</p>
    <VAlert v-if="list && !list.available" type="warning" variant="tonal" density="compact" class="mb-2" data-test="mcp-keys-unavailable">
      {{ getText({ key: "adminMcp.keys.unavailable" }) }}
      <span v-if="list.note">{{ list.note }}</span>
    </VAlert>
    <VAlert v-else-if="list && !list.canManage" type="info" variant="tonal" density="compact" class="mb-2" data-test="mcp-keys-not-owner">
      <div class="d-flex align-center flex-wrap ga-3">
        <span class="flex-grow-1">{{ getText({ key: "adminMcp.keys.notOwner" }) }}</span>
        <VBtn size="small" color="primary" variant="flat" data-test="mcp-keys-use-admin-key" @click="emit('askKey')">{{ getText({ key: "admin.useKey" }) }}</VBtn>
      </div>
    </VAlert>
    <div v-if="errorText && !creating && !revoking" class="text-error mb-2" role="alert" data-test="mcp-keys-error">{{ errorText }}</div>
    <div v-if="list && entries.length === 0" data-test="mcp-keys-empty">{{ getText({ key: "adminMcp.keys.empty" }) }}</div>
    <VTable v-else-if="entries.length > 0" density="compact">
      <thead>
        <tr>
          <SortableHeader :label="getText({ key: 'adminMcp.keys.colLabel' })" v-bind="table.header('label')" @toggle="table.toggle('label')" />
          <SortableHeader :label="getText({ key: 'adminMcp.keys.colLevel' })" v-bind="table.header('level')" @toggle="table.toggle('level')" />
          <SortableHeader :label="getText({ key: 'adminMcp.keys.colKey' })" v-bind="table.header('prefix')" @toggle="table.toggle('prefix')" />
          <SortableHeader :label="getText({ key: 'adminMcp.keys.colCreated' })" v-bind="table.header('createdAt')" @toggle="table.toggle('createdAt')" />
          <SortableHeader :label="getText({ key: 'adminMcp.keys.colLastUsed' })" v-bind="table.header('lastUsedAt')" @toggle="table.toggle('lastUsedAt')" />
          <SortableHeader :label="getText({ key: 'adminMcp.keys.colExpires' })" v-bind="table.header('expiresAt')" @toggle="table.toggle('expiresAt')" />
          <SortableHeader :label="getText({ key: 'adminMcp.keys.colState' })" v-bind="table.header('state')" @toggle="table.toggle('state')" />
          <th v-if="canManage" />
        </tr>
      </thead>
      <tbody>
        <tr v-for="entry in table.sortedRows.value" :key="entry.id ?? `settings-${entry.label}`" :data-test="`mcp-key-${entry.source}-${entry.label}`">
          <td class="wrap">{{ entry.label }}</td>
          <td class="nowrap">
            {{ getText({ key: `adminMcp.keys.level.${entry.level}` }) }}
            <VChip
              v-if="ownerChip(entry)"
              size="x-small"
              label
              color="primary"
              class="ml-1"
              :title="getText({ key: 'adminMcp.keys.ownerChipHint' })"
              :data-test="`mcp-key-owner-${entry.id}`"
            >
              {{ getText({ key: "adminMcp.keys.ownerChip" }) }}
            </VChip>
          </td>
          <td>
            <code v-if="entry.prefix">{{ entry.prefix }}…</code>
            <span v-else class="text-caption">{{ getText({ key: "adminMcp.keys.fromSettings" }) }}</span>
          </td>
          <td class="nowrap">{{ entry.source === "page" ? date(entry.createdAt, "notYet") : "" }}</td>
          <td class="nowrap">{{ entry.source === "page" ? date(entry.lastUsedAt, "notYet") : "" }}</td>
          <td class="nowrap">{{ entry.source === "page" ? date(entry.expiresAt, "never") : "" }}</td>
          <td>
            <VChip size="x-small" label :color="entry.state === 'active' ? 'success' : undefined">{{ getText({ key: `adminMcp.keys.state.${entry.state}` }) }}</VChip>
          </td>
          <td v-if="canManage">
            <VBtn v-if="canRevoke(entry)" size="x-small" variant="text" color="error" :data-test="`mcp-revoke-${entry.id}`" @click="openRevoke(entry)">
              {{ getText({ key: "adminMcp.keys.revoke" }) }}
            </VBtn>
          </td>
        </tr>
      </tbody>
    </VTable>
    <p v-if="hasSettingsKeys" class="text-caption mt-2" data-test="mcp-keys-settings-help">{{ getText({ key: "adminMcp.keys.settingsHelp" }) }}</p>

    <McpNewKeyDialog v-if="creating" :keys="keys" :path="path" @close="creating = false" @created="emit('changed')" />
    <McpRevokeKeyDialog :entry="revoking" :busy="keys.busy.value" :error="errorText" @cancel="revoking = null" @confirm="confirmRevoke" />
  </section>
</template>

<style scoped>
.nowrap {
  white-space: nowrap;
}
.wrap {
  overflow-wrap: anywhere;
}
</style>
