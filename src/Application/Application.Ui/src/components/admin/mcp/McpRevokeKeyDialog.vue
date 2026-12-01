<script setup lang="ts">
import type { McpKeyEntry } from "@/game/mcpKeys";
import { getText } from "@/helpers";

/** Asks before a key is revoked: it stops working at once, and it cannot be undone. */
defineProps<{ entry: McpKeyEntry | null; busy: boolean; error: string }>();
defineEmits<{ (event: "cancel"): void; (event: "confirm"): void }>();
</script>

<template>
  <VDialog :model-value="entry !== null" max-width="460" @update:model-value="$emit('cancel')">
    <VCard v-if="entry" :title="getText({ key: 'adminMcp.keys.revokeTitle' })" data-test="mcp-revoke-dialog">
      <VCardText>
        <p class="mb-2">{{ getText({ key: "adminMcp.keys.revokeText", params: { label: entry.label } }) }}</p>
        <code v-if="entry.prefix">{{ entry.prefix }}…</code>
        <div v-if="error" class="text-error mt-2" role="alert">{{ error }}</div>
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn @click="$emit('cancel')">{{ getText({ key: "adminMcp.keys.cancel" }) }}</VBtn>
        <VBtn color="error" :loading="busy" data-test="mcp-revoke-confirm" @click="$emit('confirm')">{{ getText({ key: "adminMcp.keys.revoke" }) }}</VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>
