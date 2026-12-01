<script setup lang="ts">
import { computed } from "vue";
import { skillAmount, skillNameKey, textOr, type Skill, type SkillState } from "@/game/skills";
import { getText } from "@/helpers";

/** One skill of the tree: its rank of its cap, what it gives now and what the next rank gives, and a way to put a point in it. */
const props = defineProps<{
  skill: Skill;
  state: SkillState;
  /** The skill it needs first, by name, for one that needs another. */
  requiresName?: string;
  /** Whether a point can be spent at all (signed in); without it the card only tells. */
  signedIn: boolean;
  busy?: boolean;
}>();

const emit = defineEmits<{ (event: "spend"): void }>();

const text = (key: string) => getText({ key });
const name = computed(() => textOr(text, skillNameKey(props.skill.id), props.skill.id));
const gives = (rank: number) => {
  const { key, amount } = skillAmount(props.skill, rank);
  return getText({ key, params: { amount } });
};
const now = computed(() => (props.state.rank > 0 ? gives(props.state.rank) : null));
const next = computed(() => (props.state.maxed ? null : gives(props.state.rank + 1)));
const pips = computed(() => Array.from({ length: props.skill.maxRanks }, (_, index) => index < props.state.rank));
</script>

<template>
  <article class="skill pixel-card" :class="{ locked: state.locked, maxed: state.maxed }" :data-test="`skill-${skill.id}`">
    <header class="skill-head">
      <h3 class="skill-name">{{ name }}</h3>
      <span class="skill-rank" data-test="skill-rank">
        {{ getText({ key: "skills.rank", params: { rank: state.rank, max: skill.maxRanks } }) }}
      </span>
    </header>
    <div class="pips" aria-hidden="true">
      <span v-for="(filled, index) in pips" :key="index" class="pip" :class="{ filled }" />
    </div>
    <p v-if="now" class="line" data-test="skill-now">{{ getText({ key: "skills.now" }) }} {{ now }}</p>
    <p v-if="next" class="line muted" data-test="skill-next">
      {{ getText({ key: state.rank === 0 ? "skills.first" : "skills.next" }) }} {{ next }}
    </p>
    <p v-else class="line muted" data-test="skill-maxed">{{ getText({ key: "skills.maxed" }) }}</p>
    <p v-if="state.locked && requiresName" class="line muted" data-test="skill-locked">
      {{ getText({ key: "skills.needs", params: { rank: skill.requiresRank ?? 0, name: requiresName } }) }}
    </p>
    <VBtn
      v-if="signedIn && !state.maxed"
      size="small"
      color="primary"
      :disabled="!state.canSpend || busy"
      :data-test="`skill-spend-${skill.id}`"
      @click="emit('spend')"
    >
      {{ getText({ key: "skills.spend" }) }}
    </VBtn>
  </article>
</template>

<style scoped>
.skill {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: 12px;
}
.skill.locked {
  opacity: 0.7;
}
.skill.maxed {
  border-color: var(--snake-green);
}
.skill-head {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
  gap: 8px;
}
.skill-name {
  margin: 0;
  font-size: 1rem;
}
.skill-rank {
  color: var(--snake-muted);
  font-size: 0.85rem;
  white-space: nowrap;
}
.pips {
  display: flex;
  gap: 4px;
}
.pip {
  width: 14px;
  height: 8px;
  background: var(--snake-line);
}
.pip.filled {
  background: var(--snake-green);
}
.line {
  margin: 0;
  font-size: 0.9rem;
}
.muted {
  color: var(--snake-muted);
}
.skill .v-btn {
  align-self: flex-start;
  margin-top: 4px;
}
</style>
