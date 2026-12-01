<script setup lang="ts">
import { computed, ref } from "vue";
import { clientCommand, KEY_PLACEHOLDER, mcpUrl } from "@/game/mcpTab";
import { getText } from "@/helpers";

/** The address of the server, built from this page's own origin, and the command that connects Claude Code to it, with the key as a placeholder. Each can be copied. */
const props = defineProps<{ path: string }>();

const url = computed(() => mcpUrl(window.location.origin, props.path));
const command = computed(() => clientCommand(url.value));
const copied = ref<"" | "url" | "command">("");

async function copy(what: "url" | "command") {
  try {
    await navigator.clipboard.writeText(what === "url" ? url.value : command.value);
    copied.value = what;
    setTimeout(() => (copied.value = ""), 2000);
  } catch {
    // Without clipboard access the text is still there to select.
  }
}
</script>

<template>
  <section data-test="mcp-address">
    <h3 class="text-subtitle-1 mb-1">{{ getText({ key: "adminMcp.addressTitle" }) }}</h3>
    <p class="text-caption mb-1">{{ getText({ key: "adminMcp.addressHint" }) }}</p>
    <div class="d-flex align-center ga-2 mb-3">
      <code class="line" data-test="mcp-url">{{ url }}</code>
      <VBtn size="small" variant="tonal" data-test="mcp-copy-url" @click="copy('url')">
        {{ getText({ key: copied === "url" ? "adminMcp.copied" : "adminMcp.copy" }) }}
      </VBtn>
    </div>
    <h4 class="text-subtitle-2 mb-1">{{ getText({ key: "adminMcp.commandTitle" }) }}</h4>
    <p class="text-caption mb-1">{{ getText({ key: "adminMcp.commandHint", params: { placeholder: KEY_PLACEHOLDER } }) }}</p>
    <div class="d-flex align-center ga-2">
      <code class="line" data-test="mcp-command">{{ command }}</code>
      <VBtn size="small" variant="tonal" data-test="mcp-copy-command" @click="copy('command')">
        {{ getText({ key: copied === "command" ? "adminMcp.copied" : "adminMcp.copy" }) }}
      </VBtn>
    </div>
  </section>
</template>

<style scoped>
.line {
  flex: 1;
  min-width: 0;
  overflow-wrap: anywhere;
  padding: 4px 8px;
  border-radius: 4px;
  background: rgba(var(--v-theme-on-surface), 0.06);
  font-size: 0.85rem;
}
</style>
