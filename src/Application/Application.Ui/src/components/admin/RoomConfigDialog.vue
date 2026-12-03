<script setup lang="ts">
import { computed, ref, watch } from "vue";
import RoomConfigPanel from "@/components/rooms/RoomConfigPanel.vue";
import ToggleRow from "@/components/rooms/ToggleRow.vue";
import type { useAdminGameplay } from "@/composables/useAdminGameplay";
import { WORLD_EVENT_TRIGGERS, type AdminRoom, type TriggerResult, type useAdminRooms } from "@/composables/useAdminRooms";
import type { useRuleMechanics } from "@/composables/useRuleMechanics";
import { defaultChoices, parseChoices, toggleOf, withToggle, type RoomGameplayChoices, type ToggleState } from "@/game/roomGameplay";
import { ruleLabel, trialRules } from "@/game/ruleMechanics";
import { useLocale } from "@/composables/useLocale";
import { catalogFromConfig, customEventLabel, customEventTrigger, emptyCatalog } from "@/game/roomToggles";
import { getText } from "@/helpers";

/**
 * The configuration of one room: which of the perks, prizes, rewards and world events the administrator made are on there, and how strong
 * the storms and the boss are. It is the one place a room is configured. There is also a way to start a world event in the room right
 * now, to try it or to liven the room up. The rule mechanics in Trial are switched on here, one room at a time (`rule:<id>`).
 */
const props = defineProps<{
  target: AdminRoom | null;
  admin: ReturnType<typeof useAdminRooms>;
  gameplay: ReturnType<typeof useAdminGameplay>;
  mechanics: ReturnType<typeof useRuleMechanics>;
}>();
const emit = defineEmits<{ (event: "close"): void }>();

const choices = ref<RoomGameplayChoices>(defaultChoices());
const saved = ref<RoomGameplayChoices>(defaultChoices());
const failed = ref(false);
const triggered = ref<{ kind: string; result: TriggerResult } | null>(null);

watch(
  () => props.target,
  (next) => {
    saved.value = parseChoices(next?.gameplay);
    choices.value = { ...saved.value };
    failed.value = false;
    triggered.value = null;
    if (next && props.mechanics.status.value === "idle") void props.mechanics.load();
  },
  { immediate: true }
);

const roomName = computed(() => props.target?.name || props.target?.code || props.target?.id.slice(0, 8) || "");
const dirty = computed(() => JSON.stringify(choices.value) !== JSON.stringify(saved.value));
const catalog = computed(() => (props.gameplay.draft.value && props.target ? catalogFromConfig(props.gameplay.draft.value, props.target) : emptyCatalog()));

async function save() {
  if (!props.target) return;
  failed.value = !(await props.admin.setGameplay(props.target.id, choices.value));
  if (!failed.value) emit("close");
}

async function start(kind: string) {
  if (!props.target) return;
  triggered.value = { kind, result: await props.admin.trigger(props.target.id, kind) };
}

/** The custom events this room can have, each started as `custom:<id>`. Their names are the admin's own, shown as text. */
const { locale } = useLocale();
const customTriggers = computed(() =>
  catalog.value.events.filter((event) => event.custom).map((event) => ({ kind: customEventTrigger(event.id), label: customEventLabel(event, locale.value) }))
);

/** The rule mechanics in Trial: off in a room until it switches them on. Their names are the admin's own, shown as text. */
const trialMechanics = computed(() => trialRules(props.mechanics.rules.value).map((rule) => ({ id: rule.id, label: ruleLabel(rule, locale.value) })));

function toggleMechanic(id: string, state: ToggleState) {
  choices.value = withToggle(choices.value, "rule", id, state);
}

const triggerLabel = (kind: string) =>
  customTriggers.value.find((entry) => entry.kind === kind)?.label ?? getText({ key: `gameplayPicker.features.${kind}` });

const triggerText = computed(() => {
  const result = triggered.value?.result;
  if (!result) return "";
  if (result === "started") return getText({ key: "gameplayPicker.started" });
  if (result === "notNow") return getText({ key: "gameplayPicker.notNow" });
  return getText({ key: `admin.${result}` });
});
</script>

<template>
  <VDialog :model-value="target !== null" max-width="760" scrollable @update:model-value="emit('close')">
    <VCard v-if="target" :title="getText({ key: 'gameplayPicker.roomTitle', params: { name: roomName } })">
      <VCardText>
        <p class="mb-3">{{ getText({ key: "gameplayPicker.roomHint" }) }}</p>
        <RoomConfigPanel v-model="choices" :catalog="catalog" />
        <section class="mt-4" data-section="rule">
          <h3 class="section-title">{{ getText({ key: "admin.mechanics.roomTrial" }) }}</h3>
          <p class="section-hint">{{ getText({ key: "admin.mechanics.roomTrialHint" }) }}</p>
          <p v-if="trialMechanics.length === 0" class="section-hint">{{ getText({ key: "admin.mechanics.roomTrialEmpty" }) }}</p>
          <ToggleRow
            v-for="rule in trialMechanics"
            :key="rule.id"
            :label="rule.label"
            :state="toggleOf(choices, 'rule', rule.id)"
            :on-by-default="false"
            :data-item="`rule:${rule.id}`"
            @update:state="(state: ToggleState) => toggleMechanic(rule.id, state)"
          />
        </section>
        <div v-if="failed" class="text-error mt-2" role="alert">{{ getText({ key: `admin.${admin.error.value ?? "unavailable"}` }) }}</div>

        <p class="mt-5 mb-2">{{ getText({ key: "gameplayPicker.triggerHint" }) }}</p>
        <div class="d-flex flex-wrap ga-2">
          <VBtn v-for="kind in WORLD_EVENT_TRIGGERS" :key="kind" size="small" variant="tonal" :data-trigger="kind" @click="start(kind)">
            {{ getText({ key: "gameplayPicker.trigger" }) }}: {{ getText({ key: `gameplayPicker.features.${kind}` }) }}
          </VBtn>
          <VBtn v-for="entry in customTriggers" :key="entry.kind" size="small" variant="tonal" :data-trigger="entry.kind" @click="start(entry.kind)">
            {{ getText({ key: "gameplayPicker.trigger" }) }}: {{ entry.label }}
          </VBtn>
        </div>
        <div v-if="triggered" class="mt-2" :class="triggered.result === 'started' ? 'text-success' : 'text-warning'" role="status">
          {{ triggerLabel(triggered.kind) }}: {{ triggerText }}
        </div>
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn @click="emit('close')">{{ getText({ key: "gameplayPicker.close" }) }}</VBtn>
        <VBtn color="primary" :disabled="!dirty" @click="save">
          {{ getText({ key: "admin.gameplay.save" }) }}
        </VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>

<style scoped>
.section-title {
  margin: 0;
  font-size: 1rem;
}
.section-hint {
  margin: 6px 0;
  font-size: 0.85rem;
  opacity: 0.7;
}
</style>
