<script setup lang="ts">
import { computed, onMounted, ref } from "vue";
import GameIcon from "@/components/game/GameIcon.vue";
import IconPicker from "./IconPicker.vue";
import SortableHeader from "./SortableHeader.vue";
import { useSortableTable, type SortColumn } from "@/composables/useSortableTable";
import type { AdminAchievement, useAdminAchievements } from "@/composables/useAdminAchievements";
import { useLocale } from "@/composables/useLocale";
import { achievementText, conditionsOf, isOneLife, mergeAchievementTexts, parseTier, type AchievementCondition, type AchievementScope, type AchievementTier } from "@/game/achievements";
import { BADGE_RARITY_COLORS } from "@/game/badges";
import { ACHIEVEMENT_TEXTS } from "@/game/achievementTexts";
import { getText } from "@/helpers";

/**
 * The achievements of the game: what unlocks each (one or more stats each reaching a threshold, over all lives or all in one life), its icon, its texts, and whether it is on. Changes are saved at
 * once. A built-in achievement can be changed too; its words are the site's until one is written here.
 */
const props = defineProps<{ achievements: ReturnType<typeof useAdminAchievements> }>();

const LOCALES = ["en", "pt"] as const;
const { locale } = useLocale();

const editing = ref<AdminAchievement | null>(null);
const isNew = ref(false);
const confirmingDelete = ref<AdminAchievement | null>(null);
const busy = ref(false);

const entries = computed(() => props.achievements.entries.value);
const writable = computed(() => props.achievements.writable.value);
const errorText = computed(() => {
  const code = props.achievements.error.value;
  return code ? getText({ key: `admin.achievements.errors.${code}` }) : "";
});

/** What a player sees for the achievement now: the words written here, else the site's. */
const shownTexts = computed(() => mergeAchievementTexts(ACHIEVEMENT_TEXTS, entries.value));
const nameOf = (id: string) => achievementText(shownTexts.value, locale.value, id).name;

const statLabel = (stat: string) => getText({ key: `profile.stats.${stat}` });
const tierLabel = (tier: string) => getText({ key: `badges.rarity.${tier}` });
const tierColor = (tier: AchievementTier | undefined) => BADGE_RARITY_COLORS[parseTier(tier) ?? "common"];
const tierChoices = computed(() => props.achievements.tiers.value.map((tier) => ({ title: tierLabel(tier), value: tier })));
/** A title is for a unique achievement on a stat that keeps a record. */
const canBeTitle = computed(
  () => editing.value?.tier === "unique" && editing.value.conditions?.length === 1 && editing.value.scope !== "oneLife" && props.achievements.titleStats.value.includes(editing.value.conditions[0].stat)
);

/** What the form is asking for, whatever the achievement had before. */
const conditions = computed<AchievementCondition[]>(() => editing.value?.conditions ?? []);
const oneLife = computed(() => editing.value?.scope === "oneLife");
/** The stats a condition can name: in one life, only those a life reports for itself. */
const statChoices = computed(() =>
  (oneLife.value ? props.achievements.perLifeStats.value : props.achievements.stats.value).map((stat) => ({ title: statLabel(stat), value: stat }))
);
const scopeChoices = computed(() => [
  { title: getText({ key: "admin.achievements.scopeLifetime" }), value: "lifetime" },
  { title: getText({ key: "admin.achievements.scopeOneLife" }), value: "oneLife" },
]);
const canAddCondition = computed(() => conditions.value.length < props.achievements.maxConditions.value);

/** What an achievement asks for, in words: `Kills >= 5 + Longest life >= 600`, and that it is all in one life. */
function ruleOf(entry: AdminAchievement): string {
  const asked = conditionsOf(entry).map((condition) => `${statLabel(condition.stat)} \u2265 ${condition.threshold}`).join(" + ");
  return isOneLife(entry) ? `${asked} (${getText({ key: "admin.achievements.sameLife" })})` : asked;
}

/** Where the tier is in the manager's list, easiest first; null for none or one the list does not have. */
function tierRank(tier: AchievementTier | undefined): number | null {
  const at = tier ? props.achievements.tiers.value.indexOf(tier) : -1;
  return at < 0 ? null : at;
}

/** The table sorts by name, rule, tier (easiest first, as the manager lists the tiers) and whether it is on. */
const columns: SortColumn<AdminAchievement>[] = [
  { key: "name", type: "text", value: (entry) => nameOf(entry.id) },
  { key: "rule", type: "text", value: ruleOf },
  { key: "tier", type: "number", value: (entry) => tierRank(entry.tier) },
  { key: "enabled", type: "boolean" },
];
const table = useSortableTable(entries, columns);

function addCondition() {
  if (!editing.value || !canAddCondition.value) return;
  const taken = new Set(conditions.value.map((condition) => condition.stat));
  const next = statChoices.value.find((choice) => !taken.has(choice.value))?.value ?? statChoices.value[0]?.value ?? "kills";
  editing.value.conditions = [...conditions.value, { stat: next, threshold: 1 }];
}

function removeCondition(index: number) {
  if (!editing.value || conditions.value.length <= 1) return;
  editing.value.conditions = conditions.value.filter((_, at) => at !== index);
}

/** Changing to one life where a condition names a stat a life does not report (games, deaths) would be refused: it is changed to one that works instead. */
function changeScope(scope: AchievementScope) {
  if (!editing.value) return;
  editing.value.scope = scope;
  if (scope !== "oneLife") return;
  const allowed = new Set(props.achievements.perLifeStats.value);
  const fallback = props.achievements.perLifeStats.value[0] ?? "kills";
  editing.value.conditions = conditions.value.map((condition) => (allowed.has(condition.stat) ? condition : { ...condition, stat: fallback }));
}

function blank(): AdminAchievement {
  const stat = props.achievements.stats.value[0] ?? "games";
  return { id: "", icon: "game-icons:trophy", stat, threshold: 1, conditions: [{ stat, threshold: 1 }], scope: "lifetime", enabled: true, tier: "common", title: false, texts: { en: { name: "", description: "" }, pt: { name: "", description: "" } } };
}

/** The texts of the form: what is written here, else the site's own words, so saving a built-in one keeps them. */
function formTexts(entry: AdminAchievement): AdminAchievement["texts"] {
  return Object.fromEntries(
    LOCALES.map((code) => [code, { ...(entry.texts[code] ?? ACHIEVEMENT_TEXTS[code]?.[entry.id] ?? { name: "", description: "" }) }])
  );
}

function add() {
  isNew.value = true;
  editing.value = blank();
}

function edit(entry: AdminAchievement) {
  isNew.value = false;
  editing.value = { ...entry, scope: entry.scope ?? "lifetime", conditions: conditionsOf(entry).map((condition) => ({ ...condition })), texts: formTexts(entry) };
}

async function save() {
  if (!editing.value) return;
  busy.value = true;
  // The first condition is the achievement's own stat and threshold; the server checks all of them and says in words what is wrong.
  const asked = conditions.value.map((condition) => ({ stat: condition.stat, threshold: Number(condition.threshold) }));
  const saved = await props.achievements.save({
    ...editing.value,
    id: editing.value.id.trim(),
    stat: asked[0]?.stat ?? editing.value.stat,
    threshold: asked[0]?.threshold ?? Number(editing.value.threshold),
    conditions: asked,
    title: canBeTitle.value && editing.value.title === true,
  });
  busy.value = false;
  if (saved) editing.value = null;
}

async function toggle(entry: AdminAchievement) {
  await props.achievements.save({ ...entry, enabled: !entry.enabled, texts: formTexts(entry) });
}

async function confirmDelete() {
  const target = confirmingDelete.value;
  confirmingDelete.value = null;
  if (target) await props.achievements.remove(target.id);
}

onMounted(() => void props.achievements.load());
</script>

<template>
  <div data-test="achievements-editor">
    <VAlert v-if="!writable" type="info" variant="tonal" class="mb-3" data-test="achievements-readonly">{{ getText({ key: "admin.achievements.readOnly" }) }}</VAlert>
    <div v-if="errorText && !editing" class="text-error mb-2" role="alert" data-test="achievements-error">{{ errorText }}</div>

    <div class="d-flex align-center mb-2">
      <div class="text-caption">{{ getText({ key: "admin.achievements.hint" }) }}</div>
      <VSpacer />
      <VBtn size="small" color="primary" :disabled="!writable" data-test="achievement-add" @click="add">{{ getText({ key: "admin.achievements.add" }) }}</VBtn>
    </div>

    <VTable density="compact">
      <thead>
        <tr>
          <th />
          <SortableHeader :label="getText({ key: 'admin.achievements.colName' })" v-bind="table.header('name')" @toggle="table.toggle('name')" />
          <SortableHeader :label="getText({ key: 'admin.achievements.colRule' })" v-bind="table.header('rule')" @toggle="table.toggle('rule')" />
          <SortableHeader :label="getText({ key: 'admin.achievements.tier' })" v-bind="table.header('tier')" @toggle="table.toggle('tier')" />
          <SortableHeader :label="getText({ key: 'admin.achievements.colOn' })" v-bind="table.header('enabled')" @toggle="table.toggle('enabled')" />
          <th />
          <th />
        </tr>
      </thead>
      <tbody>
        <tr v-for="entry in table.sortedRows.value" :key="entry.id" :class="{ off: !entry.enabled }" :data-test="`achievement-${entry.id}`">
          <td><GameIcon :name="entry.icon" :size="24" /></td>
          <td>
            <div>{{ nameOf(entry.id) }}</div>
            <div class="text-caption id">{{ entry.id }}</div>
          </td>
          <td :data-test="`achievement-rule-${entry.id}`">{{ ruleOf(entry) }}</td>
          <td :style="{ color: tierColor(entry.tier) }" :data-test="`achievement-tier-${entry.id}`">
            {{ entry.tier ? tierLabel(entry.tier) : "" }}<template v-if="entry.title"> · {{ getText({ key: "admin.achievements.titleShort" }) }}</template>
          </td>
          <td>
            <VSwitch :model-value="entry.enabled" :disabled="!writable" density="compact" hide-details :aria-label="getText({ key: 'admin.achievements.colOn' })" @update:model-value="toggle(entry)" />
          </td>
          <td><VBtn size="small" :disabled="!writable" :data-test="`achievement-edit-${entry.id}`" @click="edit(entry)">{{ getText({ key: "admin.achievements.edit" }) }}</VBtn></td>
          <td><VBtn size="small" color="error" :disabled="!writable" :data-test="`achievement-delete-${entry.id}`" @click="confirmingDelete = entry">{{ getText({ key: "admin.delete" }) }}</VBtn></td>
        </tr>
      </tbody>
    </VTable>

    <VDialog :model-value="editing !== null" max-width="640" scrollable @update:model-value="editing = null">
      <VCard v-if="editing" :title="getText({ key: isNew ? 'admin.achievements.addTitle' : 'admin.achievements.editTitle' })" data-test="achievement-form">
        <VCardText>
          <VTextField v-model="editing.id" :disabled="!isNew" :label="getText({ key: 'admin.achievements.id' })" :hint="getText({ key: 'admin.achievements.idHint' })" persistent-hint density="compact" class="mb-3" data-test="achievement-id" />
          <IconPicker v-model="editing.icon" :label="getText({ key: 'admin.achievements.icon' })" :hint="getText({ key: 'admin.achievements.iconHint' })" class="mb-3" />
          <div class="text-subtitle-2">{{ getText({ key: "admin.achievements.conditions" }) }}</div>
          <div class="text-caption mb-1">{{ getText({ key: "admin.achievements.conditionsHint" }) }}</div>
          <div v-for="(condition, index) in conditions" :key="index" class="rule mb-2" :data-test="`achievement-condition-${index}`">
            <VSelect v-model="condition.stat" :items="statChoices" :label="getText({ key: 'admin.achievements.stat' })" density="compact" hide-details data-test="achievement-stat" />
            <VTextField v-model.number="condition.threshold" type="number" min="1" :label="getText({ key: 'admin.achievements.threshold' })" density="compact" hide-details data-test="achievement-threshold" />
            <VBtn icon="mdi-close" size="small" variant="text" :disabled="conditions.length <= 1" :aria-label="getText({ key: 'admin.achievements.removeCondition' })" :data-test="`achievement-condition-remove-${index}`" @click="removeCondition(index)" />
          </div>
          <VBtn size="small" variant="outlined" class="mb-3" :disabled="!canAddCondition" data-test="achievement-condition-add" @click="addCondition">{{ getText({ key: "admin.achievements.addCondition" }) }}</VBtn>
          <VSelect :model-value="editing.scope ?? 'lifetime'" :items="scopeChoices" :label="getText({ key: 'admin.achievements.scope' })" :hint="getText({ key: 'admin.achievements.scopeHint' })" persistent-hint density="compact" class="mb-3" data-test="achievement-scope" @update:model-value="changeScope($event as AchievementScope)" />
          <VSelect v-if="tierChoices.length > 0" v-model="editing.tier" :items="tierChoices" :label="getText({ key: 'admin.achievements.tier' })" :hint="getText({ key: 'admin.achievements.tierHint' })" persistent-hint density="compact" class="mb-3" data-test="achievement-tier" />
          <VSwitch v-if="canBeTitle" v-model="editing.title" :label="getText({ key: 'admin.achievements.title' })" density="compact" hide-details class="mb-2" data-test="achievement-title" />
          <VSwitch v-model="editing.enabled" :label="getText({ key: 'admin.achievements.enabled' })" density="compact" hide-details class="mb-2" />
          <div v-for="code in LOCALES" :key="code" class="texts mb-2" :data-test="`achievement-texts-${code}`">
            <div class="text-subtitle-2">{{ code.toUpperCase() }}</div>
            <VTextField v-model="editing.texts[code].name" maxlength="40" :label="getText({ key: 'admin.achievements.name' })" density="compact" hide-details class="mb-1" />
            <VTextField v-model="editing.texts[code].description" maxlength="200" :label="getText({ key: 'admin.achievements.description' })" density="compact" hide-details />
          </div>
          <div v-if="errorText" class="text-error mt-2" role="alert" data-test="achievement-form-error">{{ errorText }}</div>
        </VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="editing = null">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="primary" :loading="busy" data-test="achievement-save" @click="save">{{ getText({ key: "admin.achievements.save" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VDialog>

    <VDialog :model-value="confirmingDelete !== null" max-width="420" @update:model-value="confirmingDelete = null">
      <VCard :title="getText({ key: 'admin.delete' })">
        <VCardText>{{ getText({ key: "admin.achievements.confirmDelete" }) }}</VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="confirmingDelete = null">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="error" data-test="achievement-confirm-delete" @click="confirmDelete">{{ getText({ key: "admin.delete" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VDialog>
  </div>
</template>

<style scoped>
.off {
  opacity: 0.55;
}
.id {
  opacity: 0.7;
}
.rule {
  display: grid;
  grid-template-columns: 2fr 1fr auto;
  align-items: center;
  gap: 8px;
}
.texts {
  padding: 8px 12px;
  border: 1px solid var(--snake-line, currentColor);
  border-radius: 4px;
}
</style>
