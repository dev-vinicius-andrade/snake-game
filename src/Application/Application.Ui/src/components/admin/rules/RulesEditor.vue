<script setup lang="ts">
import { computed, onMounted, shallowRef, watch } from "vue";
import { useGameplayRevision } from "@/composables/useGameplayRevision";
import type { GameSettingsHttp } from "@/composables/useGameSettings";
import { useGameSettings, type SettingSchema } from "@/composables/useGameSettings";
import type { GameSettingsTransferHttp } from "@/composables/useGameSettingsTransfer";
import { useGameSettingsTransfer } from "@/composables/useGameSettingsTransfer";
import { useLocale } from "@/composables/useLocale";
import type { PresetAction } from "@/game/rulesTransfer";
import { categoryLabel, changedCounts, listedCategories, ruleLabel, visibleGroups } from "@/game/rulesView";
import { getText } from "@/helpers";
import RuleField from "./RuleField.vue";
import RulesImportDialog from "./RulesImportDialog.vue";
import RulesPresetDialog from "./RulesPresetDialog.vue";
import RulesStyles from "./RulesStyles.vue";
import RulesTransferAlert from "./RulesTransferAlert.vue";
import RulesCategoryHeader from "./RulesCategoryHeader.vue";
import RulesCategoryList from "./RulesCategoryList.vue";
import RulesPendingBar from "./RulesPendingBar.vue";
import RulesToolbar from "./RulesToolbar.vue";
import { translate } from "./translate";

/**
 * The Rules tab: every game setting the manager describes in its schema, by category, edited here and saved together. It lives only
 * while the tab is shown, so the poll for changes made elsewhere, and the hub that says at once when they happen, run only then.
 * Presets, export and import sit in the toolbar.
 */
const props = defineProps<{ settingsHttp?: GameSettingsHttp; transferHttp?: GameSettingsTransferHttp }>();
const settings = useGameSettings(props.settingsHttp ? { http: props.settingsHttp } : {});
const transfer = useGameSettingsTransfer(settings, props.transferHttp ? { http: props.transferHttp } : {});
const revision = useGameplayRevision(settings);

const presetAction = shallowRef<PresetAction | null>(null);
const importOpen = shallowRef(false);
/** What the last preset, export or import did, said above the settings. */
const transferNotice = shallowRef<string | null>(null);
const dialogOpen = computed(() => presetAction.value !== null || importOpen.value);

const query = shallowRef("");
const advanced = shallowRef(false);
const changedOnly = shallowRef(false);
const selected = shallowRef<string | null>(null);
const resetting = shallowRef<string | null>(null);

const { locale } = useLocale();
const labelOf = (setting: SettingSchema) => ruleLabel(setting, translate, locale.value);
const nameOf = (category: string) => categoryLabel(category, translate);
const labelOfKey = (key: string) => {
  const setting = settings.schema.value?.settings.find((entry) => entry.key === key);
  return setting ? labelOf(setting) : key;
};

function openPresetAction(action: PresetAction) {
  transferNotice.value = null;
  presetAction.value = action;
}

function openImport() {
  transferNotice.value = null;
  importOpen.value = true;
}

function transferDone(noticeKey: string) {
  presetAction.value = null;
  importOpen.value = false;
  transferNotice.value = noticeKey;
}

async function exportSettings() {
  transferNotice.value = null;
  await transfer.exportSettings();
}

const categories = computed(() => listedCategories(settings.byCategory.value, advanced.value));
const counts = computed(() => changedCounts(settings.byCategory.value, settings.changedFromDefault.value, advanced.value));
const items = computed(() => categories.value.map((category) => ({ category, label: nameOf(category), changed: counts.value.get(category) ?? 0 })));

const groups = computed(() =>
  visibleGroups(settings.byCategory.value, selected.value, { query: query.value, advanced: advanced.value, changedOnly: changedOnly.value }, settings.changedFromDefault.value, labelOf)
);
const nothingShown = computed(() => groups.value.every((group) => group.settings.length === 0));

// The first category is selected once there are some, and again when the advanced switch hides the selected one.
watch(
  categories,
  (listed) => {
    if (!selected.value || !listed.includes(selected.value)) selected.value = listed[0] ?? null;
  },
  { immediate: true }
);

const KNOWN_ERRORS = ["unavailable", "invalidKey", "revisionChanged"];
const errorText = computed(() => {
  const error = settings.error.value;
  if (!error) return "";
  return getText({ key: error === "revisionChanged" ? "admin.rules.revisionChanged" : `admin.${KNOWN_ERRORS.includes(error) ? error : "unavailable"}` });
});

const defaultOf = (setting: SettingSchema) => (setting.key in settings.defaults.value ? settings.defaults.value[setting.key] : setting.default);

async function resetCategory(category: string) {
  resetting.value = category;
  await settings.resetCategory(category);
  resetting.value = null;
}

onMounted(async () => {
  await settings.load();
  settings.startPolling();
  await revision.start();
});
</script>

<template>
  <div class="rules">
    <div v-if="errorText" class="text-error mb-2" role="alert" data-test="rules-error">{{ errorText }}</div>
    <div v-else-if="settings.status.value === 'saved'" class="text-success mb-2" role="status">{{ getText({ key: "admin.rules.saved" }) }}</div>

    <div v-if="settings.status.value === 'loading' && !settings.schema.value" role="status">{{ getText({ key: "admin.rules.loading" }) }}</div>

    <template v-if="settings.schema.value">
      <RulesToolbar
        v-model:query="query"
        v-model:advanced="advanced"
        v-model:changed-only="changedOnly"
        :presets="transfer.presets.value"
        :presets-stored="transfer.stored.value"
        :presets-note="transfer.note.value"
        :busy="transfer.busy.value"
        @presets-open="transfer.loadPresets"
        @preset-apply="openPresetAction({ kind: 'apply', name: $event })"
        @preset-delete="openPresetAction({ kind: 'delete', name: $event })"
        @preset-save="openPresetAction({ kind: 'save' })"
        @export="exportSettings"
        @import="openImport"
      >
        <template #styles><RulesStyles :settings="settings" :label-of="labelOfKey" @done="transferDone" /></template>
      </RulesToolbar>
      <RulesTransferAlert v-if="!dialogOpen" :error="transfer.error.value" :messages="transfer.messages.value" />
      <div v-if="transferNotice" class="text-success mb-2" role="status" data-test="rules-transfer-notice">{{ getText({ key: transferNotice }) }}</div>

      <VRow>
        <VCol cols="12" md="3">
          <RulesCategoryList :items="items" :selected="query.trim() ? null : selected" @select="selected = $event; query = ''" />
        </VCol>
        <VCol cols="12" md="9">
          <p v-if="nothingShown" class="text-medium-emphasis" data-test="rules-no-match">{{ getText({ key: "admin.rules.noMatch" }) }}</p>
          <section v-for="group in groups" v-show="group.settings.length > 0" :key="group.category" :data-category="group.category">
            <RulesCategoryHeader :label="nameOf(group.category)" :busy="resetting === group.category" @reset="resetCategory(group.category)" />
            <RuleField
              v-for="setting in group.settings"
              :key="setting.key"
              :setting="setting"
              :label="labelOf(setting)"
              :value="settings.valueOf(setting.key)"
              :server-value="settings.values.value[setting.key]"
              :default-value="defaultOf(setting)"
              :changed="settings.changedFromDefault.value.has(setting.key)"
              :error="settings.fieldErrors.value[setting.key]"
              :conflict="settings.conflictKeys.value.has(setting.key)"
              :evaluate="settings.evaluate"
              @update="settings.edit(setting.key, $event)"
              @reset="settings.resetKey(setting.key)"
              @take-server="settings.takeServerValue(setting.key)"
            />
          </section>
        </VCol>
      </VRow>

      <RulesPendingBar
        v-if="settings.pendingCount.value > 0"
        :count="settings.pendingCount.value"
        :has-errors="settings.hasErrors.value"
        :saving="settings.status.value === 'saving'"
        @discard="settings.discard"
        @save="settings.save"
      />

      <RulesPresetDialog :action="presetAction" :transfer="transfer" :label-of="labelOfKey" @close="presetAction = null" @done="transferDone" />
      <RulesImportDialog :open="importOpen" :transfer="transfer" :label-of="labelOfKey" @close="importOpen = false" @done="transferDone" />
    </template>
  </div>
</template>
