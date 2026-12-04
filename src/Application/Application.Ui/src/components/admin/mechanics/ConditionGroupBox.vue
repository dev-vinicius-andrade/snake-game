<script setup lang="ts">
import { computed } from "vue";
import { canAddGroup, isGroup, pathKey, type ConditionEdit, type ConditionField, type ConditionGroup } from "@/game/conditionBuilder";
import { getText } from "@/helpers";
import ConditionRowEditor from "./ConditionRowEditor.vue";

/**
 * A box of the condition: "All of these" or "Any of these", its rows and the boxes inside it (at most three deep), with the buttons to add a
 * condition or a group. The top box is the "Only if" of the rule; an empty top box means the rule always fires. Every change is asked of the
 * form as an edit by path.
 */
const props = defineProps<{
  group: ConditionGroup;
  path: number[];
  fields: ConditionField[];
  /** Path keys of the rows reading a name the trigger does not offer. */
  unknown: Set<string>;
  /** The check's problems about a row, by its path key. */
  rowProblems: Record<string, string[]>;
}>();
const emit = defineEmits<{ (event: "edit", edit: ConditionEdit): void }>();

const top = computed(() => props.path.length === 0);
const key = computed(() => pathKey(props.path) || "top");
const modeItems = computed(() => [
  { value: "all", title: getText({ key: "admin.mechanics.builder.all" }) },
  { value: "any", title: getText({ key: "admin.mechanics.builder.any" }) },
]);
const childPath = (index: number) => [...props.path, index];
</script>

<template>
  <div class="condition-box" :class="{ 'condition-box--nested': !top }" :data-test="`condition-group-${key}`" :data-mode="group.mode">
    <div class="condition-head">
      <h3 v-if="top">{{ getText({ key: "admin.mechanics.builder.onlyIf" }) }}</h3>
      <VSelect
        :model-value="group.mode"
        :items="modeItems"
        item-title="title"
        item-value="value"
        density="compact"
        hide-details
        class="condition-mode"
        :label="getText({ key: 'admin.mechanics.builder.match' })"
        :data-test="`condition-mode-${key}`"
        @update:model-value="(mode: 'all' | 'any') => emit('edit', { kind: 'mode', path, mode })"
      />
      <VSpacer />
      <VBtn
        v-if="!top"
        size="x-small"
        variant="text"
        color="error"
        :data-test="`condition-remove-group-${key}`"
        @click="emit('edit', { kind: 'remove', path })"
      >
        {{ getText({ key: "admin.mechanics.builder.removeGroup" }) }}
      </VBtn>
    </div>

    <p v-if="top && group.items.length === 0" class="form-help" data-test="condition-always">{{ getText({ key: "admin.mechanics.builder.always" }) }}</p>

    <div v-if="group.items.length > 0" class="condition-items">
      <template v-for="(item, index) in group.items" :key="index">
        <ConditionGroupBox
          v-if="isGroup(item)"
          :group="item"
          :path="childPath(index)"
          :fields="fields"
          :unknown="unknown"
          :row-problems="rowProblems"
          @edit="(edit: ConditionEdit) => emit('edit', edit)"
        />
        <ConditionRowEditor
          v-else
          :row="item"
          :fields="fields"
          :unknown="unknown.has(pathKey(childPath(index)))"
          :problems="rowProblems[pathKey(childPath(index))]"
          :test-key="pathKey(childPath(index))"
          @update="(row) => emit('edit', { kind: 'row', path: childPath(index), row })"
          @remove="emit('edit', { kind: 'remove', path: childPath(index) })"
        />
      </template>
    </div>

    <div class="condition-actions">
      <VBtn size="small" variant="tonal" prepend-icon="mdi-plus" :data-test="`condition-add-row-${key}`" @click="emit('edit', { kind: 'addRow', path })">
        {{ getText({ key: "admin.mechanics.builder.addCondition" }) }}
      </VBtn>
      <VBtn
        v-if="canAddGroup(path)"
        size="small"
        variant="tonal"
        prepend-icon="mdi-plus"
        :data-test="`condition-add-group-${key}`"
        @click="emit('edit', { kind: 'addGroup', path })"
      >
        {{ getText({ key: "admin.mechanics.builder.addGroup" }) }}
      </VBtn>
    </div>
  </div>
</template>

<style scoped>
.condition-box {
  padding: 8px 12px 12px;
  border: 1px solid var(--snake-line, currentColor);
}
.condition-box--nested {
  background: var(--snake-surface-2, transparent);
}
.condition-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
.condition-head h3 {
  margin: 0;
  font-size: 1rem;
}
.condition-mode {
  flex: 0 1 200px;
}
.condition-items {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin-top: 8px;
}
.condition-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-top: 8px;
}
.form-help {
  margin: 4px 0;
  font-size: 12px;
  opacity: 0.7;
}
</style>
