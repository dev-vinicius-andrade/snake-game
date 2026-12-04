<script setup lang="ts">
import { fieldProblem, type RuleLimits, type RuleMechanic } from "@/game/ruleMechanics";
import { getText } from "@/helpers";

type Identity = Pick<RuleMechanic, "id" | "nameEn" | "namePt" | "description">;

/** The id (typed only for a new rule), the names in both languages and the description of a rule, each with its problems of the check. */
const props = defineProps<{ rule: Identity; isNew: boolean; limits: RuleLimits; idError: string; problems: Record<string, string[]> }>();
const emit = defineEmits<{ (event: "update", patch: Partial<Identity>): void }>();

const problemOf = (path: string) => fieldProblem(props.problems, path);
</script>

<template>
  <div class="identity-fields">
    <VTextField
      :model-value="rule.id"
      :disabled="!isNew"
      density="compact"
      :maxlength="limits.maxIdLength"
      :label="getText({ key: 'admin.mechanics.id' })"
      :hint="getText({ key: 'admin.mechanics.idHint', params: { min: limits.minIdLength, max: limits.maxIdLength } })"
      persistent-hint
      :error-messages="idError ? [idError] : problemOf('id') ?? []"
      data-test="mechanic-id"
      @update:model-value="(value: string) => emit('update', { id: value })"
    />
    <VTextField
      :model-value="rule.nameEn"
      density="compact"
      :maxlength="limits.maxNameLength"
      :label="getText({ key: 'admin.mechanics.nameEn' })"
      :error-messages="problemOf('nameEn') ?? []"
      data-test="mechanic-name-en"
      @update:model-value="(value: string) => emit('update', { nameEn: value })"
    />
    <VTextField
      :model-value="rule.namePt"
      density="compact"
      :maxlength="limits.maxNameLength"
      :label="getText({ key: 'admin.mechanics.namePt' })"
      :error-messages="problemOf('namePt') ?? []"
      data-test="mechanic-name-pt"
      @update:model-value="(value: string) => emit('update', { namePt: value })"
    />
    <VTextarea
      :model-value="rule.description"
      rows="2"
      auto-grow
      density="compact"
      :maxlength="limits.maxDescriptionLength"
      :label="getText({ key: 'admin.mechanics.description' })"
      :error-messages="problemOf('description') ?? []"
      data-test="mechanic-description"
      @update:model-value="(value: string) => emit('update', { description: value })"
    />
  </div>
</template>

<style scoped>
.identity-fields {
  display: grid;
  gap: 12px;
}
</style>
