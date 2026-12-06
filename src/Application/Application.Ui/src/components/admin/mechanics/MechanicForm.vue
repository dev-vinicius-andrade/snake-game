<script setup lang="ts">
import { computed, ref, watch } from "vue";
import { useConditionBuilder } from "@/composables/useConditionBuilder";
import type { EvaluateAnswer, EvaluateRequest } from "@/composables/useGameSettings";
import { useLocale } from "@/composables/useLocale";
import { useRuleCheck, type RuleMechanicOutcome, type useRuleMechanics } from "@/composables/useRuleMechanics";
import { conditionFields } from "@/game/conditionBuilder";
import { conditionSummary } from "@/game/conditionSummary";
import { effectIndexOf, effectSummary, paceSummary, partsWithProblems, thenPart, type ChainBoxView, type ChainPart } from "@/game/ruleChain";
import {
  canSaveRule,
  fieldProblem,
  formulaInputsOf,
  formulaSettingOf,
  newRuleEffect,
  problemsByPath,
  ruleIdProblem,
  shownPaths,
  unplacedProblemItems,
  type RuleEffect,
  type RuleMechanic,
  type RuleStatus,
} from "@/game/ruleMechanics";
import { getText } from "@/helpers";
import MechanicCondition from "./MechanicCondition.vue";
import MechanicConditionExpression from "./MechanicConditionExpression.vue";
import MechanicEffectRow from "./MechanicEffectRow.vue";
import MechanicIdentityFields from "./MechanicIdentityFields.vue";
import MechanicIdentityHeader from "./MechanicIdentityHeader.vue";
import MechanicPaceFields from "./MechanicPaceFields.vue";
import RuleChain from "./RuleChain.vue";
import RulePartDialog from "./RulePartDialog.vue";
import { builderInputLabel, effectLabel, inputLabel, powerUpLabel, settingLabel, triggerLabel } from "./labels";

/**
 * The editor of one rule mechanic: its identity on one line, then the rule as a chain of boxes (When → Only if → Then 1 … N → Pace), each
 * box opening its settings in a dialog that edits the rule as it changes. A new rule opens its identity first. The condition is made in the
 * builder, which writes the rule's `when` (or typed as an expression). The rule is checked by the server a moment after each change: every
 * problem shows on its field in its dialog and marks its box; the problems no box holds are listed under the chain. Save stays off while there
 * are any. Everything the admin types is shown as text.
 */
const props = defineProps<{ rule: RuleMechanic; isNew: boolean; takenIds: string[]; mechanics: ReturnType<typeof useRuleMechanics> }>();
const emit = defineEmits<{ (event: "saved", rule: RuleMechanic): void; (event: "deleted"): void; (event: "close"): void; (event: "reload"): void; (event: "dirty", value: boolean): void }>();

const draft = ref<RuleMechanic>(JSON.parse(JSON.stringify(props.rule)));
const options = computed(() => props.mechanics.options.value);
const limits = computed(() => options.value.limits);

const checker = useRuleCheck((rule) => props.mechanics.check(rule));
watch(draft, (rule) => checker.schedule(rule), { deep: true, immediate: true });

const busy = ref(false);
const outcome = ref<RuleMechanicOutcome | null>(null);
const confirmingDelete = ref(false);
const confirmingClose = ref(false);

/** The draft differs from the rule the editor opened with, so closing loses work. */
const isDirty = computed(() => JSON.stringify(draft.value) !== JSON.stringify(props.rule));
watch(isDirty, (value) => emit("dirty", value));

/** The part of the rule whose dialog is open; a new rule starts with its identity. */
const openPart = ref<ChainPart | null>(props.isNew ? "identity" : null);
const openEffect = computed(() => effectIndexOf(openPart.value));
const close = () => (openPart.value = null);

const problemMap = computed(() => problemsByPath(checker.problems.value));
/** The marks the chain shows: a check that answers while a dialog edits the rule waits, so boxes do not shift under the admin (F17). */
const settledProblems = ref<string[]>(checker.problems.value);
watch(checker.problems, (problems) => {
  if (openPart.value === null) settledProblems.value = problems;
});
watch(openPart, () => {
  if (openPart.value === null) settledProblems.value = checker.problems.value;
});
const problemOf = (path: string) => fieldProblem(problemMap.value, path);
const shown = computed(() => shownPaths(draft.value, options.value));
/** The problems no box holds: those of the effects as a whole, then those no field shows, each with the part that owns it when one does. */
const chainProblemItems = computed(() => [
  ...(problemMap.value.effects ?? []).map((message) => ({ path: "effects", part: thenPart(0), message })),
  ...unplacedProblemItems(problemMap.value, shown.value).map((item) => ({ ...item, part: partOfPath(item.path) })),
]);

/** The part of the rule a problem path belongs to, or null when no box holds it. */
function partOfPath(path: string): ChainPart | null {
  const match = /^effects\[(\d+)\]/.exec(path);
  return match ? thenPart(Number(match[1])) : null;
}

const idError = computed(() => {
  if (!props.isNew) return "";
  const id = draft.value.id.trim();
  if (ruleIdProblem(id, limits.value)) return getText({ key: "admin.mechanics.idFormat", params: { min: limits.value.minIdLength, max: limits.value.maxIdLength } });
  return props.takenIds.includes(id) ? getText({ key: "admin.mechanics.idTaken" }) : "";
});

const marked = computed(() => {
  const parts = partsWithProblems(problemsByPath(settledProblems.value), shown.value);
  if (idError.value) parts.add("identity");
  return parts;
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

const text = (key: string, n?: number) => getText({ key: `admin.mechanics.${key}`, params: n === undefined ? undefined : { n } });

const box = (part: ChainPart, caption: string, summary: string): ChainBoxView => ({ part, caption, summary, problem: marked.value.has(part) });

const steps = computed<ChainBoxView[]>(() => {
  void locale.value;
  const words = {
    always: text("chain.always"),
    allOf: (count: number) => text("chain.allOf", count),
    anyOf: (count: number) => text("chain.anyOf", count),
    is: text("builder.is"),
    yes: text("builder.yes"),
    no: text("builder.no"),
  };
  return [
    box("when", text("chain.when"), triggerLabel(draft.value.trigger)),
    box("onlyIf", text("chain.onlyIf"), conditionSummary(draft.value.when ?? "", fields.value, words)),
    ...draft.value.effects.map((effect, index) =>
      box(thenPart(index), text("chain.then", index + 1), effectSummary(effect, options.value, fields.value, { effect: effectLabel, kind: powerUpLabel }))
    ),
  ];
});

const pace = computed<ChainBoxView>(() => {
  void locale.value;
  const summary = paceSummary(draft.value, {
    chance: (n) => text("chain.chance", n),
    cooldown: (n) => text("chain.cooldown", n),
    mostPerLife: (n) => text("chain.mostPerLife", n),
    every: (n) => text("chain.every", n),
  });
  return box("pace", text("chain.pace"), summary);
});

const canAdd = computed(() => draft.value.effects.length < limits.value.maxEffects);

function setTrigger(trigger: string) {
  draft.value.trigger = trigger;
  if (trigger === "Tick" && typeof draft.value.everySeconds !== "number") draft.value.everySeconds = 30;
}

function patch(change: Partial<RuleMechanic>) {
  Object.assign(draft.value, change);
}

/** Adds an effect and opens it. */
function addEffect() {
  if (!canAdd.value) return;
  draft.value.effects.push(newRuleEffect(options.value.effects[0]?.name ?? "GiveMass", options.value));
  openPart.value = thenPart(draft.value.effects.length - 1);
}

function updateEffect(index: number, effect: RuleEffect) {
  draft.value.effects.splice(index, 1, effect);
}

/** Removes the open effect and closes its dialog. */
function removeEffect(index: number) {
  draft.value.effects.splice(index, 1);
  close();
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

/** Cancel: closing loses the draft's changes, so a dirty draft asks first. */
function cancel() {
  if (isDirty.value) confirmingClose.value = true;
  else emit("close");
}

const outcomeText = computed(() => (outcome.value ? getText({ key: `admin.mechanics.outcomes.${outcome.value}` }) : ""));
const checkText = computed(() => (checker.outcome.value ? getText({ key: `admin.mechanics.outcomes.${checker.outcome.value}` }) : ""));
const canSave = computed(() => canSaveRule({ problems: checker.problems.value, idError: idError.value, busy: busy.value }));
const label = computed(() => draft.value.nameEn || draft.value.id);
</script>

<template>
  <VCard :title="getText({ key: isNew ? 'admin.mechanics.newTitle' : 'admin.mechanics.editTitle' })" variant="outlined" data-test="mechanic-form">
    <VCardText>
      <MechanicIdentityHeader :id="draft.id" :name="draft.nameEn ?? ''" :status="draft.status" :problem="marked.has('identity')" @edit="openPart = 'identity'" @status="setStatus" />

      <RuleChain :steps="steps" :pace="pace" :selected="openPart" :can-add="canAdd" :checking="checker.checking.value" @open="(part: ChainPart) => (openPart = part)" @add="addEffect" />

      <div class="mt-3 status-strip" role="status" data-test="mechanic-check">
        <div v-if="outcomeText" class="text-error d-flex align-center flex-wrap ga-2" role="alert" data-test="mechanic-outcome">
          <span>{{ outcomeText }}</span>
          <VBtn v-if="outcome === 'stale' || outcome === 'notFound'" size="small" variant="tonal" data-test="mechanic-reload" @click="emit('reload')">
            {{ getText({ key: "admin.mechanics.reload" }) }}
          </VBtn>
        </div>
        <template v-else>
          <span v-if="checker.checking.value" class="form-help">{{ getText({ key: "admin.mechanics.checking" }) }}</span>
          <span v-else-if="checker.problems.value.length === 0 && !checkText" class="text-success text-caption">{{ getText({ key: "admin.mechanics.noProblems" }) }}</span>
          <span v-else-if="checker.problems.value.length > 0" class="text-error text-caption">{{ outcome === "invalid" ? getText({ key: "admin.mechanics.serverProblems" }) : getText({ key: "admin.mechanics.problemsTitle" }) }}</span>
        </template>
        <ul v-if="chainProblemItems.length > 0" class="problems text-error" data-test="mechanic-other-problems">
          <li v-for="(item, index) in chainProblemItems" :key="index">
            <button
              v-if="item.part"
              type="button"
              class="problem-link"
              :data-test="`mechanic-problem-${index}`"
              @click="openPart = item.part"
            >
              {{ item.path ? `${item.path}: ${item.message}` : item.message }}
            </button>
            <span v-else>{{ item.path ? `${item.path}: ${item.message}` : item.message }}</span>
          </li>
        </ul>
        <div v-if="checkText" class="text-warning text-caption">{{ checkText }}</div>
      </div>
    </VCardText>
    <VCardActions>
      <VBtn v-if="!isNew" color="error" variant="text" :disabled="busy" data-test="mechanic-delete" @click="confirmingDelete = true">{{ getText({ key: "admin.delete" }) }}</VBtn>
      <VSpacer />
      <VBtn data-test="mechanic-cancel" @click="cancel">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
      <VBtn color="primary" :disabled="!canSave" :loading="busy" data-test="mechanic-save" @click="save">{{ getText({ key: "admin.mechanics.save" }) }}</VBtn>
    </VCardActions>

    <RulePartDialog :open="openPart === 'identity'" :title="getText({ key: 'admin.mechanics.chain.identityTitle' })" test-key="identity" :steps="steps" :pace="pace" :selected="openPart" @close="close">
      <MechanicIdentityFields :rule="draft" :is-new="isNew" :limits="limits" :id-error="idError" :problems="problemMap" @update="patch" />
    </RulePartDialog>

    <RulePartDialog :open="openPart === 'when'" :title="getText({ key: 'admin.mechanics.builder.when' })" test-key="when" :steps="steps" :pace="pace" :selected="openPart" @close="close">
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
      <p class="form-help" data-test="mechanic-trigger-note">{{ getText({ key: "admin.mechanics.chain.whenNote" }) }}</p>
    </RulePartDialog>

    <RulePartDialog :open="openPart === 'onlyIf'" :title="getText({ key: 'admin.mechanics.builder.onlyIf' })" test-key="onlyIf" :steps="steps" :pace="pace" :selected="openPart" @close="close">
      <MechanicCondition :condition="condition" :fields="fields" :problems="whenProblems" />
      <MechanicConditionExpression :condition="condition" :setting="whenSetting" :error="problemOf('when')" :evaluate="evaluate" @update="(value: string) => (draft.when = value)" />
    </RulePartDialog>

    <RulePartDialog
      :open="openEffect !== null && openEffect < draft.effects.length"
      :title="getText({ key: 'admin.mechanics.chain.thenTitle', params: { n: (openEffect ?? 0) + 1 } })"
      test-key="then"
      :steps="steps"
      :pace="pace"
      :selected="openPart"
      @close="close"
    >
      <template v-if="openEffect !== null && draft.effects[openEffect]">
        <p class="form-help">{{ getText({ key: "admin.mechanics.effectsHint", params: { max: limits.maxEffects } }) }}</p>
        <MechanicEffectRow
          :key="openEffect"
          :effect="draft.effects[openEffect]"
          :index="openEffect"
          :options="options"
          :inputs="inputs"
          :fields="fields"
          :problems="problemMap"
          :can-remove="draft.effects.length > limits.minEffects"
          :evaluate="evaluate"
          @update="(value: RuleEffect) => updateEffect(openEffect!, value)"
          @remove="removeEffect(openEffect!)"
        />
      </template>
    </RulePartDialog>

    <RulePartDialog :open="openPart === 'pace'" :title="getText({ key: 'admin.mechanics.sectionPace' })" test-key="pace" :steps="steps" :pace="pace" :selected="openPart" @close="close">
      <MechanicPaceFields :rule="draft" :limits="limits" :problems="problemMap" @update="patch" />
    </RulePartDialog>

    <VDialog v-model="confirmingClose" max-width="420">
      <VCard :title="getText({ key: 'admin.mechanics.closeTitle' })" data-test="mechanic-close-dialog">
        <VCardText>{{ getText({ key: "admin.mechanics.confirmClose" }) }}</VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn data-test="mechanic-cancel-keep" @click="confirmingClose = false">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="error" data-test="mechanic-cancel-discard" @click="confirmingClose = false; emit('close')">{{ getText({ key: "admin.mechanics.discard" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VDialog>

    <VDialog v-model="confirmingDelete" max-width="420">
      <VCard :title="getText({ key: 'admin.delete' })" data-test="mechanic-delete-dialog">
        <VCardText>{{ getText({ key: "admin.mechanics.confirmDelete", params: { name: label, status: getText({ key: `admin.mechanics.status.${draft.status}` }) } }) }}</VCardText>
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
.form-help {
  margin: 4px 0;
  font-size: 0.75rem;
  opacity: 0.7;
}
.problems {
  margin: 4px 0 0 16px;
}
.problem-link {
  padding: 0;
  border: none;
  background: none;
  color: inherit;
  font: inherit;
  text-align: left;
  text-decoration: underline;
  cursor: pointer;
}
</style>
