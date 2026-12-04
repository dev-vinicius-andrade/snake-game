<script setup lang="ts">
import { RULE_STATUSES, type RuleStatus } from "@/game/ruleMechanics";
import { getText } from "@/helpers";

/**
 * The status of a rule mechanic as a chip, which opens a menu to change it: Off (a draft), Trial (only where a room switches it on), Live (every
 * room unless one switches it off). Any admin may put a rule Live (docs/research/CONFIG_ENGINE.md, 3c).
 */
const props = defineProps<{ status: RuleStatus; disabled?: boolean }>();
const emit = defineEmits<{ (event: "change", value: RuleStatus): void }>();

/** Status as color under the One Meaning Rule: amber is reward and green is action, so neither marks a status. Off is dim (no color), Trial is signal blue (information), Live keeps its own color and takes a green bezel (the selected state's treatment). */
const COLORS: Record<RuleStatus, string | undefined> = { Off: undefined, Trial: "info", Live: undefined };

function pick(status: RuleStatus) {
  if (status !== props.status) emit("change", status);
}
</script>

<template>
  <VMenu :disabled="disabled">
    <template #activator="{ props: activator }">
      <VTooltip :text="getText({ key: `admin.mechanics.statusHint.${status}` })" location="bottom" max-width="320">
        <template #activator="{ props: tooltip }">
          <VChip v-bind="{ ...activator, ...tooltip }" size="small" label :color="COLORS[status]" :class="{ 'status-live': status === 'Live' }" :data-status="status" data-test="mechanic-status" @click.stop>
            {{ getText({ key: `admin.mechanics.status.${status}` }) }}
            <VIcon end size="small">mdi-menu-down</VIcon>
          </VChip>
        </template>
      </VTooltip>
    </template>
    <VList density="compact" max-width="320">
      <VListItem v-for="choice in RULE_STATUSES" :key="choice" :active="choice === status" :data-test="`mechanic-status-${choice}`" @click="pick(choice)">
        <VListItemTitle>{{ getText({ key: `admin.mechanics.status.${choice}` }) }}</VListItemTitle>
        <VListItemSubtitle class="status-hint">{{ getText({ key: `admin.mechanics.statusHint.${choice}` }) }}</VListItemSubtitle>
      </VListItem>
    </VList>
  </VMenu>
</template>

<style scoped>
.status-hint {
  white-space: normal;
}
.status-live {
  border: 2px solid rgb(var(--v-theme-primary)) !important;
}
</style>
