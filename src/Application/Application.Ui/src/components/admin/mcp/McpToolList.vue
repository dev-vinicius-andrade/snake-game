<script setup lang="ts">
import { computed, ref } from "vue";
import { filterTools, groupTools, type McpTool } from "@/game/mcpTab";
import { getText } from "@/helpers";

/**
 * The tools the server offers, in two groups (read, write), as the server lists them: name, description, the key level, a mark for the ones that take two calls,
 * and the inputs on expand. Names and descriptions are the server's own English text, shown as text.
 */
const props = defineProps<{ tools: McpTool[] }>();

const query = ref("");
const groups = computed(() => groupTools(filterTools(props.tools, query.value ?? "")));
const none = computed(() => groups.value.read.length + groups.value.write.length === 0);
</script>

<template>
  <section data-test="mcp-tools">
    <h3 class="text-subtitle-1 mb-1">
      {{ getText({ key: "adminMcp.toolsTitle" }) }}
      <span class="text-caption">{{ getText({ key: "adminMcp.toolsCount", params: { count: tools.length } }) }}</span>
    </h3>
    <p class="text-caption mb-2">{{ getText({ key: "adminMcp.toolsHint" }) }}</p>
    <VTextField v-model="query" density="compact" variant="outlined" hide-details clearable :label="getText({ key: 'adminMcp.filter' })" class="mb-3" data-test="mcp-filter" />
    <div v-if="none" class="my-2" data-test="mcp-no-match">{{ getText({ key: "adminMcp.noMatch" }) }}</div>
    <template v-for="group in (['read', 'write'] as const)" :key="group">
      <div v-if="groups[group].length > 0" :data-test="`mcp-group-${group}`">
        <h4 class="text-subtitle-2 mt-2 mb-1">{{ getText({ key: group === "read" ? "adminMcp.groupRead" : "adminMcp.groupWrite" }) }} ({{ groups[group].length }})</h4>
        <VExpansionPanels variant="accordion">
          <VExpansionPanel v-for="tool in groups[group]" :key="tool.name" :data-test="`mcp-tool-${tool.name}`">
            <VExpansionPanelTitle>
              <div class="title">
                <div class="d-flex flex-wrap align-center ga-2">
                  <code class="name">{{ tool.name }}</code>
                  <VChip size="x-small" label :color="tool.level === 'admin' ? 'warning' : undefined">
                    {{ getText({ key: tool.level === "admin" ? "adminMcp.levelAdmin" : "adminMcp.levelRead" }) }}
                  </VChip>
                  <VChip v-if="tool.twoCalls" size="x-small" label color="primary" data-test="mcp-two-calls">{{ getText({ key: "adminMcp.twoCalls" }) }}</VChip>
                  <VChip v-else-if="tool.kind === 'write'" size="x-small" label data-test="mcp-one-call">{{ getText({ key: "adminMcp.oneCall" }) }}</VChip>
                </div>
                <div class="text-body-2 description">{{ tool.description }}</div>
              </div>
            </VExpansionPanelTitle>
            <VExpansionPanelText>
              <div class="text-caption mb-1">{{ getText({ key: "adminMcp.inputs" }) }}</div>
              <div v-if="tool.inputs.length === 0" class="text-body-2">{{ getText({ key: "adminMcp.noInputs" }) }}</div>
              <ul v-else class="inputs">
                <li v-for="input in tool.inputs" :key="input.name" :data-test="`mcp-input-${tool.name}-${input.name}`">
                  <code>{{ input.name }}</code>
                  <span class="text-caption"> {{ input.type }}, {{ getText({ key: input.required ? "adminMcp.required" : "adminMcp.optional" }) }}</span>
                  <div v-if="input.description" class="text-body-2">{{ input.description }}</div>
                </li>
              </ul>
            </VExpansionPanelText>
          </VExpansionPanel>
        </VExpansionPanels>
      </div>
    </template>
  </section>
</template>

<style scoped>
.title {
  min-width: 0;
}
.name {
  font-weight: 600;
}
.description {
  margin-top: 2px;
  opacity: 0.85;
  overflow-wrap: anywhere;
}
.inputs {
  padding-left: 1.25rem;
}
.inputs li + li {
  margin-top: 6px;
}
</style>
