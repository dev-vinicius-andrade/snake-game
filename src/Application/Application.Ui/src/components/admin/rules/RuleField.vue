<script setup lang="ts">
import { computed, shallowRef } from "vue";
import type { EvaluateAnswer, EvaluateRequest, SettingSchema, SettingValue } from "@/composables/useGameSettings";
import { useLocale } from "@/composables/useLocale";
import { appliesKey, controlOf, formatValue, parseNumber, ruleDescription, unitLabel } from "@/game/rulesView";
import { getText } from "@/helpers";
import RuleFormulaField from "./RuleFormulaField.vue";
import { translate } from "./translate";

/** One setting of the Rules tab: its control by type, whether it differs from default, its reset, its error, and a clash with someone else's change. */
const props = defineProps<{
  setting: SettingSchema;
  label: string;
  /** What the field shows: the edit when there is one, else the saved value. */
  value: SettingValue | undefined;
  /** What the server has now. */
  serverValue: SettingValue | undefined;
  defaultValue: SettingValue;
  changed: boolean;
  error?: string;
  conflict: boolean;
  /** Runs a formula on the server, for the calculator and the curve of a formula setting. */
  evaluate?: (request: EvaluateRequest) => Promise<EvaluateAnswer | null>;
}>();

const noEvaluate = async (): Promise<EvaluateAnswer | null> => null;

const emit = defineEmits<{ (event: "update", value: SettingValue): void; (event: "reset"): void; (event: "take-server"): void }>();

const control = computed(() => controlOf(props.setting));
const chipKey = computed(() => appliesKey(props.setting.applies));
const unit = computed(() => unitLabel(props.setting.unit, translate));
const { locale } = useLocale();
const description = computed(() => ruleDescription(props.setting, translate, locale.value));
/** Reset puts the server value back to the default, so it is offered when either the field or the server differs from it. */
const canReset = computed(() => props.changed || props.serverValue !== props.defaultValue);

/** Text typed that is not a number: it is not sent, and the field says so. */
const notNumber = shallowRef(false);
const errorText = computed(() => (notNumber.value ? getText({ key: "admin.rules.notNumber" }) : props.error ?? ""));

function typed(text: unknown) {
  const value = parseNumber(text);
  notNumber.value = value === null;
  if (value !== null) emit("update", value);
}

function slid(value: number) {
  notNumber.value = false;
  emit("update", value);
}
</script>

<template>
  <div class="rule-field" :data-rule="setting.key">
    <div class="rule-control">
      <VSwitch
        v-if="control.kind === 'switch'"
        :model-value="value === true"
        :label="label"
        :hint="description"
        :persistent-hint="!!description"
        :error-messages="errorText"
        color="primary"
        density="compact"
        data-test="rule-switch"
        @update:model-value="emit('update', $event === true)"
      />
      <RuleFormulaField
        v-else-if="control.kind === 'formula'"
        :setting="setting"
        :label="label"
        :value="formatValue(value)"
        :error="error"
        :evaluate="evaluate ?? noEvaluate"
        @update="emit('update', $event)"
      />
      <div v-else class="rule-number">
        <VTextField
          :model-value="formatValue(value)"
          type="number"
          :step="control.step ?? 'any'"
          :min="setting.min"
          :max="setting.max"
          :label="label"
          :suffix="unit"
          :hint="description"
          :persistent-hint="!!description"
          :error-messages="errorText"
          density="compact"
          class="rule-input"
          data-test="rule-number"
          @update:model-value="typed"
        />
        <VSlider
          v-if="control.slider"
          :model-value="typeof value === 'number' ? value : setting.min"
          :min="setting.min"
          :max="setting.max"
          :step="control.step ?? 0"
          color="primary"
          density="compact"
          hide-details
          class="rule-slider"
          data-test="rule-slider"
          @update:model-value="slid"
        />
      </div>
    </div>

    <div class="rule-marks">
      <VChip v-if="chipKey" size="x-small" label data-test="rule-applies">{{ getText({ key: chipKey }) }}</VChip>
      <VTooltip v-if="changed" location="top">
        <template #activator="{ props: tip }">
          <span v-bind="tip" class="rule-dot" role="img" :aria-label="getText({ key: 'admin.rules.changed' })" data-test="rule-changed" />
        </template>
        {{ getText({ key: "admin.rules.defaultIs", params: { value: formatValue(defaultValue) } }) }}
      </VTooltip>
      <VBtn
        icon="mdi-restore"
        size="small"
        variant="text"
        :disabled="!canReset"
        :title="getText({ key: 'admin.rules.reset' })"
        :aria-label="getText({ key: 'admin.rules.reset' })"
        data-test="rule-reset"
        @click="emit('reset')"
      />
    </div>

    <VAlert v-if="conflict" type="warning" variant="tonal" density="compact" class="rule-conflict" data-test="rule-conflict">
      {{ getText({ key: "admin.rules.conflict", params: { value: formatValue(serverValue) } }) }}
      <template #append>
        <VBtn size="small" variant="text" @click="emit('take-server')">{{ getText({ key: "admin.rules.takeServer" }) }}</VBtn>
      </template>
    </VAlert>
  </div>
</template>

<style scoped>
.rule-field {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto;
  gap: 4px 12px;
  align-items: start;
  padding: 8px 0;
  border-bottom: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
}

.rule-number {
  display: flex;
  flex-wrap: wrap;
  gap: 8px 16px;
  align-items: flex-start;
}

.rule-input {
  flex: 0 1 280px;
  min-width: 180px;
}

.rule-slider {
  flex: 1 1 200px;
  min-width: 160px;
  margin-top: 6px;
}

.rule-marks {
  display: flex;
  align-items: center;
  gap: 6px;
  padding-top: 6px;
}

.rule-dot {
  display: inline-block;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: rgb(var(--v-theme-primary));
}

.rule-conflict {
  grid-column: 1 / -1;
}
</style>
