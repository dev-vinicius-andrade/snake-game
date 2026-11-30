<script setup lang="ts">
import { computed, onMounted } from "vue";
import PlayerRecord from "@/components/players/PlayerRecord.vue";
import LevelBar from "@/components/progress/LevelBar.vue";
import { tokenRejected } from "@/composables/useAccount";
import { useProfile } from "@/composables/useProfile";
import { getText } from "@/helpers";

const profile = useProfile();

const stats = computed(() => profile.profile.value?.stats ?? {});

/** Signed out with no token at all (not one the manager refused): there is nothing to show, and the page decides where the player goes. */
const emit = defineEmits<{ (event: "no-account"): void; (event: "sign-in"): void }>();
const signedOut = computed(() => profile.status.value === "signedOut");

onMounted(async () => {
  await profile.load();
  if (signedOut.value && !tokenRejected.value) emit("no-account");
});
</script>

<template>
  <div data-test="profile-stats">
    <div v-if="profile.profile.value?.account.display" class="text-caption mb-2" data-test="profile-display">{{ profile.profile.value.account.display }}</div>
  <div v-if="profile.status.value === 'loading' || profile.status.value === 'idle'" role="status">
    {{ getText({ key: "profile.loading" }) }}
  </div>

  <template v-else-if="signedOut">
    <VAlert type="warning" variant="tonal" role="alert" data-test="profile-signed-out">
      {{ getText({ key: "profile.sessionEnded" }) }}
    </VAlert>
    <VBtn class="mt-4" color="primary" @click="emit('sign-in')">{{ getText({ key: "account.title" }) }}</VBtn>
  </template>

  <template v-else-if="profile.status.value === 'error'">
    <VAlert type="error" variant="tonal" role="alert" data-test="profile-error">{{ getText({ key: "profile.error" }) }}</VAlert>
    <VBtn class="mt-4" @click="profile.load()">{{ getText({ key: "profile.retry" }) }}</VBtn>
  </template>

  <template v-else>
    <LevelBar v-if="profile.profile.value?.progress" :standing="profile.profile.value.progress" class="mb-4" />
    <PlayerRecord :stats="stats" :achievements="profile.profile.value?.achievements ?? []" :definitions="profile.definitions.value" />
  </template>
  </div>
</template>
