<script setup lang="ts">
import { useIntervalFn } from "@vueuse/core";
import { computed, onMounted, ref, watch } from "vue";
import AdminKeyPrompt from "@/components/admin/AdminKeyPrompt.vue";
import AdminRoomsTable from "@/components/admin/AdminRoomsTable.vue";
import GameplayEditor from "@/components/admin/GameplayEditor.vue";
import RoomConfigDialog from "@/components/admin/RoomConfigDialog.vue";
import RulesEditor from "@/components/admin/rules/RulesEditor.vue";
import ForbiddenPage from "@/components/ForbiddenPage.vue";
import TopBar from "@/components/brand/TopBar.vue";
import { adminAccess } from "@/composables/adminAccess";
import type { AccountHttp } from "@/composables/useAccount";
import { useAccount } from "@/composables/useAccount";
import AchievementsEditor from "@/components/admin/AchievementsEditor.vue";
import CosmeticsEditor from "@/components/admin/CosmeticsEditor.vue";
import CustomEventsEditor from "@/components/admin/events/CustomEventsEditor.vue";
import MechanicsEditor from "@/components/admin/mechanics/MechanicsEditor.vue";
import McpTab from "@/components/admin/mcp/McpTab.vue";
import type { CosmeticsHttp } from "@/composables/useAdminCosmetics";
import { useAdminCosmetics } from "@/composables/useAdminCosmetics";
import type { CustomEventsHttp } from "@/composables/useAdminCustomEvents";
import { useAdminCustomEvents } from "@/composables/useAdminCustomEvents";
import type { RuleMechanicsHttp } from "@/composables/useRuleMechanics";
import { useRuleMechanics } from "@/composables/useRuleMechanics";
import type { McpHttp } from "@/composables/useAdminMcp";
import { useAdminMcp } from "@/composables/useAdminMcp";
import type { AchievementsHttp } from "@/composables/useAdminAchievements";
import { useAdminAchievements } from "@/composables/useAdminAchievements";
import type { GameplayHttp } from "@/composables/useAdminGameplay";
import { useAdminGameplay } from "@/composables/useAdminGameplay";
import type { AdminHttp } from "@/composables/useAdminRooms";
import { useAdminRooms, type AdminRoom } from "@/composables/useAdminRooms";
import { getText } from "@/helpers";

const REFRESH_MS = 5000;
const props = defineProps<{
 accountHttp?: AccountHttp;
 adminHttp?: AdminHttp;
 gameplayHttp?: GameplayHttp;
 achievementsHttp?: AchievementsHttp;
 cosmeticsHttp?: CosmeticsHttp;
 customEventsHttp?: CustomEventsHttp;
 mechanicsHttp?: RuleMechanicsHttp;
 mcpHttp?: McpHttp;
}>();
const admin = useAdminRooms(props.adminHttp ? { http: props.adminHttp } : {});
const accounts = useAccount(props.accountHttp ? { http: props.accountHttp } : {});
/** One gameplay editor for the Gameplay tab and for the configuration of a room, which lists what the Gameplay tab made. */
const gameplay = useAdminGameplay(props.gameplayHttp ? { http: props.gameplayHttp } : {});
const achievements = useAdminAchievements(props.achievementsHttp ? { http: props.achievementsHttp } : {});
const cosmetics = useAdminCosmetics(props.cosmeticsHttp ? { http: props.cosmeticsHttp } : {});
const customEvents = useAdminCustomEvents(props.customEventsHttp ? { http: props.customEventsHttp } : {});
/** One rule mechanics editor for the Mechanics tab and for the trial switches of a room. */
const mechanics = useRuleMechanics(props.mechanicsHttp ? { http: props.mechanicsHttp } : {});
const mcp = useAdminMcp(props.mcpHttp ? { http: props.mcpHttp } : {});
const configOf = ref<AdminRoom | null>(null);
const keyInput = ref("");
const tab = ref<"rooms" | "gameplay" | "rules" | "achievements" | "cosmetics" | "events" | "mechanics" | "mcp">("rooms");

/** A custom event changed: the configuration of a room lists the Trial and Live ones, so the gameplay is read again unless it has edits. */
async function customEventsChanged() {
  if (gameplay.draft.value && !gameplay.dirty.value) await gameplay.load();
}
const confirming = ref<AdminRoom | null>(null);

/** The admin tools have answered once since the page was last signed out of: a later "loading" is a refresh, not a key being tried. */
const entered = ref(false);
watch(
  () => admin.status.value,
  (status) => {
    if (status === "ready") entered.value = true;
  },
  { immediate: true }
);
/**
 * A refresh (status "loading") must not put the sign-in form back: the page would lose what is being edited. A key being tried is not a
 * refresh: the forbidden page stays, so a refused key is said under its field.
 */
const signedIn = computed(
  () =>
    admin.status.value === "ready" ||
    (admin.status.value === "loading" && entered.value) ||
    (admin.status.value === "error" && admin.rooms.value.length > 0)
);
const errorText = computed(() => (admin.error.value ? getText({ key: `admin.${admin.error.value}` }) : ""));

async function signIn() {
  await admin.signIn(keyInput.value);
  keyInput.value = "";
}

const keyPrompt = ref<InstanceType<typeof AdminKeyPrompt> | null>(null);
const keyBusy = ref(false);

/** The signed in account has the owner role (docs/ROLES.md): it does everything here, and the site admin key is never asked for. */
const ownerAccount = computed(() => accounts.account.value?.roles.includes("owner") === true);
/** In with the site admin key while signed in with an account that is not an owner yet: the page offers to make it one, once. */
const canBecomeOwner = computed(() => admin.withKey.value && !!accounts.account.value && !ownerAccount.value);
const madeOwner = ref(false);

/** Gives the owner role to the account the player is signed in with, then goes on as that account: the key is no longer needed. */
async function becomeOwner() {
  const account = accounts.account.value;
  if (!account) return;
  keyBusy.value = true;
  const given = await admin.makeOwner(account.username, account.tag);
  if (given) {
    await accounts.loadMe();
    await admin.signInWithAccount();
    madeOwner.value = true;
    void customEvents.load();
  }
  keyBusy.value = false;
}

/** An admin in with an account goes on with the site admin key: what only the owner does (MCP keys, Live events) is then read again. */
async function useKey(adminKey: string) {
  keyBusy.value = true;
  const taken = await admin.useKey(adminKey);
  keyBusy.value = false;
  if (!taken) return;
  keyPrompt.value?.close();
  void customEvents.load();
}

defineExpose({ openConfig });

async function openConfig(entry: AdminRoom) {
  if (!gameplay.draft.value) await gameplay.load();
  configOf.value = entry;
}

/** Leaves the admin page: the admin tools close, and so does the account the player was signed in with. */
async function leave() {
  entered.value = false;
  admin.signOut();
  await accounts.logout();
}

async function confirmDelete() {
  const target = confirming.value;
  confirming.value = null;
  if (target) await admin.remove(target.id);
}

// The room list refreshes on its own (the Events tab picks a room from it); the gameplay editor must be left alone while it is being edited.
useIntervalFn(() => {
  if (tab.value === "rooms" || tab.value === "events") void admin.refresh();
}, REFRESH_MS);

/** Signed in with an account that has the admin role: no key is needed. A key that was used in this tab is tried first. */
const accountSignedIn = computed(() => accounts.status.value === "signedIn");

/** Until the page has found out who is there, it shows nothing about access: an admin must not see the forbidden page for a moment. */
const checking = ref(true);
const access = computed(() => adminAccess({ checking: checking.value, signedInToAdmin: signedIn.value }));

onMounted(async () => {
  try {
    if (admin.hasKey()) {
      await admin.refresh();
      // Who is signed in is still asked: the page offers the owner role to that account, and an owner needs no key.
      return void (await accounts.loadMe().catch(() => undefined));
    }
    await accounts.loadMe();
    if (accounts.account.value?.roles.includes("admin")) await admin.signInWithAccount();
  } finally {
    checking.value = false;
  }
});
</script>

<template>
  <VContainer class="pt-12">
    <TopBar :sign-out="signedIn" @sign-out="leave" />
    <VRow justify="center">
      <VCol cols="12" md="10">
        <VCard :title="getText({ key: 'admin.title' })">
          <VCardText v-if="!signedIn">
            <div v-if="access === 'checking'" role="status" data-test="admin-checking">{{ getText({ key: "admin.checking" }) }}</div>
            <ForbiddenPage v-else :signed-in="accountSignedIn">
              <template #key>
                <VTextField
                  v-model="keyInput"
                  type="password"
                  autocomplete="off"
                  :label="getText({ key: 'admin.adminKey' })"
                  variant="outlined"
                  @keyup.enter="signIn"
                />
                <div v-if="errorText" class="text-error" role="alert">{{ errorText }}</div>
                <VBtn color="primary" :disabled="!keyInput.trim()" @click="signIn">{{ getText({ key: "admin.signIn" }) }}</VBtn>
              </template>
            </ForbiddenPage>
          </VCardText>

          <VTabs v-if="signedIn" v-model="tab">
            <VTab value="rooms">{{ getText({ key: "admin.tabRooms" }) }}</VTab>
            <VTab value="gameplay">{{ getText({ key: "admin.tabGameplay" }) }}</VTab>
            <VTab value="rules" data-test="tab-rules">{{ getText({ key: "admin.tabRules" }) }}</VTab>
            <VTab value="achievements" data-test="tab-achievements">{{ getText({ key: "admin.tabAchievements" }) }}</VTab>
            <VTab value="cosmetics" data-test="tab-cosmetics">{{ getText({ key: "admin.tabCosmetics" }) }}</VTab>
            <VTab value="events" data-test="tab-events">{{ getText({ key: "admin.tabEvents" }) }}</VTab>
            <VTab value="mechanics" data-test="tab-mechanics">{{ getText({ key: "admin.tabMechanics" }) }}</VTab>
            <VTab value="mcp" data-test="tab-mcp">{{ getText({ key: "admin.tabMcp" }) }}</VTab>
          </VTabs>

          <VCardText v-if="signedIn && tab === 'gameplay'">
            <GameplayEditor :gameplay="gameplay" />
          </VCardText>

          <VCardText v-else-if="signedIn && tab === 'rules'">
            <RulesEditor />
          </VCardText>

          <VCardText v-else-if="signedIn && tab === 'achievements'">
            <AchievementsEditor :achievements="achievements" />
          </VCardText>
          <VCardText v-else-if="signedIn && tab === 'cosmetics'">
            <CosmeticsEditor :cosmetics="cosmetics" />
          </VCardText>
          <VCardText v-else-if="signedIn && tab === 'events'">
            <CustomEventsEditor :events="customEvents" :rooms="admin.rooms.value" @changed="customEventsChanged" @ask-key="keyPrompt?.show()" />
          </VCardText>

          <VCardText v-else-if="signedIn && tab === 'mechanics'">
            <MechanicsEditor :mechanics="mechanics" />
          </VCardText>

          <VCardText v-else-if="signedIn && tab === 'mcp'">
            <McpTab :key="admin.withKey.value ? 'key' : ownerAccount ? 'owner' : 'account'" :mcp="mcp" @ask-key="keyPrompt?.show()" />
          </VCardText>

          <VCardText v-else-if="signedIn">
            <div v-if="errorText" class="text-error mb-2" role="alert">{{ errorText }}</div>
            <div v-if="admin.rooms.value.length === 0">{{ getText({ key: "admin.empty" }) }}</div>
            <AdminRoomsTable v-else :rooms="admin.rooms.value" @config="openConfig" @delete="confirming = $event" />
          </VCardText>

          <VCardActions v-if="signedIn">
            <VBtn @click="admin.refresh">{{ getText({ key: "admin.refresh" }) }}</VBtn>
            <VSpacer />
            <span v-if="ownerAccount && !admin.withKey.value" class="text-caption px-2" data-test="admin-owner">{{ getText({ key: madeOwner ? "admin.madeOwner" : "admin.ownerAccount" }) }}</span>
            <AdminKeyPrompt v-else-if="!admin.withKey.value" ref="keyPrompt" :busy="keyBusy" :error="errorText" @open="admin.error.value = null" @submit="useKey" />
            <template v-else>
              <span class="text-caption px-2" data-test="admin-with-key">{{ getText({ key: "admin.withKey" }) }}</span>
              <VBtn v-if="canBecomeOwner" color="primary" variant="tonal" :loading="keyBusy" data-test="admin-become-owner" @click="becomeOwner">
                {{ getText({ key: "admin.becomeOwner", params: { name: accounts.account.value?.display ?? "" } }) }}
              </VBtn>
            </template>
          </VCardActions>
        </VCard>
      </VCol>
    </VRow>

    <RoomConfigDialog :target="configOf" :admin="admin" :gameplay="gameplay" :mechanics="mechanics" @close="configOf = null" />

    <VDialog :model-value="confirming !== null" max-width="420" @update:model-value="confirming = null">
      <VCard :title="getText({ key: 'admin.delete' })">
        <VCardText>{{ getText({ key: "admin.confirmDelete" }) }}</VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="confirming = null">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="error" @click="confirmDelete">{{ getText({ key: "admin.delete" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VDialog>
  </VContainer>
</template>
