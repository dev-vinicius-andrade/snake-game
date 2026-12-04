<script setup lang="ts">
import { computed, ref, watch } from "vue";
import { useConditionBuilder } from "@/composables/useConditionBuilder";
import type { EvaluateAnswer, EvaluateRequest } from "@/composables/useGameSettings";
import { useLocale } from "@/composables/useLocale";
import { useRuleCheck, type RuleMechanicOutcome, type useRuleMechanics } from "@/composables/useRuleMechanics";
import { conditionFields } from "@/game/conditionBuilder";
import {
  canSaveRule,
  fieldProblem,
  formulaInputsOf,
  formulaSettingOf,
  newRuleEffect,
  problemsByPath,
  ruleIdProblem,
  shownPaths,
  unplacedProblems,
  type RuleEffect,
  type RuleMechanic,
  type RuleStatus,
} from "@/game/ruleMechanics";
import { getText } from "@/helpers";
import MechanicCondition from "./MechanicCondition.vue";
import MechanicConditionExpression from "./MechanicConditionExpression.vue";
import MechanicEffectRow from "./MechanicEffectRow.vue";
import MechanicStatusMenu from "./MechanicStatusMenu.vue";
import RuleFlow from "./RuleFlow.vue";
import { builderInputLabel, inputLabel, settingLabel, triggerLabel } from "./labels";

/**
 * The editor of one rule mechanic: Identity, then the rule as a flow (When the trigger -> Only if the condition -> Then the effects) with the
 * condition's expression under it, then Pace. The condition is made in the builder, which writes the rule's `when` (or typed as an expression).
 * The rule is checked by the server a moment after each change and every problem shows on its field; Save stays off while there are any.
 * Everything the admin types is shown as text.
 */
const props = defineProps<{ rule: RuleMechanic; isNew: boolean; takenIds: string[]; mechanics: ReturnType<typeof useRuleMechanics> }>();
const emit = defineEmits<{ (event: "saved", rule: RuleMechanic): void; (event: "deleted"): void; (event: "close"): void; (event: "reload"): void }>();

const draft = ref<RuleMechanic>(JSON.parse(JSON.stringify(props.rule)));
const options = computed(() => props.mechanics.options.value);
const limits = computed(() => options.value.limits);

const checker = useRuleCheck((rule) => props.mechanics.check(rule));
watch(draft, (rule) => checker.schedule(rule), { deep: true, immediate: true });

const busy = ref(false);
const outcome = ref<RuleMechanicOutcome | null>(null);
const confirmingDelete = ref(false);

const problemMap = computed(() => problemsByPath(checker.problems.value));
const problemOf = (path: string) => fieldProblem(problemMap.value, path);
const otherProblems = computed(() => unplacedProblems(problemMap.value, shownPaths(draft.value, options.value)));

const idError = computed(() => {
  if (!props.isNew) return "";
  const id = draft.value.id.trim();
  if (ruleIdProblem(id, limits.value)) return getText({ key: "admin.mechanics.idFormat", params: { min: limits.value.minIdLength, max: limits.value.maxIdLength } });
  return props.takenIds.includes(id) ? getText({ key: "admin.mechanics.idTaken" }) : "";
});

const triggerItems = computed(() => options.value.triggers.map((trigger) => ({ value: trigger.name, title: triggerLabel(trigger.name) })));
const inputs = computed(() => formulaInputsOf(draft.value.trigger, options.value).map((input) => ({ ...input, label: inputLabel(input.name) })));
const whenSetting = computed(() =>
  formulaSettingOf("when", getText({ key: "admin.mechanics.when" }), inputs.value, options.value.settingInputs, getText({ key: "admin.mechanics.whenHint" }))
);

/** The calculator runs the expression on the server with the trigger's inputs. */
const evaluate = (request: EvaluateRequest): Promise<EvaluateAnswer | null> => props.mechanics.evaluate(draft.value.trigger, request);

/** The condition as the builder's boxes (or as an expression); it writes `draft.when`. */
const condition = useConditionBuilder({ get: () => draft.value.when ?? "", set: (text) => (draft.value.when = text) });
const { locale } = useLocale();
/** What a row of the condition (or an amount) may read: the trigger's inputs and the game settings, by their names in the language. */
const fields = computed(() =>
  conditionFields(draft.value.trigger, options.value, { input: builderInputLabel, setting: (name) => settingLabel(name, locale.value) })
);
const whenProblems = computed(() => problemMap.value.when ?? []);

function setTrigger(trigger: string) {
  draft.value.trigger = trigger;
  if (trigger === "Tick" && typeof draft.value.everySeconds !== "number") draft.value.everySeconds = 30;
}

/** A number field; an empty or bad entry is left as it was. */
function setNumber(key: "cooldownSeconds" | "mostPerLife" | "everySeconds", raw: unknown) {
  const value = Number(raw);
  if (raw !== "" && raw !== null && Number.isFinite(value)) draft.value[key] = value;
}

function addEffect() {
  if (draft.value.effects.length < limits.value.maxEffects) draft.value.effects.push(newRuleEffect(options.value.effects[0]?.name ?? "GiveMass", options.value));
}

function updateEffect(index: number, effect: RuleEffect) {
  draft.value.effects.splice(index, 1, effect);
}

function setStatus(status: RuleStatus) {
  draft.value.status = status;
}

async function save() {
  outcome.value = null;
  busy.value = true;
  const result = await props.mechanics.save(draft.value);
  busy.value = false;
  if (result.outcome === "done") return emit("saved", result.rule ?? draft.value);
  if (result.outcome === "invalid") checker.set(result.problems);
  outcome.value = result.outcome;
}

async function confirmDelete() {
  confirmingDelete.value = false;
  busy.value = true;
  const result = await props.mechanics.remove(draft.value.id);
  busy.value = false;
  if (result.outcome === "done") emit("deleted");
  else outcome.value = result.outcome;
}

const outcomeText = computed(() => (outcome.value ? getText({ key: `admin.mechanics.outcomes.${outcome.value}` }) : ""));
const checkText = computed(() => (checker.outcome.value ? getText({ key: `admin.mechanics.outcomes.${checker.outcome.value}` }) : ""));
const canSave = computed(() => canSaveRule({ problems: checker.problems.value, idError: idError.value, busy: busy.value }));
const label = computed(() => draft.value.nameEn || draft.value.id);
</script>

<template>
  <VCard :title="getText({ key: isNew ? 'admin.mechanics.newTitle' : 'admin.mechanics.editTitle' })" variant="outlined" data-test="mechanic-form">
    <VCardText>
      <section class="form-section" data-section="identity">
        <h3>{{ getText({ key: "admin.mechanics.sectionIdentity" }) }}</h3>
        <div class="field-grid">
          <VTextField
            v-model="draft.id"
            :disabled="!isNew"
            density="compact"
            :maxlength="limits.maxIdLength"
            :label="getText({ key: 'admin.mechanics.id' })"
            :hint="getText({ key: 'admin.mechanics.idHint', params: { min: limits.minIdLength, max: limits.maxIdLength } })"
            persistent-hint
            :error-messages="idError ? [idError] : problemOf('id') ?? []"
            data-test="mechanic-id"
          />
          <div class="status-field">
            <span class="text-caption mr-2">{{ getText({ key: "admin.mechanics.colStatus" }) }}</span>
            <MechanicStatusMenu :status="draft.status" @change="setStatus" />
          </div>
          <VTextField v-model="draft.nameEn" density="compact" :maxlength="limits.maxNameLength" :label="getText({ key: 'admin.mechanics.nameEn' })" :error-messages="problemOf('nameEn') ?? []" />
          <VTextField v-model="draft.namePt" density="compact" :maxlength="limits.maxNameLength" :label="getText({ key: 'admin.mechanics.namePt' })" :error-messages="problemOf('namePt') ?? []" />
        </div>
        <VTextarea
          v-model="draft.description"
          rows="2"
          auto-grow
          density="compact"
          class="mt-2"
          :maxlength="limits.maxDescriptionLength"
          :label="getText({ key: 'admin.mechanics.description' })"
          :error-messages="problemOf('description') ?? []"
        />
      </section>

      <RuleFlow>
        <template #when>
          <h3 class="flow-title">{{ getText({ key: "admin.mechanics.builder.when" }) }}</h3>
          <VSelect
            :model-value="draft.trigger"
            :items="triggerItems"
            item-title="title"
            item-value="value"
            density="compact"
            :label="getText({ key: 'admin.mechanics.trigger' })"
            :error-messages="problemOf('trigger') ?? []"
            data-test="mechanic-trigger"
            @update:model-value="setTrigger"
          />
          <VTextField
            v-if="draft.trigger === 'Tick'"
            :model-value="draft.everySeconds ?? ''"
            type="number"
            :min="limits.minEverySeconds"
            :max="limits.maxEverySeconds"
            density="compact"
            class="mt-2"
            :label="getText({ key: 'admin.mechanics.everySeconds' })"
            :hint="getText({ key: 'admin.mechanics.everySecondsHint', params: { min: limits.minEverySeconds, max: limits.maxEverySeconds } })"
            persistent-hint
            :error-messages="problemOf('everySeconds') ?? []"
            data-test="mechanic-every"
            @update:model-value="(value: unknown) => setNumber('everySeconds', value)"
          />
        </template>
        <template #condition>
          <MechanicCondition :condition="condition" :fields="fields" :problems="whenProblems" />
        </template>
        <template #then>
          <div class="d-flex align-center">
            <h3 class="flow-title">{{ getText({ key: "admin.mechanics.builder.then" }) }}</h3>
            <VSpacer />
            <VBtn size="small" variant="tonal" prepend-icon="mdi-plus" :disabled="draft.effects.length >= limits.maxEffects" data-test="mechanic-add-effect" @click="addEffect">
              {{ getText({ key: "admin.mechanics.builder.addEffect" }) }}
            </VBtn>
          </div>
          <p class="form-help">{{ getText({ key: "admin.mechanics.effectsHint", params: { max: limits.maxEffects } }) }}</p>
          <div v-if="problemOf('effects')" class="text-error text-caption" role="alert">{{ problemOf("effects") }}</div>
          <MechanicEffectRow
            v-for="(effect, index) in draft.effects"
            :key="index"
            :effect="effect"
            :index="index"
            :options="options"
            :inputs="inputs"
            :fields="fields"
            :problems="problemMap"
            :can-remove="draft.effects.length > limits.minEffects"
            :evaluate="evaluate"
            @update="(value: RuleEffect) => updateEffect(index, value)"
            @remove="draft.effects.splice(index, 1)"
          />
        </template>
      </RuleFlow>
      <MechanicConditionExpression :condition="condition" :setting="whenSetting" :error="problemOf('when')" :evaluate="evaluate" @update="(value: string) => (draft.when = value)" />

      <section class="form-section" data-section="pace">
        <h3>{{ getText({ key: "admin.mechanics.sectionPace" }) }}</h3>
        <div class="field-grid">
          <div>
            <VSlider
              :model-value="draft.chance"
              :min="0"
              :max="1"
              :step="0.05"
              density="compact"
              thumb-label
              :label="getText({ key: 'admin.mechanics.chance' })"
              :hint="getText({ key: 'admin.mechanics.chanceHint' })"
              persistent-hint
              :error-messages="problemOf('chance') ?? []"
              data-test="mechanic-chance"
              @update:model-value="(value: number) => (draft.chance = value)"
            />
          </div>
          <VTextField
            :model-value="draft.cooldownSeconds"
            type="number"
            min="0"
            :max="limits.maxCooldownSeconds"
            density="compact"
            :label="getText({ key: 'admin.mechanics.cooldown' })"
            :hint="getText({ key: 'admin.mechanics.cooldownHint', params: { max: limits.maxCooldownSeconds } })"
            persistent-hint
            :error-messages="problemOf('cooldownSeconds') ?? []"
            @update:model-value="(value: unknown) => setNumber('cooldownSeconds', value)"
          />
          <VTextField
            :model-value="draft.mostPerLife"
            type="number"
            min="1"
            :max="limits.maxPerLife"
            density="compact"
            :label="getText({ key: 'admin.mechanics.mostPerLife' })"
            :hint="getText({ key: 'admin.mechanics.mostPerLifeHint', params: { max: limits.maxPerLife } })"
            persistent-hint
            :error-messages="problemOf('mostPerLife') ?? []"
            @update:model-value="(value: unknown) => setNumber('mostPerLife', value)"
          />
        </div>
      </section>

      <div class="mt-3" role="status" data-test="mechanic-check">
        <span v-if="checker.checking.value" class="form-help">{{ getText({ key: "admin.mechanics.checking" }) }}</span>
        <span v-else-if="checker.problems.value.length === 0 && !checkText" class="text-success text-caption">{{ getText({ key: "admin.mechanics.noProblems" }) }}</span>
        <span v-else-if="checker.problems.value.length > 0" class="text-error text-caption">{{ getText({ key: "admin.mechanics.problemsTitle" }) }}</span>
        <ul v-if="otherProblems.length > 0" class="problems text-error" data-test="mechanic-other-problems">
          <li v-for="(problem, index) in otherProblems" :key="index">{{ problem }}</li>
        </ul>
        <div v-if="checkText" class="text-warning text-caption">{{ checkText }}</div>
      </div>
      <div v-if="outcomeText" class="text-error mt-3 d-flex align-center flex-wrap ga-2" role="alert" data-test="mechanic-outcome">
        <span>{{ outcomeText }}</span>
        <VBtn v-if="outcome === 'stale' || outcome === 'notFound'" size="small" variant="tonal" data-test="mechanic-reload" @click="emit('reload')">
          {{ getText({ key: "admin.mechanics.reload" }) }}
        </VBtn>
      </div>
    </VCardText>
    <VCardActions>
      <VBtn v-if="!isNew" color="error" variant="text" :disabled="busy" data-test="mechanic-delete" @click="confirmingDelete = true">{{ getText({ key: "admin.delete" }) }}</VBtn>
      <VSpacer />
      <VBtn @click="emit('close')">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
      <VBtn color="primary" :disabled="!canSave" :loading="busy" data-test="mechanic-save" @click="save">{{ getText({ key: "admin.mechanics.save" }) }}</VBtn>
    </VCardActions>

    <VDialog v-model="confirmingDelete" max-width="420">
      <VCard :title="getText({ key: 'admin.delete' })">
        <VCardText>{{ getText({ key: "admin.mechanics.confirmDelete", params: { name: label } }) }}</VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="confirmingDelete = false">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="error" data-test="mechanic-confirm-delete" @click="confirmDelete">{{ getText({ key: "admin.delete" }) }}</VBtn>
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
.form-section h3,
.flow-title {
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
.problems {
  margin: 4px 0 0 20px;
}
</style>
