<script setup lang="ts">
import { computed } from "vue";
import { planValue, type TransferPlan } from "@/game/rulesTransfer";
import { getText } from "@/helpers";

/** What a preset apply or an import would do: each setting that changes, from and to; the keys left out; what the server refuses. */
const props = defineProps<{ plan: TransferPlan; labelOf: (key: string) => string }>();

const changesText = computed(() =>
  props.plan.changes.length === 1
    ? getText({ key: "admin.rules.transfer.changesOne" })
    : getText({ key: "admin.rules.transfer.changes", params: { count: props.plan.changes.length } })
);
</script>

<template>
  <div class="rules-plan" data-test="rules-plan">
    <VAlert v-if="plan.errors.length > 0" type="error" variant="tonal" density="compact" class="mb-3" data-test="rules-plan-errors">
      {{ getText({ key: "admin.rules.transfer.planErrors" }) }}
      <ul class="rules-plan-list">
        <li v-for="entry in plan.errors" :key="entry.key">{{ entry.key ? `${labelOf(entry.key)}: ${entry.message}` : entry.message }}</li>
      </ul>
    </VAlert>

    <p v-if="plan.changes.length === 0" class="text-medium-emphasis" data-test="rules-plan-none">{{ getText({ key: "admin.rules.transfer.noChanges" }) }}</p>
    <template v-else>
      <p class="mb-1">{{ changesText }}</p>
      <VTable density="compact" class="rules-plan-table" data-test="rules-plan-changes">
        <tbody>
          <tr v-for="change in plan.changes" :key="change.key">
            <td>{{ labelOf(change.key) }}</td>
            <td class="text-medium-emphasis">{{ planValue(change.from) }}</td>
            <td aria-hidden="true">→</td>
            <td>{{ planValue(change.to) }}</td>
          </tr>
        </tbody>
      </VTable>
    </template>

    <VAlert v-if="plan.skipped.length > 0" type="warning" variant="tonal" density="compact" class="mt-3" data-test="rules-plan-skipped">
      {{ getText({ key: "admin.rules.transfer.skipped", params: { keys: plan.skipped.join(", ") } }) }}
    </VAlert>
  </div>
</template>

<style scoped>
.rules-plan-table {
  max-height: 320px;
  overflow-y: auto;
}

.rules-plan-list {
  margin: 4px 0 0 16px;
}
</style>
