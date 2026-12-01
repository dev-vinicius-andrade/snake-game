<script setup lang="ts">
import { computed, ref, watch } from "vue";
import type { CustomEventOutcome, useAdminCustomEvents } from "@/composables/useAdminCustomEvents";
import type { AdminRoom } from "@/composables/useAdminRooms";
import type { CustomEventRecipe } from "@/game/customEventForm";
import { getText } from "@/helpers";

/**
 * Starts a custom event now in a room picked from the rooms list, to try it. When the room says "not now", the dialog says why it may be:
 * switched off there (a Trial event is off until it is switched on under Configure), nobody in the room, or it is already going.
 */
const props = defineProps<{ recipe: CustomEventRecipe | null; label: string; rooms: AdminRoom[]; events: ReturnType<typeof useAdminCustomEvents> }>();
const emit = defineEmits<{ (event: "close"): void }>();

const roomId = ref<string | null>(null);
const busy = ref(false);
const result = ref<CustomEventOutcome | null>(null);

watch(
  () => props.recipe,
  () => {
    result.value = null;
    roomId.value = props.rooms.find((room) => room.players > 0)?.id ?? props.rooms[0]?.id ?? null;
  },
  { immediate: true }
);

const roomItems = computed(() =>
  props.rooms.map((room) => ({
    value: room.id,
    title: `${room.name || getText({ key: "admin.public" })}${room.code ? ` (${room.code})` : ""} · ${getText({ key: "adminEvents.playersCount", params: { count: room.players } })}`,
  }))
);

async function start() {
  if (!props.recipe || !roomId.value) return;
  busy.value = true;
  result.value = (await props.events.startNow(props.recipe.id, roomId.value)).outcome;
  busy.value = false;
}

const resultText = computed(() => (result.value ? getText({ key: `adminEvents.startOutcomes.${result.value}` }) : ""));
</script>

<template>
  <VDialog :model-value="recipe !== null" max-width="520" @update:model-value="emit('close')">
    <VCard v-if="recipe" :title="getText({ key: 'adminEvents.startTitle', params: { name: label } })" data-test="event-start-dialog">
      <VCardText>
        <p class="mb-3">{{ getText({ key: "adminEvents.startHint" }) }}</p>
        <VAlert v-if="recipe.status === 'Off'" type="warning" variant="tonal" density="compact" class="mb-3">{{ getText({ key: "adminEvents.startOff" }) }}</VAlert>
        <div v-if="rooms.length === 0">{{ getText({ key: "adminEvents.noRooms" }) }}</div>
        <VSelect
          v-else
          v-model="roomId"
          :items="roomItems"
          item-title="title"
          item-value="value"
          density="compact"
          hide-details
          :label="getText({ key: 'adminEvents.room' })"
          data-test="event-start-room"
        />
        <div v-if="resultText" class="mt-3" :class="result === 'done' ? 'text-success' : 'text-warning'" role="status" data-test="event-start-result">{{ resultText }}</div>
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn @click="emit('close')">{{ getText({ key: "gameplayPicker.close" }) }}</VBtn>
        <VBtn color="primary" :disabled="!roomId" :loading="busy" data-test="event-start" @click="start">{{ getText({ key: "adminEvents.startNow" }) }}</VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>
