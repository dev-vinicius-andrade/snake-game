<script setup lang="ts">
import { computed, ref, shallowRef, watch } from "vue";
import type { GameSettingsTransfer } from "@/composables/useGameSettingsTransfer";
import type { PresetAction, TransferPlan } from "@/game/rulesTransfer";
import { getText } from "@/helpers";
import RulesPlanSummary from "./RulesPlanSummary.vue";
import RulesTransferAlert from "./RulesTransferAlert.vue";

/** Applies a preset after showing what changes, deletes one, or saves the current settings as one (asking before replacing one of that name). */

const props = defineProps<{ action: PresetAction | null; transfer: GameSettingsTransfer; labelOf: (key: string) => string }>();
const emit = defineEmits<{ (event: "close"): void; (event: "done", noticeKey: string): void }>();

const plan = shallowRef<TransferPlan | null>(null);
const planning = shallowRef(false);
const name = ref("");
/** Saving found a preset of that name: the dialog asks to replace it. */
const replacing = shallowRef(false);

watch(
  () => props.action,
  async (action) => {
    plan.value = null;
    name.value = "";
    replacing.value = false;
    props.transfer.clear();
    if (action?.kind !== "apply") return;
    planning.value = true;
    plan.value = await props.transfer.planPreset(action.name);
    planning.value = false;
  },
  { immediate: true }
);

const title = computed(() => {
  const action = props.action;
  if (!action) return "";
  if (action.kind === "save") return getText({ key: "admin.rules.transfer.saveTitle" });
  return getText({ key: `admin.rules.transfer.${action.kind}Title`, params: { name: action.name } });
});

const canApply = computed(() => !!plan.value && plan.value.errors.length === 0 && plan.value.changes.length > 0);

async function confirm() {
  const action = props.action;
  if (!action) return;
  if (action.kind === "apply") {
    if (await props.transfer.applyPreset(action.name)) emit("done", "admin.rules.transfer.applied");
  } else if (action.kind === "delete") {
    if (await props.transfer.deletePreset(action.name)) emit("done", "admin.rules.transfer.presetDeleted");
  } else {
    const outcome = await props.transfer.savePreset(name.value, replacing.value);
    if (outcome === "exists") replacing.value = true;
    else if (outcome === "saved") emit("done", "admin.rules.transfer.presetSaved");
  }
}

const confirmText = computed(() => {
  const kind = props.action?.kind;
  if (kind === "save") return getText({ key: `admin.rules.transfer.${replacing.value ? "replace" : "save"}` });
  return getText({ key: `admin.rules.transfer.${kind === "delete" ? "delete" : "apply"}` });
});

const canConfirm = computed(() => {
  const kind = props.action?.kind;
  if (kind === "apply") return canApply.value;
  if (kind === "save") return name.value.trim() !== "";
  return true;
});
</script>

<template>
  <VDialog :model-value="action !== null" max-width="560" @update:model-value="emit('close')">
    <VCard v-if="action" :title="title" data-test="rules-preset-dialog">
      <VCardText>
        <RulesTransferAlert :error="transfer.error.value" :messages="transfer.messages.value" />

        <template v-if="action.kind === 'apply'">
          <p class="mb-3">{{ getText({ key: "admin.rules.transfer.applyText" }) }}</p>
          <VProgressLinear v-if="planning" indeterminate color="primary" />
          <RulesPlanSummary v-else-if="plan" :plan="plan" :label-of="labelOf" />
        </template>

        <p v-else-if="action.kind === 'delete'">{{ getText({ key: "admin.rules.transfer.deleteText" }) }}</p>

        <template v-else>
          <VTextField
            v-model="name"
            :label="getText({ key: 'admin.rules.transfer.name' })"
            maxlength="64"
            density="compact"
            hide-details="auto"
            autofocus
            data-test="rules-preset-name"
            @update:model-value="replacing = false"
            @keydown.enter="canConfirm && confirm()"
          />
          <VAlert v-if="replacing" type="warning" variant="tonal" density="compact" class="mt-3" data-test="rules-preset-replace">
            {{ getText({ key: "admin.rules.transfer.replaceText", params: { name: name.trim() } }) }}
          </VAlert>
        </template>
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn @click="emit('close')">{{ getText({ key: "admin.rules.transfer.cancel" }) }}</VBtn>
        <VBtn
          :color="action.kind === 'delete' || replacing ? 'error' : 'primary'"
          :disabled="!canConfirm"
          :loading="transfer.busy.value"
          data-test="rules-preset-confirm"
          @click="confirm"
        >
          {{ confirmText }}
        </VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>
