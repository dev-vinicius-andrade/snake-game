<script setup lang="ts">
import { openProfile } from "@/composables/useProfileModal";
import { computed, onMounted } from "vue";
import { useRouter } from "vue-router";
import LanguageSwitcher from "@/components/brand/LanguageSwitcher.vue";
import SiteFooter from "@/components/brand/SiteFooter.vue";
import SnakeLogo from "@/components/brand/SnakeLogo.vue";
import OpenRooms from "@/components/lobby/OpenRooms.vue";
import TopScores from "@/components/lobby/TopScores.vue";
import WaitingLifeCard from "@/components/lobby/WaitingLifeCard.vue";
import { useWaitingLife } from "@/composables/useWaitingLife";
import RoomActions from "@/components/rooms/RoomActions.vue";
import CoinBalance from "@/components/shop/CoinBalance.vue";
import { tokenRejected, useAccount } from "@/composables/useAccount";
import { useControlPreferences } from "@/composables/useControlPreferences";
import { useWallet } from "@/composables/useWallet";
import { guestNicknameErrorKey, isGuestNicknameAllowed } from "@/game/accountName";
import { getText } from "@/helpers";
import { usePlayerStore } from "@/store/usePlayerStore";

const router = useRouter();
const playerStore = usePlayerStore();

const accounts = useAccount();
/** Signed in: the account name replaces the nickname, and the manager sets it on join. */
const signedIn = computed(() => accounts.status.value === "signedIn" && accounts.account.value !== null);
onMounted(() => void accounts.loadMe());

/** How the player prefers to play follows the account: meet it when the page opens (docs/ACCOUNTS.md). Nothing is shown of it here. */
onMounted(() => void useControlPreferences().sync());

/** The coins of the player next to the way to the shop (docs/COSMETICS.md). Nothing is shown of them until they are read. */
const wallet = useWallet();
const coins = computed(() => (signedIn.value ? (wallet.wallet.value?.coins ?? null) : null));
onMounted(() => void wallet.load());

const nickname = computed({
  get: () => playerStore.data?.nickname ?? "",
  set: (value) => playerStore.setNickname(value),
});
const nicknameAllowed = computed(() => isGuestNicknameAllowed(nickname.value));
const nicknameError = computed(() => {
  const key = guestNicknameErrorKey(nickname.value);
  return key ? getText({ key }) : "";
});
const isPlayerNameValid = computed(() => signedIn.value || (nickname.value.trim().length > 0 && nicknameAllowed.value));

/** A snake kept for this player (a step away, a lost link): Continue picks it up, Start fresh ends it (docs/GAME_DESIGN.md, 5d). */
const waitingLife = useWaitingLife();
onMounted(() => void waitingLife.load());

function continueLife() {
  if (!isPlayerNameValid.value) return;
  const room = waitingLife.waiting.value?.room;
  return router.push({ name: "/game/snake/2d", query: room ? { room } : {} });
}

function playNow() {
  if (!isPlayerNameValid.value) return;
  return router.push({ name: "/game/snake/2d" });
}
</script>

<template>
  <main class="home">
    <SnakeLogo />
    <p class="tagline">{{ getText({ key: "home.tagline" }) }}</p>

    <section class="card pixel-card" aria-label="Play">
      <WaitingLifeCard
        v-if="waitingLife.waiting.value"
        :life="waitingLife.waiting.value"
        @continue="continueLife"
        @start-fresh="waitingLife.startFresh"
      />
      <div v-if="signedIn" class="signed-in" data-test="signed-in">
        <div class="text-caption">{{ getText({ key: "profile.playingAs" }) }}</div>
        <div class="text-h6" data-test="account-display">{{ accounts.account.value?.displayName }}</div>
        <div class="signed-in-actions">
          <button type="button" class="link-button" data-test="profile-link" @click="openProfile()">{{ getText({ key: "profile.link" }) }}</button>
          <button type="button" class="link-button" data-test="sign-out" @click="accounts.logout()">
            {{ getText({ key: "account.signOut" }) }}
          </button>
        </div>
      </div>
      <template v-else>
        <VAlert v-if="tokenRejected" type="warning" variant="tonal" role="alert" data-test="session-ended">
          {{ getText({ key: "profile.sessionEnded" }) }}
        </VAlert>
        <VTextField
          v-model="nickname"
          :label="getText({ key: 'variations.nickname.Text' })"
          :error-messages="nicknameError"
          maxlength="20"
          autocomplete="nickname"
          clearable
          autofocus
          @keyup.enter="playNow"
        />
      </template>
      <VBtn block size="large" :disabled="!isPlayerNameValid" @click="playNow">
        {{ getText({ key: "buttons.joinRandomRoom" }) }}
      </VBtn>
      <RoomActions :disabled="!isPlayerNameValid" />
    </section>

    <!-- What there is besides playing, as buttons one cannot miss: the account, the shop, the skills, the badges, the players. -->
    <nav class="home-nav" :aria-label="getText({ key: 'home.nav.label' })" data-test="home-nav">
      <button v-if="signedIn" type="button" class="home-tile pixel-card" data-test="home-profile" @click="openProfile()">
        <VIcon size="28" aria-hidden="true">mdi-account-circle</VIcon>
        <span class="home-tile-title">{{ getText({ key: "profile.link" }) }}</span>
        <span class="home-tile-hint">{{ getText({ key: "home.nav.profileHint" }) }}</span>
      </button>
      <RouterLink v-else class="home-tile pixel-card is-call" :to="{ name: 'account' }" data-test="account-link">
        <VIcon size="28" aria-hidden="true">mdi-account-plus</VIcon>
        <span class="home-tile-title">{{ getText({ key: "account.link" }) }}</span>
        <span class="home-tile-hint">{{ getText({ key: "home.nav.accountHint" }) }}</span>
      </RouterLink>

      <RouterLink class="home-tile pixel-card" :to="{ name: 'shop' }" data-test="shop-link">
        <VIcon size="28" aria-hidden="true">mdi-storefront</VIcon>
        <span class="home-tile-title">{{ getText({ key: "shop.link" }) }}</span>
        <span v-if="coins !== null" class="home-tile-hint"><CoinBalance :coins="coins" /></span>
        <span v-else class="home-tile-hint">{{ getText({ key: "home.nav.shopHint" }) }}</span>
      </RouterLink>

      <RouterLink class="home-tile pixel-card" :to="{ name: 'skills' }" data-test="skills-link">
        <VIcon size="28" aria-hidden="true">mdi-file-tree</VIcon>
        <span class="home-tile-title">{{ getText({ key: "skills.link" }) }}</span>
        <span class="home-tile-hint">{{ getText({ key: "home.nav.skillsHint" }) }}</span>
      </RouterLink>

      <RouterLink class="home-tile pixel-card" :to="{ name: 'badges' }" data-test="badges-link">
        <VIcon size="28" aria-hidden="true">mdi-medal</VIcon>
        <span class="home-tile-title">{{ getText({ key: "badges.title" }) }}</span>
        <span class="home-tile-hint">{{ getText({ key: "home.nav.badgesHint" }) }}</span>
      </RouterLink>

      <RouterLink class="home-tile pixel-card" :to="{ name: 'players' }" data-test="players-link">
        <VIcon size="28" aria-hidden="true">mdi-podium</VIcon>
        <span class="home-tile-title">{{ getText({ key: "home.nav.players" }) }}</span>
        <span class="home-tile-hint">{{ getText({ key: "home.nav.playersHint" }) }}</span>
      </RouterLink>

      <RouterLink class="home-tile pixel-card" :to="{ name: 'controls' }" data-test="controls-link">
        <VIcon size="28" aria-hidden="true">mdi-gamepad-variant</VIcon>
        <span class="home-tile-title">{{ getText({ key: "controls.link" }) }}</span>
        <span class="home-tile-hint">{{ getText({ key: "home.nav.controlsHint" }) }}</span>
      </RouterLink>
    </nav>

    <OpenRooms />
    <TopScores />

    <LanguageSwitcher />
    <EyeSetup />
    <SiteFooter />
  </main>
</template>

<style scoped>
.home {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 20px;
  min-height: 100vh;
  min-height: 100dvh;
  padding: max(24px, env(safe-area-inset-top)) 16px max(24px, env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.home-nav {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 10px;
  width: 100%;
  max-width: 440px;
}
.home-tile {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 4px;
  padding: 12px 6px;
  color: var(--snake-text);
  font: inherit;
  text-align: center;
  text-decoration: none;
  cursor: pointer;
}
.home-tile:hover,
.home-tile:focus-visible {
  border-color: var(--snake-green);
}
/* A guest is asked to make an account: it is what the coins, the badges and the levels need. */
.home-tile.is-call {
  border-color: var(--snake-amber);
}
.home-tile-title {
  font-weight: 600;
  font-size: 0.9rem;
}
.home-tile-hint {
  display: inline-flex;
  align-items: center;
  min-height: 1.3em;
  color: var(--snake-muted);
  font-size: 0.72rem;
  line-height: 1.3;
}
@media (max-width: 420px) {
  .home-nav {
    grid-template-columns: repeat(2, 1fr);
  }
}
.signed-in {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.signed-in-actions {
  display: flex;
  gap: 16px;
  font-size: 0.95rem;
}
.link-button {
  padding: 0;
  color: var(--snake-muted);
  text-decoration: underline;
  background: none;
  border: 0;
  cursor: pointer;
}
.tagline {
  margin: -4px 0 0;
  color: var(--snake-muted);
  font-size: 0.95rem;
  text-align: center;
}
.card {
  display: flex;
  flex-direction: column;
  gap: 16px;
  width: 100%;
  max-width: 440px;
  padding: 20px;
  box-sizing: border-box;
}
</style>
