<script setup lang="ts">
import type { ChainBoxView, ChainPart } from "@/game/ruleChain";
import { getText } from "@/helpers";
import RuleChainBox from "./RuleChainBox.vue";

/**
 * The rule as a chain of small boxes, left to right with arrows: When → Only if → Then 1 … Then N → "+" (another effect, while the rule takes
 * one more) → Pace. A chain wider than its frame wraps onto more lines; a frame under 700px wide shows it as a column with down arrows. No
 * canvas, nothing to drag: a box asks for its settings to open.
 */
defineProps<{
  /** When, Only if and the Then boxes, in order. */
  steps: ChainBoxView[];
  pace: ChainBoxView;
  selected: ChainPart | null;
  canAdd: boolean;
  /** The check is running: the boxes dim their summaries until it answers (F30). */
  checking?: boolean;
}>();
const emit = defineEmits<{ (event: "open", part: ChainPart): void; (event: "add"): void }>();
</script>

<template>
  <div class="rule-chain-frame">
    <ol class="rule-chain" :aria-label="getText({ key: 'admin.mechanics.chain.label' })" data-test="rule-chain">
      <li v-for="(box, index) in steps" :key="box.part" class="chain-link">
        <VIcon v-if="index > 0" class="chain-arrow" icon="mdi-arrow-right" aria-hidden="true" />
        <RuleChainBox :caption="box.caption" :summary="box.summary" :problem="box.problem" :selected="selected === box.part" :checking="checking" :test-key="box.part" @open="emit('open', box.part)" />
      </li>
      <li class="chain-link">
        <VIcon class="chain-arrow" icon="mdi-arrow-right" aria-hidden="true" />
        <button
          type="button"
          class="chain-add"
          :disabled="!canAdd"
          :aria-label="getText({ key: 'admin.mechanics.chain.add' })"
          :title="getText({ key: 'admin.mechanics.chain.add' })"
          data-test="mechanic-add-effect"
          @click="emit('add')"
        >
          +
        </button>
      </li>
      <li class="chain-link">
        <VIcon class="chain-arrow" icon="mdi-arrow-right" aria-hidden="true" />
        <RuleChainBox
          :caption="pace.caption"
          :summary="pace.summary"
          :problem="pace.problem"
          :selected="selected === pace.part"
          :test-key="pace.part"
          variant="pace"
          @open="emit('open', pace.part)"
        />
      </li>
    </ol>
  </div>
</template>

<style scoped>
.rule-chain-frame {
  container-type: inline-size;
  margin-top: 12px;
}
.rule-chain {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  row-gap: 8px;
  margin: 0;
  padding: 0;
  list-style: none;
}
.chain-link {
  display: flex;
  align-items: center;
  min-width: 0;
}
.chain-arrow {
  margin: 0 4px;
  opacity: 0.6;
}
.chain-add {
  width: 44px;
  min-height: 44px;
  border: 2px solid var(--snake-line);
  border-radius: 0;
  background: var(--snake-surface-2);
  color: var(--snake-text);
  font-family: var(--snake-pixel-font);
  font-size: 0.9rem;
  cursor: pointer;
}
.chain-add:hover:not(:disabled),
.chain-add:focus-visible {
  border-color: var(--snake-green);
}
.chain-add:focus-visible {
  outline: 2px solid var(--snake-green);
  outline-offset: 2px;
}
.chain-add:disabled {
  cursor: not-allowed;
  opacity: 0.4;
}
@container (max-width: 699px) {
  .rule-chain {
    flex-direction: column;
    flex-wrap: nowrap;
  }
  .chain-link {
    flex-direction: column;
  }
  .chain-arrow {
    margin: 4px 0;
    transform: rotate(90deg);
  }
}
</style>
