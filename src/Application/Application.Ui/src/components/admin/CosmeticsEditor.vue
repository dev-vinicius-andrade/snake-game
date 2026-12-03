<script setup lang="ts">
import { computed, onMounted, ref, watch } from "vue";
import CosmeticPreview from "@/components/shop/CosmeticPreview.vue";
import SortableHeader from "./SortableHeader.vue";
import { useSortableTable, type SortColumn } from "@/composables/useSortableTable";
import { parseColorList, type AdminCosmetic, type useAdminCosmetics } from "@/composables/useAdminCosmetics";
import { cosmeticName } from "@/composables/useCosmetics";
import { useLocale } from "@/composables/useLocale";
import { COSMETIC_TEXTS } from "@/game/cosmeticTexts";
import { getText } from "@/helpers";
import { isSoundKind, parseCosmetics, type Cosmetic } from "@/render/cosmetics";

/**
 * The cosmetics of the game (docs/COSMETICS.md): the kind, price and colours of each, its names, and whether it is in the shop. Changes
 * are saved at once. A built-in cosmetic can be changed too; its name is the site's until one is written here.
 */
const props = defineProps<{ cosmetics: ReturnType<typeof useAdminCosmetics> }>();

const LOCALES = ["en", "pt"] as const;
const { locale } = useLocale();

/** The form: the cosmetic, with its colours as the one line of text they are typed in. */
const editing = ref<(AdminCosmetic & { colorText: string }) | null>(null);
const isNew = ref(false);
const confirmingDelete = ref<AdminCosmetic | null>(null);
const busy = ref(false);
const showingSamples = ref(false);
const drops = computed(() => props.cosmetics.drops.value);

async function showSamples() {
  showingSamples.value = true;
  await props.cosmetics.loadSamples();
}

const entries = computed(() => props.cosmetics.entries.value);
const writable = computed(() => props.cosmetics.writable.value);
const errorText = computed(() => {
  const code = props.cosmetics.error.value;
  return code ? getText({ key: `admin.cosmetics.errors.${code}` }) : "";
});

const nameOf = (entry: AdminCosmetic) => cosmeticName(entry, locale.value);
const kindLabel = (kind: string) => getText({ key: `shop.kinds.${kind}` });
/** The table sorts by every column but the look (a picture) and the buttons; a cosmetic a reward unlocks shows no price, so it has none here either. */
const columns: SortColumn<AdminCosmetic>[] = [
  { key: "name", type: "text", value: nameOf },
  { key: "kind", type: "text", value: (entry) => kindLabel(entry.kind) },
  { key: "price", type: "number", value: (entry) => (entry.unlockedBy ? null : entry.price) },
  { key: "unlockedBy", type: "text" },
  { key: "enabled", type: "boolean" },
];
const table = useSortableTable(entries, columns);

/** The ways a cosmetic of the kind in the form can be drawn: the plain one first. Empty for a kind with one way only. */
const styleItems = computed(() => {
  const styles = editing.value ? (props.cosmetics.styles.value[editing.value.kind] ?? []) : [];
  if (styles.length === 0) return [];
  // A sound is always one of its recipes: there is no plain one.
  if (editing.value && isSoundKind(editing.value.kind)) return styles.map((style) => ({ title: getText({ key: `admin.cosmetics.styles.${style}` }), value: style as string | null }));
  return [{ title: getText({ key: "admin.cosmetics.styles.plain" }), value: null as string | null }].concat(
    styles.map((style) => ({ title: getText({ key: `admin.cosmetics.styles.${style}` }), value: style }))
  );
});

/** The cosmetic as the renderer would draw it; null while what is typed cannot be drawn. */
const drawn = (entry: AdminCosmetic): Cosmetic | null => parseCosmetics([entry])[0] ?? null;
const formPreview = computed(() => (editing.value ? drawn({ ...editing.value, id: editing.value.id || "preview", colors: parseColorList(editing.value.colorText) }) : null));

/** The names of the form: what is written here, else the site's own, so saving a built-in one keeps them. */
function formNames(entry: AdminCosmetic): Record<string, string> {
  return Object.fromEntries(LOCALES.map((code) => [code, entry.names[code] ?? COSMETIC_TEXTS[code]?.[entry.id] ?? ""]));
}

// A sound needs a style and has no colours: a kind chosen in the form brings its first recipe.
watch(
  () => editing.value?.kind,
  (kind) => {
    if (!editing.value || !kind || !isSoundKind(kind)) return;
    if (!styleItems.value.some((item) => item.value === editing.value!.style)) editing.value.style = styleItems.value[0]?.value ?? null;
    editing.value.colorText = "";
  }
);

function add() {
  isNew.value = true;
  editing.value = { id: "", kind: props.cosmetics.kinds.value[0] ?? "skin", price: 100, colors: [], colorText: "#ffffff", step: 1, enabled: true, names: { en: "", pt: "" }, style: null, unlockedBy: "" };
}

function edit(entry: AdminCosmetic) {
  isNew.value = false;
  editing.value = { ...entry, colorText: entry.colors.join(", "), names: formNames(entry), style: entry.style ?? null, unlockedBy: entry.unlockedBy ?? "" };
}

async function save() {
  if (!editing.value) return;
  busy.value = true;
  // When it leaves the shop and whether it has one copy are how it was made: the manager keeps them.
  const { colorText, until: _until, unique: _unique, ...entry } = editing.value;
  // A style belongs to a kind: one left over from another kind picked before is not sent.
  const style = styleItems.value.some((item) => item.value === entry.style) ? entry.style : null;
  const saved = await props.cosmetics.save({ ...entry, style, id: entry.id.trim(), price: Number(entry.price), step: Number(entry.step), colors: isSoundKind(entry.kind) ? [] : parseColorList(colorText) });
  busy.value = false;
  if (saved) editing.value = null;
}

async function toggle(entry: AdminCosmetic) {
  await props.cosmetics.save({ ...entry, enabled: !entry.enabled, names: entry.until ? entry.names : formNames(entry) });
}

async function confirmDelete() {
  const target = confirmingDelete.value;
  confirmingDelete.value = null;
  if (target) await props.cosmetics.remove(target.id);
}

onMounted(() => void props.cosmetics.load());
</script>

<template>
  <div data-test="cosmetics-editor">
    <VAlert v-if="!writable" type="info" variant="tonal" class="mb-3" data-test="cosmetics-readonly">{{ getText({ key: "admin.cosmetics.readOnly" }) }}</VAlert>
    <div v-if="errorText && !editing" class="text-error mb-2" role="alert" data-test="cosmetics-error">{{ errorText }}</div>

    <div class="d-flex align-center mb-2">
      <div class="text-caption">{{ getText({ key: "admin.cosmetics.hint" }) }}</div>
      <VSpacer />
      <VBtn size="small" class="mr-2" data-test="cosmetic-samples" @click="showSamples">{{ getText({ key: "admin.cosmetics.samples" }) }}</VBtn>
      <VBtn size="small" color="primary" :disabled="!writable" data-test="cosmetic-add" @click="add">{{ getText({ key: "admin.cosmetics.add" }) }}</VBtn>
    </div>
    <div v-if="drops" class="text-caption mb-2" data-test="cosmetic-drops">
      {{ drops.enabled ? getText({ key: "admin.cosmetics.dropsOn", params: { perDay: drops.perDay, hours: drops.hours } }) : getText({ key: "admin.cosmetics.dropsOff" }) }}
    </div>

    <VTable density="compact">
      <thead>
        <tr>
          <th>{{ getText({ key: "admin.cosmetics.colLook" }) }}</th>
          <SortableHeader :label="getText({ key: 'admin.cosmetics.colName' })" v-bind="table.header('name')" @toggle="table.toggle('name')" />
          <SortableHeader :label="getText({ key: 'admin.cosmetics.colKind' })" v-bind="table.header('kind')" @toggle="table.toggle('kind')" />
          <SortableHeader :label="getText({ key: 'admin.cosmetics.colPrice' })" v-bind="table.header('price')" @toggle="table.toggle('price')" />
          <SortableHeader :label="getText({ key: 'admin.cosmetics.colUnlock' })" v-bind="table.header('unlockedBy')" @toggle="table.toggle('unlockedBy')" />
          <SortableHeader :label="getText({ key: 'admin.cosmetics.colOn' })" v-bind="table.header('enabled')" @toggle="table.toggle('enabled')" />
          <th />
          <th />
        </tr>
      </thead>
      <tbody>
        <tr v-for="entry in table.sortedRows.value" :key="entry.id" :class="{ off: !entry.enabled }" :data-test="`cosmetic-${entry.id}`">
          <td class="look"><CosmeticPreview v-if="drawn(entry)" :cosmetic="drawn(entry)!" /></td>
          <td>
            <div>{{ nameOf(entry) }}</div>
            <div class="text-caption id">{{ entry.id }}</div>
            <div v-if="entry.until" class="text-caption id">{{ getText({ key: entry.unique ? "admin.cosmetics.madeUnique" : "admin.cosmetics.made" }) }}</div>
          </td>
          <td>{{ kindLabel(entry.kind) }}</td>
          <td>{{ entry.unlockedBy ? "" : entry.price }}</td>
          <td class="text-caption id">{{ entry.unlockedBy ?? "" }}</td>
          <td>
            <VSwitch :model-value="entry.enabled" :disabled="!writable" density="compact" hide-details :aria-label="getText({ key: 'admin.cosmetics.colOn' })" @update:model-value="toggle(entry)" />
          </td>
          <td><VBtn size="small" :disabled="!writable" :data-test="`cosmetic-edit-${entry.id}`" @click="edit(entry)">{{ getText({ key: "admin.cosmetics.edit" }) }}</VBtn></td>
          <td><VBtn size="small" color="error" :disabled="!writable" :data-test="`cosmetic-delete-${entry.id}`" @click="confirmingDelete = entry">{{ getText({ key: "admin.delete" }) }}</VBtn></td>
        </tr>
      </tbody>
    </VTable>

    <VDialog :model-value="editing !== null" max-width="640" scrollable @update:model-value="editing = null">
      <VCard v-if="editing" :title="getText({ key: isNew ? 'admin.cosmetics.addTitle' : 'admin.cosmetics.editTitle' })" data-test="cosmetic-form">
        <VCardText>
          <VTextField v-model="editing.id" :disabled="!isNew" :label="getText({ key: 'admin.cosmetics.id' })" :hint="getText({ key: 'admin.cosmetics.idHint' })" persistent-hint density="compact" class="mb-3" data-test="cosmetic-id" />
          <div class="rule mb-3">
            <VSelect v-model="editing.kind" :disabled="!isNew" :items="cosmetics.kinds.value.map((kind) => ({ title: kindLabel(kind), value: kind }))" :label="getText({ key: 'admin.cosmetics.kind' })" density="compact" hide-details data-test="cosmetic-kind" />
            <VTextField v-model.number="editing.price" type="number" min="0" :label="getText({ key: 'admin.cosmetics.price' })" density="compact" hide-details data-test="cosmetic-price" />
          </div>
          <VTextField v-if="!isSoundKind(editing.kind)" v-model="editing.colorText" :label="getText({ key: 'admin.cosmetics.colors' })" :hint="getText({ key: `admin.cosmetics.colorHints.${editing.kind}` })" persistent-hint density="compact" class="mb-3" data-test="cosmetic-colors" />
          <VSelect v-if="styleItems.length > 0" v-model="editing.style" :items="styleItems" :label="getText({ key: 'admin.cosmetics.style' })" density="compact" hide-details class="mb-3" data-test="cosmetic-style" />
          <VTextField v-model="editing.unlockedBy" :label="getText({ key: 'admin.cosmetics.unlockedBy' })" :hint="getText({ key: 'admin.cosmetics.unlockedByHint' })" persistent-hint density="compact" class="mb-3" data-test="cosmetic-unlocked-by" />
          <VTextField v-if="editing.kind === 'skin'" v-model.number="editing.step" type="number" min="1" max="20" :label="getText({ key: 'admin.cosmetics.step' })" density="compact" hide-details class="mb-3" />
          <CosmeticPreview v-if="formPreview" :cosmetic="formPreview" class="mb-3" />
          <VSwitch v-model="editing.enabled" :label="getText({ key: 'admin.cosmetics.enabled' })" density="compact" hide-details class="mb-2" />
          <VTextField v-for="code in LOCALES" :key="code" v-model="editing.names[code]" maxlength="40" :label="`${getText({ key: 'admin.cosmetics.name' })} (${code.toUpperCase()})`" density="compact" hide-details class="mb-2" />
          <div v-if="errorText" class="text-error mt-2" role="alert" data-test="cosmetic-form-error">{{ errorText }}</div>
        </VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="editing = null">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="primary" :loading="busy" data-test="cosmetic-save" @click="save">{{ getText({ key: "admin.cosmetics.save" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VDialog>

    <VDialog v-model="showingSamples" max-width="720" scrollable>
      <VCard :title="getText({ key: 'admin.cosmetics.samplesTitle' })" data-test="cosmetic-samples-list">
        <VCardText>
          <p class="text-caption mb-3">{{ getText({ key: "admin.cosmetics.samplesHint" }) }}</p>
          <section v-for="day in cosmetics.samples.value" :key="day.day" class="mb-4">
            <h3 class="text-subtitle-2 mb-1">{{ day.day }}</h3>
            <div class="samples">
              <div v-for="sample in day.cosmetics" :key="sample.id" :data-test="`sample-${sample.id}`">
                <CosmeticPreview v-if="drawn(sample)" :cosmetic="drawn(sample)!" />
                <div>{{ nameOf(sample) }}</div>
                <div class="text-caption id">
                  {{ kindLabel(sample.kind) }} · {{ sample.price }}<template v-if="sample.unique"> · {{ getText({ key: "shop.unique" }) }}</template>
                </div>
              </div>
            </div>
          </section>
        </VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="showingSamples = false">{{ getText({ key: "admin.cosmetics.close" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VDialog>

    <VDialog :model-value="confirmingDelete !== null" max-width="420" @update:model-value="confirmingDelete = null">
      <VCard :title="getText({ key: 'admin.delete' })">
        <VCardText>{{ getText({ key: "admin.cosmetics.confirmDelete" }) }}</VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="confirmingDelete = null">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="error" data-test="cosmetic-confirm-delete" @click="confirmDelete">{{ getText({ key: "admin.delete" }) }}</VBtn>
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
.look {
  width: 140px;
  padding-block: 4px;
}
.samples {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(150px, 1fr));
  gap: 12px;
}
.rule {
  display: grid;
  grid-template-columns: 2fr 1fr;
  gap: 8px;
}
</style>
