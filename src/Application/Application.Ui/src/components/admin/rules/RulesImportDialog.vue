<script setup lang="ts">
import { computed, shallowRef, watch } from "vue";
import type { GameSettingsTransfer } from "@/composables/useGameSettingsTransfer";
import type { ExportReadError, TransferPlan } from "@/game/rulesTransfer";
import { getText } from "@/helpers";
import RulesPlanSummary from "./RulesPlanSummary.vue";
import RulesTransferAlert from "./RulesTransferAlert.vue";

/** Imports a file exported from the Rules tab: pick it, see what changes and which keys are left out, then import it as one change. */
const props = defineProps<{ open: boolean; transfer: GameSettingsTransfer; labelOf: (key: string) => string }>();
const emit = defineEmits<{ (event: "close"): void; (event: "done", noticeKey: string): void }>();

const plan = shallowRef<TransferPlan | null>(null);
const readError = shallowRef<ExportReadError | null>(null);
const reading = shallowRef(false);
const files = shallowRef<File[]>([]);

watch(
  () => props.open,
  () => {
    plan.value = null;
    readError.value = null;
    files.value = [];
    props.transfer.clear();
  }
);

async function picked(value: File | File[] | null | undefined) {
  const file = Array.isArray(value) ? value[0] : value;
  files.value = file ? [file] : [];
  plan.value = null;
  readError.value = null;
  if (!file) return;
  reading.value = true;
  const answer = await props.transfer.planImport(await file.text());
  reading.value = false;
  if (answer && "error" in answer) readError.value = answer.error;
  else plan.value = answer;
}

const canImport = computed(() => !!plan.value && plan.value.errors.length === 0 && plan.value.changes.length > 0);

async function confirm() {
  if (await props.transfer.applyImport()) emit("done", "admin.rules.transfer.imported");
}
</script>

<template>
  <VDialog :model-value="open" max-width="560" @update:model-value="emit('close')">
    <VCard v-if="open" :title="getText({ key: 'admin.rules.transfer.importTitle' })" data-test="rules-import-dialog">
      <VCardText>
        <p class="mb-3">{{ getText({ key: "admin.rules.transfer.importText" }) }}</p>
        <RulesTransferAlert :error="transfer.error.value" :messages="transfer.messages.value" />
        <VFileInput
          :model-value="files"
          accept=".json,application/json"
          :label="getText({ key: 'admin.rules.transfer.importFile' })"
          prepend-icon=""
          prepend-inner-icon="mdi-file-upload-outline"
          density="compact"
          hide-details
          class="mb-3"
          data-test="rules-import-file"
          @update:model-value="picked"
        />
        <VAlert v-if="readError" type="error" variant="tonal" density="compact" data-test="rules-import-read-error">
          {{ getText({ key: `admin.rules.transfer.${readError}` }) }}
        </VAlert>
        <VProgressLinear v-if="reading" indeterminate color="primary" />
        <RulesPlanSummary v-else-if="plan" :plan="plan" :label-of="labelOf" />
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn @click="emit('close')">{{ getText({ key: "admin.rules.transfer.cancel" }) }}</VBtn>
        <VBtn color="primary" :disabled="!canImport" :loading="transfer.busy.value" data-test="rules-import-confirm" @click="confirm">
          {{ getText({ key: "admin.rules.transfer.import" }) }}
        </VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>
