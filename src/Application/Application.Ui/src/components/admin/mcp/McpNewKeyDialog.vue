<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from "vue";
import type { useAdminMcpKeys } from "@/composables/useAdminMcpKeys";
import { DEFAULT_LIMITS, clientCommandWithKey, labelProblem, speaksForOwnerWhenMade, type McpKeyLevel } from "@/game/mcpKeys";
import { mcpUrl } from "@/game/mcpTab";
import { getText } from "@/helpers";

/**
 * Makes a key: a label, a level and an expiry; then shows the key once, with the command that connects Claude Code with it, each to copy. Only the owner opens
 * it, so an admin key made here acts as the owner, and the dialog says so when that level is chosen. The key lives only in
 * the composable's `revealed` while this dialog is open, and is forgotten when it closes (or goes away): it is never stored, put in the URL or logged.
 */
const props = defineProps<{ keys: ReturnType<typeof useAdminMcpKeys>; path: string }>();
const emit = defineEmits<{ (event: "close"): void; (event: "created"): void }>();

const label = ref("");
const level = ref<McpKeyLevel>("read");
const expiry = ref("90d");
const touched = ref(false);
const copied = ref<"" | "key" | "command">("");

const limits = computed(() => props.keys.list.value?.limits ?? DEFAULT_LIMITS);
const revealed = computed(() => props.keys.revealed.value);
const problem = computed(() => labelProblem(label.value, props.keys.list.value?.keys ?? [], limits.value.maxLabel));
const problemText = computed(() => (touched.value && problem.value ? getText({ key: `adminMcp.keys.problems.${problem.value}`, params: { max: limits.value.maxLabel } }) : ""));
const errorText = computed(() => (props.keys.error.value ? getText({ key: `adminMcp.keys.errors.${props.keys.error.value}` }) : ""));
const command = computed(() => (revealed.value ? clientCommandWithKey(mcpUrl(window.location.origin, props.path), revealed.value.key) : ""));
const levels = computed(() => [
  { title: getText({ key: "adminMcp.keys.levelReadHint" }), value: "read" },
  { title: getText({ key: "adminMcp.keys.levelAdminHint" }), value: "admin" },
]);
const expiries = computed(() => limits.value.expiries.map((name) => ({ title: getText({ key: `adminMcp.keys.expiry.${name}` }), value: name })));

async function submit() {
  touched.value = true;
  if (problem.value) return;
  if (await props.keys.create({ label: label.value.trim(), level: level.value, expiry: expiry.value })) emit("created");
}

async function copy(what: "key" | "command") {
  const text = what === "key" ? revealed.value?.key : command.value;
  if (!text) return;
  try {
    await navigator.clipboard.writeText(text);
    copied.value = what;
    setTimeout(() => (copied.value = ""), 2000);
  } catch {
    // Without clipboard access the key is still there to select.
  }
}

function close() {
  props.keys.forget();
  emit("close");
}

onBeforeUnmount(() => props.keys.forget());
</script>

<template>
  <VDialog :model-value="true" max-width="640" :persistent="revealed !== null" @update:model-value="close">
    <VCard :title="getText({ key: 'adminMcp.keys.dialogTitle' })" data-test="mcp-new-key-dialog">
      <VCardText v-if="!revealed">
        <VTextField
          v-model="label"
          :label="getText({ key: 'adminMcp.keys.label' })"
          :hint="getText({ key: 'adminMcp.keys.labelHint' })"
          persistent-hint
          :counter="limits.maxLabel"
          :error-messages="problemText"
          autocomplete="off"
          data-test="mcp-key-label"
          class="mb-3"
          @blur="touched = true"
          @keyup.enter="submit"
        />
        <VSelect v-model="level" :items="levels" :label="getText({ key: 'adminMcp.keys.levelLabel' })" data-test="mcp-key-level" class="mb-1" />
        <VAlert v-if="speaksForOwnerWhenMade(level)" type="info" variant="tonal" density="compact" class="mb-3" data-test="mcp-key-owner-note">
          {{ getText({ key: "adminMcp.keys.ownerKeyNote" }) }}
        </VAlert>
        <VSelect v-model="expiry" :items="expiries" :label="getText({ key: 'adminMcp.keys.expiryLabel' })" data-test="mcp-key-expiry" />
        <div v-if="errorText" class="text-error mt-2" role="alert" data-test="mcp-key-error">{{ errorText }}</div>
      </VCardText>
      <VCardText v-else data-test="mcp-key-revealed">
        <VAlert type="warning" variant="tonal" density="compact" class="mb-3" data-test="mcp-key-once">{{ getText({ key: "adminMcp.keys.shownOnce" }) }}</VAlert>
        <h4 class="text-subtitle-2 mb-1">{{ getText({ key: "adminMcp.keys.yourKey" }) }}</h4>
        <div class="d-flex align-center ga-2 mb-3">
          <code class="line" data-test="mcp-key-value">{{ revealed.key }}</code>
          <VBtn size="small" variant="tonal" data-test="mcp-copy-key" @click="copy('key')">
            {{ getText({ key: copied === "key" ? "adminMcp.keys.copied" : "adminMcp.keys.copy" }) }}
          </VBtn>
        </div>
        <h4 class="text-subtitle-2 mb-1">{{ getText({ key: "adminMcp.keys.command" }) }}</h4>
        <div class="d-flex align-center ga-2">
          <code class="line" data-test="mcp-key-command">{{ command }}</code>
          <VBtn size="small" variant="tonal" data-test="mcp-copy-key-command" @click="copy('command')">
            {{ getText({ key: copied === "command" ? "adminMcp.keys.copied" : "adminMcp.keys.copy" }) }}
          </VBtn>
        </div>
      </VCardText>
      <VCardActions>
        <VSpacer />
        <template v-if="!revealed">
          <VBtn @click="close">{{ getText({ key: "adminMcp.keys.cancel" }) }}</VBtn>
          <VBtn color="primary" :loading="keys.busy.value" data-test="mcp-key-create" @click="submit">{{ getText({ key: "adminMcp.keys.create" }) }}</VBtn>
        </template>
        <VBtn v-else color="primary" data-test="mcp-key-done" @click="close">{{ getText({ key: "adminMcp.keys.done" }) }}</VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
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
  user-select: all;
}
</style>
