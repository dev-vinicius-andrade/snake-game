<script setup lang="ts">
import { computed, onMounted } from "vue";
import { RouterLink } from "vue-router";
import TopBar from "@/components/brand/TopBar.vue";
import EyeSetup from "@/components/game/EyeSetup.vue";
import SoundAndHudChoice from "@/components/controls/SoundAndHudChoice.vue";
import SteeringChoice from "@/components/controls/SteeringChoice.vue";
import { hasAccountToken, useAccount } from "@/composables/useAccount";
import { useControlPreferences } from "@/composables/useControlPreferences";
import { getText } from "@/helpers";
import { wayOf } from "@/input/steeringWays";

/**
 * How the player prefers to play (docs/ACCOUNTS.md, "Control preferences"): chosen here, before a game, and applied when a game starts. Kept on the device,
 * and on the account for a signed-in player. A thin view: the rules are in `input/controlPreferences` and `composables/useControlPreferences`.
 */
const accounts = useAccount();
const store = useControlPreferences();
const preferences = store.preferences;

onMounted(() => void store.sync());

const usesCamera = computed(() => wayOf(preferences.value.steering).usesCamera);
const placeKey = computed(() => {
  if (!hasAccountToken.value) return "controls.place.guest";
  return store.place.value === "account" ? "controls.place.account" : "controls.place.device";
});

function signOut() {
  void accounts.logout();
}
</script>

<template>
  <main class="controls">
    <TopBar @sign-out="signOut" />
    <header class="head">
      <RouterLink class="back" :to="{ name: 'home' }">{{ getText({ key: "controls.back" }) }}</RouterLink>
      <h1 class="title">{{ getText({ key: "controls.title" }) }}</h1>
      <p class="hint">{{ getText({ key: "controls.hint" }) }}</p>
      <p class="place" role="status" data-test="controls-place">
        {{ getText({ key: placeKey }) }}
        <RouterLink v-if="!hasAccountToken" :to="{ name: 'account' }">{{ getText({ key: "account.link" }) }}</RouterLink>
      </p>
    </header>

    <SteeringChoice :model-value="preferences.steering" @update:model-value="store.setSteering" />

    <section class="face" data-test="face-section" aria-labelledby="face-title">
      <h2 id="face-title" class="section-title">{{ getText({ key: "controls.face.title" }) }}</h2>
      <p class="hint">{{ getText({ key: usesCamera ? "controls.face.hintOn" : "controls.face.hint" }) }}</p>
      <ul class="notes">
        <li>{{ getText({ key: "controls.face.privacy" }) }}</li>
        <li>{{ getText({ key: "controls.face.device" }) }}</li>
        <li>{{ getText({ key: "controls.face.abilities" }) }}</li>
        <li>{{ getText({ key: "controls.face.fallback" }) }}</li>
      </ul>
      <div class="setup"><EyeSetup /></div>
    </section>

    <SoundAndHudChoice
      :sound="preferences.sound"
      :hud="preferences.hud"
      @sound="(sound) => store.update({ sound })"
      @hud="(hud) => store.update({ hud })"
    />

    <p class="hint">{{ getText({ key: "controls.language" }) }}</p>
  </main>
</template>

<style scoped>
.controls {
  display: flex;
  flex-direction: column;
  gap: 20px;
  width: 100%;
  max-width: 720px;
  margin: 0 auto;
  padding: max(48px, env(safe-area-inset-top)) 16px max(24px, env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.head,
.face {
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
.section-title {
  margin: 0;
  font-family: var(--snake-pixel-font);
  font-size: 0.9rem;
}
.hint,
.place {
  margin: 0;
  color: var(--snake-muted);
  font-size: 0.95rem;
}
.notes {
  margin: 0;
  padding-left: 20px;
  color: var(--snake-muted);
  font-size: 0.9rem;
}
.setup {
  display: flex;
  flex-direction: column;
  align-items: stretch;
  gap: 8px;
}
</style>
