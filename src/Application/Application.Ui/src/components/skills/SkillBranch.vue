<script setup lang="ts">
import { computed } from "vue";
import SkillCard from "@/components/skills/SkillCard.vue";
import { skillBranchKey, skillNameKey, skillState, textOr, type Skill, type SkillBranch, type SkillSheet } from "@/game/skills";
import { getText } from "@/helpers";

/** One branch of the tree: its first skill, and the ones that need it. */
const props = defineProps<{
  branch: SkillBranch;
  /** Every skill of the tree, to name the one a skill needs. */
  skills: readonly Skill[];
  sheet: SkillSheet | null;
  busy?: boolean;
}>();

const emit = defineEmits<{ (event: "spend", id: string): void }>();

const text = (key: string) => getText({ key });
const title = computed(() => textOr(text, skillBranchKey(props.branch.id), props.branch.id));
const nameOf = (id: string | undefined) => (id ? textOr(text, skillNameKey(id), id) : undefined);
const cards = computed(() =>
  props.branch.skills.map((skill) => ({ skill, state: skillState(skill, props.sheet), requiresName: nameOf(props.skills.find((known) => known.id === skill.requires)?.id) }))
);
</script>

<template>
  <section class="branch" :aria-label="title" :data-test="`skill-branch-${branch.id}`">
    <h2 class="branch-title">{{ title }}</h2>
    <div class="cards">
      <SkillCard
        v-for="card in cards"
        :key="card.skill.id"
        :skill="card.skill"
        :state="card.state"
        :requires-name="card.requiresName"
        :signed-in="sheet !== null"
        :busy="busy"
        @spend="emit('spend', card.skill.id)"
      />
    </div>
  </section>
</template>

<style scoped>
.branch {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.branch-title {
  margin: 0;
  font-size: 1.1rem;
}
.cards {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(220px, 1fr));
  gap: 12px;
}
</style>
