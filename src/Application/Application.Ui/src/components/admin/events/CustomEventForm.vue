<script setup lang="ts">
import { computed, ref } from "vue";
import GameIcon from "@/components/game/GameIcon.vue";
import { isCheck, type CustomEventOutcome, type useAdminCustomEvents } from "@/composables/useAdminCustomEvents";
import { estimateCost, idProblem, isDangerous, newEffect, type CustomEventBlock, type CustomEventCost, type CustomEventEffect, type CustomEventPlace, type CustomEventRecipe, type CustomEventStatus } from "@/game/customEventForm";
import { PERK_ICON_CHOICES } from "@/game/perkInfo";
import { getText } from "@/helpers";
import CustomEffectEditor from "./CustomEffectEditor.vue";
import CustomEventStatusMenu from "./CustomEventStatusMenu.vue";

/**
 * The form of one custom event, in sections: Look, When, Where and What happens, with the cost it will have worked out as it changes.
 * Check asks the server what it would say; Save sends it. A recipe whose strikes hit heads is flagged dangerous and asks twice before it
 * is saved. Everything the admin types is shown as text.
 */
const props = defineProps<{ recipe: CustomEventRecipe; isNew: boolean; takenIds: string[]; events: ReturnType<typeof useAdminCustomEvents> }>();
const emit = defineEmits<{ (event: "close"): void; (event: "saved"): void }>();

const draft = ref<CustomEventRecipe>(JSON.parse(JSON.stringify(props.recipe)));
const options = computed(() => props.events.options.value);
const limits = computed(() => options.value.limits);
const isOwner = computed(() => props.events.isOwner.value);

const busy = ref(false);
/** What the last Check or Save said: the server's problems, and an outcome that is not a list of problems. */
const problems = ref<string[] | null>(null);
const serverCost = ref<CustomEventCost | null>(null);
const outcome = ref<CustomEventOutcome | null>(null);
const confirmingDanger = ref(false);

const cost = computed(() => estimateCost(draft.value, limits.value));
const dangerous = computed(() => isDangerous(draft.value));

const idError = computed(() => {
  if (!props.isNew) return "";
  const id = draft.value.id.trim();
  const problem = idProblem(id);
  if (problem) return getText({ key: `adminEvents.${problem}` });
  return props.takenIds.includes(id) ? getText({ key: "adminEvents.idTaken" }) : "";
});

const placeItems = computed(() => options.value.places.map((place) => ({ value: place, title: getText({ key: `adminEvents.places.${place}` }) })));
const tintOn = computed(() => !!draft.value.tintColour);

function setTint(on: boolean) {
  draft.value.tintColour = on ? "#000000" : null;
  draft.value.tintAlpha = on ? Math.min(0.3, limits.value.maxTintAlpha) : null;
}

function addEffect(block: CustomEventBlock) {
  if (draft.value.effects.length < limits.value.maxEffects) draft.value.effects.push(newEffect(block, options.value.effects));
}

function updateEffect(index: number, effect: CustomEventEffect) {
  draft.value.effects.splice(index, 1, effect);
}

function setStatus(status: CustomEventStatus) {
  draft.value.status = status;
}

function clearAnswer() {
  problems.value = null;
  serverCost.value = null;
  outcome.value = null;
}

async function check() {
  clearAnswer();
  busy.value = true;
  const answer = await props.events.check(draft.value);
  busy.value = false;
  if (isCheck(answer)) {
    problems.value = answer.problems;
    serverCost.value = answer.cost;
  } else outcome.value = answer.outcome;
}

/** A dangerous recipe asks once more before it is saved. */
function askSave() {
  if (dangerous.value) confirmingDanger.value = true;
  else void save();
}

async function save() {
  confirmingDanger.value = false;
  clearAnswer();
  busy.value = true;
  const result = await props.events.save(draft.value);
  busy.value = false;
  if (result.outcome === "done") return emit("saved");
  if (result.outcome === "invalid") problems.value = result.problems;
  else outcome.value = result.outcome;
}

const outcomeText = computed(() => (outcome.value ? getText({ key: `adminEvents.outcomes.${outcome.value}` }) : ""));
const canSave = computed(() => !busy.value && !idError.value);
</script>

<template>
  <VCard :title="getText({ key: isNew ? 'adminEvents.addTitle' : 'adminEvents.editTitle' })" data-test="event-form">
    <VCardText>
      <section class="form-section" data-section="look">
        <h3>{{ getText({ key: "adminEvents.sectionLook" }) }}</h3>
        <div class="field-grid">
          <VTextField
            v-model="draft.id"
            :disabled="!isNew"
            density="compact"
            maxlength="40"
            :label="getText({ key: 'adminEvents.id' })"
            :hint="getText({ key: 'adminEvents.idHint' })"
            persistent-hint
            :error-messages="idError ? [idError] : []"
            data-test="event-id"
          />
          <div class="status-field">
            <span class="text-caption mr-2">{{ getText({ key: "adminEvents.colStatus" }) }}</span>
            <CustomEventStatusMenu :status="draft.status" :is-owner="isOwner" @change="setStatus" />
          </div>
          <VTextField v-model="draft.nameEn" density="compact" :maxlength="limits.maxNameLength" :label="getText({ key: 'adminEvents.nameEn' })" data-test="event-name-en" />
          <VTextField v-model="draft.namePt" density="compact" :maxlength="limits.maxNameLength" :label="getText({ key: 'adminEvents.namePt' })" />
          <VTextField v-model="draft.textEn" density="compact" :maxlength="limits.maxTextLength" :label="getText({ key: 'adminEvents.textEn' })" />
          <VTextField v-model="draft.textPt" density="compact" :maxlength="limits.maxTextLength" :label="getText({ key: 'adminEvents.textPt' })" />
        </div>
        <p class="form-help">
          {{ getText({ key: "adminEvents.placeholdersHint" }) }}
          <code v-for="placeholder in options.placeholders" :key="placeholder" class="mr-1">{{ placeholder }}</code>
        </p>
        <div class="field-grid">
          <VCombobox v-model="draft.icon" :items="PERK_ICON_CHOICES" density="compact" hide-details :label="getText({ key: 'adminEvents.icon' })">
            <template #prepend-inner><GameIcon :name="draft.icon" :size="20" :style="{ color: draft.colour }" /></template>
            <template #item="{ props: item }">
              <VListItem v-bind="item"><template #prepend><GameIcon :name="item.title" :size="22" class="mr-3" /></template></VListItem>
            </template>
          </VCombobox>
          <VTextField v-model="draft.colour" type="color" density="compact" hide-details :label="getText({ key: 'adminEvents.colour' })" />
          <VSelect v-model="draft.sound" :items="options.sounds" density="compact" hide-details :label="getText({ key: 'adminEvents.sound' })" />
          <VSwitch v-model="draft.compass" color="primary" density="compact" hide-details :label="getText({ key: 'adminEvents.compass' })" />
          <VSwitch :model-value="tintOn" color="primary" density="compact" hide-details :label="getText({ key: 'adminEvents.tint' })" @update:model-value="(value: unknown) => setTint(value === true)" />
          <template v-if="tintOn">
            <VTextField v-model="draft.tintColour" type="color" density="compact" hide-details :label="getText({ key: 'adminEvents.tintColour' })" />
            <VSlider :model-value="draft.tintAlpha ?? 0" :min="0" :max="limits.maxTintAlpha" :step="0.05" density="compact" hide-details thumb-label :label="getText({ key: 'adminEvents.tintAlpha' })" @update:model-value="(value: number) => (draft.tintAlpha = value)" />
          </template>
        </div>
      </section>

      <section class="form-section" data-section="when">
        <h3>{{ getText({ key: "adminEvents.sectionWhen" }) }}</h3>
        <div class="field-grid">
          <VTextField v-model.number="draft.minIntervalSeconds" type="number" :min="limits.minIntervalSeconds" :max="limits.maxIntervalSeconds" density="compact" hide-details :label="getText({ key: 'adminEvents.minInterval' })" />
          <VTextField v-model.number="draft.maxIntervalSeconds" type="number" :min="limits.minIntervalSeconds" :max="limits.maxIntervalSeconds" density="compact" hide-details :label="getText({ key: 'adminEvents.maxInterval' })" />
          <VTextField v-model.number="draft.minPlayers" type="number" min="1" :max="limits.maxMinPlayers" density="compact" hide-details :label="getText({ key: 'adminEvents.minPlayers' })" />
          <VTextField v-model.number="draft.durationSeconds" type="number" :min="limits.minDurationSeconds" :max="limits.maxDurationSeconds" density="compact" hide-details :label="getText({ key: 'adminEvents.duration' })" />
          <VTextField v-model.number="draft.warningSeconds" type="number" min="0" :max="limits.maxWarningSeconds" density="compact" hide-details :label="getText({ key: 'adminEvents.warning' })" />
        </div>
        <p class="form-help">{{ getText({ key: "adminEvents.whenHint" }) }}</p>
      </section>

      <section class="form-section" data-section="where">
        <h3>{{ getText({ key: "adminEvents.sectionWhere" }) }}</h3>
        <div class="field-grid">
          <VSelect
            :model-value="draft.place"
            :items="placeItems"
            item-title="title"
            item-value="value"
            density="compact"
            hide-details
            :label="getText({ key: 'adminEvents.place' })"
            @update:model-value="(value: CustomEventPlace) => (draft.place = value)"
          />
          <VTextField
            v-model.number="draft.radius"
            type="number"
            :min="limits.minAreaRadius"
            :max="limits.maxAreaRadius"
            :disabled="draft.place === 'Map'"
            density="compact"
            hide-details
            :label="getText({ key: 'adminEvents.radius' })"
          />
        </div>
      </section>

      <section class="form-section" data-section="what">
        <div class="d-flex align-center">
          <h3>{{ getText({ key: "adminEvents.sectionWhat" }) }}</h3>
          <VSpacer />
          <VMenu>
            <template #activator="{ props: activator }">
              <VBtn v-bind="activator" size="small" variant="tonal" :disabled="draft.effects.length >= limits.maxEffects" data-test="event-add-effect">
                {{ getText({ key: "adminEvents.addEffect" }) }}
              </VBtn>
            </template>
            <VList density="compact">
              <VListItem v-for="block in options.blocks" :key="block" :data-test="`event-add-${block}`" @click="addEffect(block)">
                <VListItemTitle>{{ getText({ key: `adminEvents.blocks.${block}` }) }}</VListItemTitle>
              </VListItem>
            </VList>
          </VMenu>
        </div>
        <p class="form-help">{{ getText({ key: "adminEvents.effectsHint", params: { max: limits.maxEffects } }) }}</p>
        <p v-if="draft.effects.length === 0" class="text-warning form-help">{{ getText({ key: "adminEvents.noEffects" }) }}</p>
        <CustomEffectEditor
          v-for="(effect, index) in draft.effects"
          :key="index"
          :effect="effect"
          :index="index"
          :duration-seconds="draft.durationSeconds"
          :limits="limits"
          :kinds="options.effects"
          :looks="options.looks"
          @update="(value: CustomEventEffect) => updateEffect(index, value)"
          @remove="draft.effects.splice(index, 1)"
        />
      </section>

      <section class="form-section cost" data-section="cost" data-test="event-cost">
        <h3>{{ getText({ key: "adminEvents.sectionCost" }) }}</h3>
        <div>{{ getText({ key: "adminEvents.costLine", params: { objects: cost.objects, bytes: cost.snapshotBytes, danger: cost.danger } }) }}</div>
        <p class="form-help">{{ getText({ key: "adminEvents.costHint" }) }}</p>
        <VAlert v-if="dangerous" type="error" variant="tonal" density="compact" class="mt-2" data-test="event-dangerous">{{ getText({ key: "adminEvents.dangerousHint" }) }}</VAlert>
      </section>

      <div v-if="problems !== null" class="mt-3" data-test="event-problems" role="status">
        <div v-if="problems.length === 0" class="text-success">{{ getText({ key: "adminEvents.noProblems" }) }}</div>
        <template v-else>
          <div class="text-error">{{ getText({ key: "adminEvents.problemsTitle" }) }}</div>
          <ul class="problems">
            <li v-for="(problem, index) in problems" :key="index">{{ problem }}</li>
          </ul>
        </template>
        <div v-if="serverCost" class="form-help">
          {{ getText({ key: "adminEvents.serverCost", params: { objects: serverCost.objects, bytes: serverCost.snapshotBytes, danger: serverCost.danger } }) }}
        </div>
      </div>
      <div v-if="outcomeText" class="text-error mt-3" role="alert" data-test="event-outcome">{{ outcomeText }}</div>
    </VCardText>
    <VCardActions>
      <VBtn :loading="busy" data-test="event-check" @click="check">{{ getText({ key: "adminEvents.check" }) }}</VBtn>
      <VSpacer />
      <VBtn @click="emit('close')">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
      <VBtn color="primary" :disabled="!canSave" :loading="busy" data-test="event-save" @click="askSave">{{ getText({ key: "adminEvents.save" }) }}</VBtn>
    </VCardActions>

    <VDialog v-model="confirmingDanger" max-width="460">
      <VCard :title="getText({ key: 'adminEvents.dangerous' })" data-test="event-danger-confirm">
        <VCardText>{{ getText({ key: "adminEvents.confirmDangerous" }) }}</VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="confirmingDanger = false">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="error" data-test="event-danger-save" @click="save">{{ getText({ key: "adminEvents.saveAnyway" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VDialog>
  </VCard>
</template>

<style scoped>
.form-section {
  margin-top: 16px;
}
.form-section:first-child {
  margin-top: 0;
}
.form-section h3 {
  margin: 0 0 4px;
  font-size: 1rem;
}
.form-help {
  margin: 4px 0;
  font-size: 12px;
  opacity: 0.7;
}
.field-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(200px, 1fr));
  gap: 8px;
  align-items: center;
  margin-top: 8px;
}
.status-field {
  display: flex;
  align-items: center;
}
.cost {
  padding: 8px 12px;
  border: 1px solid var(--snake-line, currentColor);
}
.problems {
  margin: 4px 0 0 20px;
}
</style>
