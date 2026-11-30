<script setup lang="ts">
import { useRouter } from "vue-router";
import BadgeList from "@/components/badges/BadgeList.vue";
import { getText } from "@/helpers";

/** Every badge of the game, and which ones the signed-in player holds. */
const router = useRouter();
</script>

<template>
  <VRow no-gutters justify="center" class="pa-4">
    <VCol cols="12" md="10" lg="8">
      <VCard :title="getText({ key: 'badges.title' })">
        <VCardText>
          <!-- Not the subtitle of the card: that one is cut to a single line on a phone. -->
          <p class="text-body-2 mb-4" data-test="badges-intro">{{ getText({ key: "badges.subtitle" }) }}</p>
          <BadgeList @sign-in="router.push({ name: 'account' })" />
        </VCardText>
        <VCardActions>
          <VBtn @click="router.push({ name: 'players' })">{{ getText({ key: "players.all" }) }}</VBtn>
          <VBtn @click="router.push({ name: 'home' })">{{ getText({ key: "account.back" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VCol>
  </VRow>
</template>
