<script setup lang="ts">
import SortableHeader from "@/components/admin/SortableHeader.vue";
import { useLocale } from "@/composables/useLocale";
import { useSortableTable, type SortColumn } from "@/composables/useSortableTable";
import { canLoadMore, summaryLines, whenLabel, type McpHistory, type McpHistoryItem } from "@/game/mcpTab";
import { getText } from "@/helpers";

/**
 * The changes made through MCP, newest first: when, which key (its label), the tool, what changed, and whether it was applied or refused (with why).
 * Each column sorts the changes loaded so far; the server hands them a page at a time, so one that "load more" brings in later joins the sort then.
 */
const props = defineProps<{ history: McpHistory; loading: boolean }>();
defineEmits<{ (event: "more"): void }>();

const { locale } = useLocale();

const outcomeLabel = (outcome: string) => (outcome === "applied" || outcome === "refused" ? getText({ key: `adminMcp.${outcome}` }) : outcome);

const columns: SortColumn<McpHistoryItem>[] = [
  { key: "at", type: "date" },
  { key: "keyLabel", type: "text" },
  { key: "tool", type: "text" },
  { key: "summary", type: "text" },
  { key: "outcome", type: "text", value: (entry) => outcomeLabel(entry.outcome) },
];
const table = useSortableTable(() => props.history.items, columns, { locale });
</script>

<template>
  <section data-test="mcp-history">
    <h3 class="text-subtitle-1 mb-1">{{ getText({ key: "adminMcp.historyTitle" }) }}</h3>
    <p class="text-caption mb-2">{{ getText({ key: "adminMcp.historyHint" }) }}</p>
    <VAlert v-if="!history.stored" type="warning" variant="tonal" density="compact" data-test="mcp-not-stored">
      {{ getText({ key: "adminMcp.notStored" }) }}
      <span v-if="history.note">{{ history.note }}</span>
    </VAlert>
    <div v-else-if="history.items.length === 0" data-test="mcp-history-empty">{{ getText({ key: "adminMcp.historyEmpty" }) }}</div>
    <template v-else>
      <VTable density="compact">
        <thead>
          <tr>
            <SortableHeader :label="getText({ key: 'adminMcp.colWhen' })" v-bind="table.header('at')" @toggle="table.toggle('at')" />
            <SortableHeader :label="getText({ key: 'adminMcp.colKey' })" v-bind="table.header('keyLabel')" @toggle="table.toggle('keyLabel')" />
            <SortableHeader :label="getText({ key: 'adminMcp.colTool' })" v-bind="table.header('tool')" @toggle="table.toggle('tool')" />
            <SortableHeader :label="getText({ key: 'adminMcp.colWhat' })" v-bind="table.header('summary')" @toggle="table.toggle('summary')" />
            <SortableHeader :label="getText({ key: 'adminMcp.colOutcome' })" v-bind="table.header('outcome')" @toggle="table.toggle('outcome')" />
          </tr>
        </thead>
        <tbody>
          <tr v-for="entry in table.sortedRows.value" :key="entry.id" :data-test="`mcp-change-${entry.id}`">
            <td class="nowrap">{{ whenLabel(entry.at, locale) }}</td>
            <td class="nowrap">{{ entry.keyLabel }}</td>
            <td><code>{{ entry.tool }}</code></td>
            <td>
              <div v-for="(line, index) in summaryLines(entry.summary)" :key="index" class="wrap">{{ line }}</div>
            </td>
            <td>
              <VChip size="x-small" label :color="entry.outcome === 'applied' ? 'success' : 'error'">
                {{ outcomeLabel(entry.outcome) }}
              </VChip>
              <div v-if="entry.reason" class="text-caption wrap">{{ entry.reason }}</div>
            </td>
          </tr>
        </tbody>
      </VTable>
      <div class="d-flex align-center ga-3 mt-2">
        <span class="text-caption">{{ getText({ key: "adminMcp.shown", params: { shown: history.items.length, total: history.total } }) }}</span>
        <VBtn v-if="canLoadMore(history)" size="small" variant="tonal" :loading="loading" data-test="mcp-load-more" @click="$emit('more')">
          {{ getText({ key: "adminMcp.loadMore" }) }}
        </VBtn>
      </div>
    </template>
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
