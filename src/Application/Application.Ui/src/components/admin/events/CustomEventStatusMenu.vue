<script setup lang="ts">
import type { CustomEventStatus } from "@/game/customEventForm";
import { getText } from "@/helpers";

/**
 * The status of a custom event as a chip, which opens a menu to change it: Off (a draft), Trial (only where an admin switched it on), Live
 * (every room by its schedule). Only the owner puts an event Live, so Live is greyed out with a hint for anyone else; taking one off Live
 * is open to every admin.
 */
const props = defineProps<{ status: CustomEventStatus; isOwner: boolean; disabled?: boolean }>();
const emit = defineEmits<{ (event: "change", value: CustomEventStatus): void }>();

const STATUSES: CustomEventStatus[] = ["Off", "Trial", "Live"];
const COLORS: Record<CustomEventStatus, string | undefined> = { Off: undefined, Trial: "warning", Live: "success" };

const blocked = (status: CustomEventStatus) => status === "Live" && !props.isOwner;

function pick(status: CustomEventStatus) {
  if (status !== props.status && !blocked(status)) emit("change", status);
}
</script>

<template>
  <VMenu :disabled="disabled">
    <template #activator="{ props: activator }">
      <VChip v-bind="activator" size="small" label :color="COLORS[status]" :data-status="status" data-test="event-status">
        {{ getText({ key: `adminEvents.status.${status}` }) }}
        <VIcon end size="small">mdi-menu-down</VIcon>
      </VChip>
    </template>
    <VList density="compact" max-width="320">
      <VListItem
        v-for="choice in STATUSES"
        :key="choice"
        :active="choice === status"
        :disabled="blocked(choice)"
        :data-test="`event-status-${choice}`"
        @click="pick(choice)"
      >
        <VListItemTitle>{{ getText({ key: `adminEvents.status.${choice}` }) }}</VListItemTitle>
        <VListItemSubtitle class="status-hint">
          {{ getText({ key: blocked(choice) ? "adminEvents.liveOwnerOnly" : `adminEvents.statusHint.${choice}` }) }}
        </VListItemSubtitle>
      </VListItem>
    </VList>
  </VMenu>
</template>

<style scoped>
.status-hint {
  white-space: normal;
}
</style>
