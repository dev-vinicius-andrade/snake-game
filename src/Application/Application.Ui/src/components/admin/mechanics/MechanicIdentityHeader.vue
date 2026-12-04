<script setup lang="ts">
import type { RuleStatus } from "@/game/ruleMechanics";
import { getText } from "@/helpers";
import MechanicStatusMenu from "./MechanicStatusMenu.vue";

/**
 * The rule's identity on one line: its id, its English name and its status (the status menu), with a pencil that opens the id, the names and
 * the description. A problem of the check in any of those marks the pencil.
 */
defineProps<{ id: string; name: string; status: RuleStatus; problem: boolean }>();
const emit = defineEmits<{ (event: "edit"): void; (event: "status", status: RuleStatus): void }>();
</script>

<template>
  <div class="identity-header" data-section="identity">
    <code class="identity-id" :class="{ 'identity-id--problem': problem }" data-test="mechanic-header-id">{{ id }}</code>
    <span class="identity-name" :class="{ 'identity-name--empty': !name }" data-test="mechanic-header-name">{{ name || getText({ key: "admin.mechanics.chain.noName" }) }}</span>
    <MechanicStatusMenu :status="status" @change="(value: RuleStatus) => emit('status', value)" />
    <VBtn
      icon="mdi-pencil"
      size="small"
      variant="text"
      :color="problem ? 'error' : undefined"
      :aria-label="getText({ key: 'admin.mechanics.chain.editIdentity' })"
      :title="getText({ key: 'admin.mechanics.chain.editIdentity' })"
      :data-problem="problem ? 'true' : undefined"
      data-test="mechanic-edit-identity"
      @click="emit('edit')"
    />
    <template v-if="problem">
      <span class="identity-alert" aria-hidden="true">!</span>
      <span class="d-sr-only">{{ getText({ key: "admin.mechanics.chain.hasProblems" }) }}</span>
    </template>
  </div>
</template>

<style scoped>
.identity-header {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  min-width: 0;
}
/* The name takes its own line when the row is tight, so id, status and pencil stay legible (F13). */
.identity-name {
  flex: 1 1 200px;
}
.identity-id {
  padding: 2px 6px;
  border: 2px solid var(--snake-line);
  font-size: 0.8125rem;
}
.identity-id--problem {
  border-color: var(--snake-red);
}
.identity-name {
  min-width: 0;
  overflow-wrap: anywhere;
}
.identity-name--empty {
  color: var(--snake-muted);
}
.identity-alert {
  color: var(--snake-red);
  font-family: var(--snake-pixel-font);
  font-size: 0.6rem;
}
</style>
