<script setup lang="ts">
import { computed, nextTick, shallowRef } from "vue";
import { useFormulaPreview } from "@/composables/useFormulaPreview";
import type { EvaluateAnswer, EvaluateRequest, FormulaInput, SettingSchema } from "@/composables/useGameSettings";
import { useLocale } from "@/composables/useLocale";
import { errorExcerpt, errorPosition, insertName } from "@/game/formulaText";
import { ruleDescription } from "@/game/rulesView";
import { getText } from "@/helpers";
import FormulaCalculator from "./FormulaCalculator.vue";
import FormulaCurve from "./FormulaCurve.vue";
import { translate } from "./translate";

/**
 * A formula setting: its expression in monospace, the names it may use as chips that insert themselves at the cursor, what is wrong
 * with it, a calculator and its curve, both run on the server as it is typed.
 */
const props = defineProps<{
  setting: SettingSchema;
  label: string;
  /** The expression the field shows: the edit when there is one, else the saved one. */
  value: string;
  /** What the check of the edits said is wrong with it. */
  error?: string;
  evaluate: (request: EvaluateRequest) => Promise<EvaluateAnswer | null>;
}>();

const emit = defineEmits<{ (event: "update", value: string): void }>();

const preview = useFormulaPreview({
  key: () => props.setting.key,
  expression: () => props.value,
  inputs: () => props.setting.inputs,
  evaluate: (request) => props.evaluate(request),
});

const inputs = computed(() => props.setting.inputs ?? []);
const names = computed(() => props.setting.names ?? []);
const group = computed(() => props.setting.key.split(".")[0]);
const { locale } = useLocale();
const description = computed(() => ruleDescription(props.setting, translate, locale.value));

const inputLabel = (input: FormulaInput) => translate(`admin.rules.inputs.${input.name}`) ?? input.label;
const nameLabel = (name: string) => translate(`admin.rules.labels.${group.value}.${name}`) ?? name;

/** The check's error first (it is about what will be saved), else what running it said. */
const errorText = computed(() => props.error ?? preview.error.value ?? "");
const excerpt = computed(() => {
  const position = errorPosition(errorText.value);
  return position === null ? null : errorExcerpt(props.value, position);
});

const field = shallowRef<{ $el: HTMLElement } | null>(null);
const textarea = () => field.value?.$el.querySelector("textarea") ?? null;

async function insert(name: string) {
  const element = textarea();
  const { text, caret } = insertName(props.value, element?.selectionStart, element?.selectionEnd, name);
  emit("update", text);
  await nextTick();
  element?.focus();
  element?.setSelectionRange(caret, caret);
}
</script>

<template>
  <div class="formula-field" data-test="rule-formula">
    <VTextarea
      ref="field"
      :model-value="value"
      :label="label"
      :hint="description"
      :persistent-hint="!!description"
      :error-messages="errorText"
      rows="2"
      auto-grow
      spellcheck="false"
      autocomplete="off"
      density="compact"
      class="formula-text"
      data-test="formula-text"
      @update:model-value="emit('update', String($event))"
    />

    <div v-if="excerpt" class="formula-excerpt" data-test="formula-error-at">
      <span>{{ excerpt.before }}</span><mark>{{ excerpt.at }}</mark><span>{{ excerpt.after }}</span>
    </div>

    <div class="formula-chips" role="group" :aria-label="getText({ key: 'admin.rules.formula.insert' })">
      <VChip
        v-for="input in inputs"
        :key="`input-${input.name}`"
        size="small"
        color="primary"
        variant="tonal"
        :title="`${inputLabel(input)} (${input.min}–${input.max})`"
        data-test="formula-input-chip"
        @click="insert(input.name)"
      >
        {{ input.name }}
      </VChip>
      <VChip v-for="name in names" :key="`name-${name}`" size="small" variant="outlined" :title="nameLabel(name)" data-test="formula-name-chip" @click="insert(name)">
        {{ name }}
      </VChip>
    </div>

    <template v-if="inputs.length > 0">
      <FormulaCalculator :inputs="inputs" :values="preview.calculatorInputs.value" :output="preview.output.value" :label-of="inputLabel" @input="preview.setInput" />
      <FormulaCurve v-if="preview.sweep.value && preview.curve.value.length > 0" :points="preview.curve.value" :input="preview.sweep.value.input" />
    </template>
  </div>
</template>

<style scoped>
.formula-field {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.formula-text :deep(textarea) {
  font-family: monospace;
}

.formula-excerpt {
  font-family: monospace;
  font-size: 0.8125rem;
  white-space: pre;
  overflow-x: auto;
}

.formula-excerpt mark {
  background: rgba(var(--v-theme-error), 0.2);
  color: rgb(var(--v-theme-error));
  text-decoration: underline wavy;
}

.formula-chips {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
}
</style>
