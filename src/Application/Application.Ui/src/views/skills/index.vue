<script setup lang="ts">
import { computed, onMounted, ref } from "vue";
import { RouterLink } from "vue-router";
import TopBar from "@/components/brand/TopBar.vue";
import SkillBranch from "@/components/skills/SkillBranch.vue";
import SkillPoints from "@/components/skills/SkillPoints.vue";
import { useAccount } from "@/composables/useAccount";
import { useSkills } from "@/composables/useSkills";
import { skillBranches } from "@/game/skills";
import { getText } from "@/helpers";

/** The skill tree (docs/PROGRESSION.md): anyone may look; spending the points a level gives takes an account. */
const accounts = useAccount();
const skills = useSkills();

const loaded = ref(false);
const busy = ref(false);
const refusal = ref<string | null>(null);

const branches = computed(() => skillBranches(skills.tree.value.skills));
const refusalText = computed(() => {
  if (refusal.value === null) return "";
  const key = `skills.errors.${refusal.value}`;
  const text = getText({ key });
  return text === key ? getText({ key: "skills.errors.failed" }) : text;
});

onMounted(async () => {
  await skills.load();
  loaded.value = true;
});

/** One change at a time: the answer to each is the whole sheet. */
async function act(change: () => Promise<string | null>) {
  if (busy.value) return;
  busy.value = true;
  refusal.value = await change();
  busy.value = false;
}

const spend = (id: string) => act(() => skills.spend(id));
const reset = () => act(() => skills.reset());

function signOut() {
  void accounts.logout();
  void skills.load();
}
</script>

<template>
  <main class="skills">
    <TopBar @sign-out="signOut" />
    <header class="head">
      <RouterLink class="back" :to="{ name: 'home' }">{{ getText({ key: "skills.back" }) }}</RouterLink>
      <h1 class="title">{{ getText({ key: "skills.title" }) }}</h1>
      <p class="hint">{{ getText({ key: "skills.hint" }) }}</p>
      <VAlert type="info" variant="tonal" density="compact" data-test="skills-where">{{ getText({ key: "skills.where" }) }}</VAlert>
      <p v-if="loaded && skills.status.value === 'signedOut'" class="hint" data-test="skills-signed-out">
        {{ getText({ key: "skills.signedOut" }) }}
        <RouterLink :to="{ name: 'account' }">{{ getText({ key: "account.link" }) }}</RouterLink>
      </p>
    </header>

    <SkillPoints v-if="skills.sheet.value" :sheet="skills.sheet.value" :busy="busy" @reset="reset" />
    <VAlert v-if="skills.status.value === 'error'" type="warning" variant="tonal" role="alert">{{ getText({ key: "skills.loadError" }) }}</VAlert>
    <VAlert v-if="refusal !== null" type="warning" variant="tonal" role="alert" closable data-test="skills-refusal" @click:close="refusal = null">
      {{ refusalText }}
    </VAlert>
    <p v-if="loaded && branches.length === 0 && skills.status.value !== 'error'" class="hint" data-test="skills-empty">
      {{ getText({ key: "skills.empty" }) }}
    </p>

    <SkillBranch
      v-for="branch in branches"
      :key="branch.id"
      :branch="branch"
      :skills="skills.tree.value.skills"
      :sheet="skills.sheet.value"
      :busy="busy"
      @spend="spend"
    />
  </main>
</template>

<style scoped>
.skills {
  display: flex;
  flex-direction: column;
  gap: 20px;
  width: 100%;
  max-width: 960px;
  margin: 0 auto;
  padding: max(48px, env(safe-area-inset-top)) 16px max(24px, env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.head {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.back {
  color: var(--snake-muted);
  font-size: 0.95rem;
}
.title {
  margin: 0;
  font-family: var(--snake-pixel-font);
  font-size: 1.1rem;
  line-height: 1.5;
}
.hint {
  margin: 0;
  color: var(--snake-muted);
  font-size: 0.95rem;
}
</style>
