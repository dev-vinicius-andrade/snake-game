<script setup lang="ts">
import { computed, reactive, shallowRef, watch } from "vue";
import type { GameStyles } from "@/composables/useGameStyles";
import { useLocale } from "@/composables/useLocale";
import { diffChanges, isStyleId, planOfDiff, styleErrorKey, styleName, styleText, type StyleAction, type StyleView } from "@/game/gameStyles";
import { getText } from "@/helpers";
import RulesPlanSummary from "./RulesPlanSummary.vue";

/**
 * Shows what a game style changes (settings old to new, rule mechanics added, changed and removed) and applies it after that is seen; or exports the current
 * game as a style file. On "someone else saved first" the changes are read again against the new values, so applying again applies what is shown.
 */
const props = defineProps<{ action: StyleAction | null; styles: GameStyles; labelOf: (key: string) => string }>();
const emit = defineEmits<{ (event: "close"): void; (event: "done", noticeKey: string): void }>();

const { locale } = useLocale();

const view = shallowRef<StyleView | null>(null);
const loading = shallowRef(false);
const form = reactive({ id: "", nameEn: "", namePt: "", descriptionEn: "", descriptionPt: "" });

async function read(id: string, keepError = false) {
  loading.value = true;
  view.value = await props.styles.show(id, keepError);
  loading.value = false;
}

watch(
  () => props.action,
  async (action) => {
    view.value = null;
    Object.assign(form, { id: "", nameEn: "", namePt: "", descriptionEn: "", descriptionPt: "" });
    props.styles.clear();
    if (action && action.kind !== "export") await read(action.id);
  },
  { immediate: true }
);

const name = computed(() => (view.value ? styleName(view.value.style, locale.value) : props.action && props.action.kind !== "export" ? props.action.id : ""));

const title = computed(() => {
  const action = props.action;
  if (!action) return "";
  if (action.kind === "export") return getText({ key: "admin.rules.styles.exportTitle" });
  return getText({ key: `admin.rules.styles.${action.kind}Title`, params: { name: name.value } });
});

const plan = computed(() => (view.value ? planOfDiff(view.value.diff) : null));
const rules = computed(() => {
  const diff = view.value?.diff;
  if (!diff) return [];
  return (
    [
      ["rulesAdded", diff.rulesAdded],
      ["rulesChanged", diff.rulesChanged],
      ["rulesRemoved", diff.rulesRemoved],
    ] as const
  )
    .filter(([, ids]) => ids.length > 0)
    .map(([key, ids]) => getText({ key: `admin.rules.styles.${key}`, params: { ids: ids.join(", ") } }));
});

const canApply = computed(() => !!view.value && view.value.style.valid && view.value.diff.errors.length === 0 && diffChanges(view.value.diff));
const idValid = computed(() => isStyleId(form.id.trim()));

async function confirm() {
  const action = props.action;
  if (!action) return;
  if (action.kind === "export") {
    if (await props.styles.exportStyle({ ...form })) emit("done", "admin.rules.styles.exported");
    return;
  }
  const shown = view.value;
  if (!shown) return;
  if (await props.styles.apply(action.id, shown.style.sha)) {
    emit("done", "admin.rules.styles.applied");
    return;
  }
  // Someone else saved first, or the file changed: show the changes again against what is there now, keeping why.
  if (props.styles.error.value === "revisionChanged" || props.styles.error.value === "styleChanged") await read(action.id, true);
}
</script>

<template>
  <VDialog :model-value="action !== null" max-width="600" @update:model-value="emit('close')">
    <VCard v-if="action" :title="title" data-test="rules-style-dialog">
      <VCardText>
        <VAlert v-if="styles.error.value" type="error" variant="tonal" density="compact" class="mb-3" role="alert" data-test="rules-style-error">
          {{ getText({ key: styleErrorKey(styles.error.value) }) }}
          <ul v-if="styles.messages.value.length > 0" class="rules-style-list">
            <li v-for="message in styles.messages.value" :key="message">{{ message }}</li>
          </ul>
        </VAlert>

        <template v-if="action.kind === 'export'">
          <p class="mb-3">{{ getText({ key: "admin.rules.styles.exportText" }) }}</p>
          <VTextField
            v-model="form.id"
            :label="getText({ key: 'admin.rules.styles.id' })"
            :hint="getText({ key: 'admin.rules.styles.idHint' })"
            :error="form.id.trim() !== '' && !idValid"
            persistent-hint
            maxlength="64"
            density="compact"
            class="mb-2"
            autofocus
            data-test="rules-style-id"
          />
          <VTextField v-model="form.nameEn" :label="getText({ key: 'admin.rules.styles.nameEn' })" maxlength="64" density="compact" hide-details class="mb-2" />
          <VTextField v-model="form.namePt" :label="getText({ key: 'admin.rules.styles.namePt' })" maxlength="64" density="compact" hide-details class="mb-2" />
          <VTextarea v-model="form.descriptionEn" :label="getText({ key: 'admin.rules.styles.descriptionEn' })" maxlength="500" rows="2" density="compact" hide-details class="mb-2" />
          <VTextarea v-model="form.descriptionPt" :label="getText({ key: 'admin.rules.styles.descriptionPt' })" maxlength="500" rows="2" density="compact" hide-details />
        </template>

        <template v-else>
          <VProgressLinear v-if="loading" indeterminate color="primary" />
          <template v-else-if="view">
            <p v-if="styleText(view.style.description, locale)" class="mb-3" data-test="rules-style-description">{{ styleText(view.style.description, locale) }}</p>
            <VAlert v-if="!view.style.valid" type="error" variant="tonal" density="compact" class="mb-3" data-test="rules-style-invalid-errors">
              {{ getText({ key: "admin.rules.styles.invalidText" }) }}
              <ul class="rules-style-list">
                <li v-for="entry in view.style.errors" :key="entry.key + entry.message">{{ entry.key ? `${entry.key}: ${entry.message}` : entry.message }}</li>
              </ul>
            </VAlert>
            <template v-else>
              <p class="mb-3">{{ getText({ key: "admin.rules.styles.applyText" }) }}</p>
              <p v-if="view.diff.ownerOnlyKept" class="mb-3 text-medium-emphasis" data-test="rules-style-owner-only">
                {{ getText({ key: "admin.rules.styles.ownerOnlyKept" }) }}
              </p>
              <p v-if="!diffChanges(view.diff) && view.diff.errors.length === 0" class="text-medium-emphasis" data-test="rules-style-none">
                {{ getText({ key: "admin.rules.styles.noChanges" }) }}
              </p>
              <template v-else>
                <RulesPlanSummary v-if="plan && plan.changes.length + plan.errors.length > 0" :plan="plan" :label-of="labelOf" />
                <ul v-if="rules.length > 0" class="rules-style-list mt-3" data-test="rules-style-rules">
                  <li v-for="line in rules" :key="line">{{ line }}</li>
                </ul>
              </template>
            </template>
          </template>
        </template>
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn @click="emit('close')">{{ getText({ key: action.kind === "show" ? "admin.rules.styles.close" : "admin.rules.styles.cancel" }) }}</VBtn>
        <VBtn
          v-if="action.kind === 'export'"
          color="primary"
          :disabled="!idValid"
          :loading="styles.busy.value"
          data-test="rules-style-export-confirm"
          @click="confirm"
        >
          {{ getText({ key: "admin.rules.styles.export" }) }}
        </VBtn>
        <VBtn v-else color="primary" :disabled="!canApply" :loading="styles.busy.value" data-test="rules-style-confirm" @click="confirm">
          {{ getText({ key: "admin.rules.styles.apply" }) }}
        </VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>

<style scoped>
.rules-style-list {
  margin: 4px 0 0 16px;
}
</style>
