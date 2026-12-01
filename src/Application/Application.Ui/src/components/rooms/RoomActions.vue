<script setup lang="ts">
import { computed, ref, watch } from "vue";
import { useRouter } from "vue-router";
import RoomConfigPanel from "@/components/rooms/RoomConfigPanel.vue";
import { useRoomCreation } from "@/composables/useRoomCreation";
import { useRoomToggleCatalog } from "@/composables/useRoomToggleCatalog";
import { choicesBody, defaultChoices } from "@/game/roomGameplay";
import { botCountChoices, clampBotChoice, defaultBotChoice, withBots } from "@/game/roomBots";
import { skillCapKey, withSkills } from "@/game/roomSkills";
import { getText } from "@/helpers";
import { isValidInviteCode, normalizeInviteCode } from "@/game/invite";
import { survivalOffered, withSurvivalMode } from "@/game/survivalDev";

/** Under the nickname on the start page: make a private room to play with friends, or join one with an invite code. */
const props = defineProps<{ disabled: boolean }>();

const router = useRouter();
const creation = useRoomCreation();
/** What the administrator made, for the host to switch on or off in the new room. The host creates nothing. */
const toggles = useRoomToggleCatalog();
const dialog = ref(false);
watch(dialog, (open) => {
  if (open) void toggles.load();
});
const roomName = ref("");
const maxPlayers = ref(0);
const gameplay = ref(defaultChoices());
const codeInput = ref("");

const MAX_PLAYER_CHOICES = [0, 2, 4, 6, 8, 10, 12, 16, 20, 30];
const playerChoices = MAX_PLAYER_CHOICES.map((value) => ({
  value,
  title: value === 0 ? getText({ key: "rooms.anyPlayers" }) : String(value),
}));

/** Bots the host asks for: openly bots, in this room only (docs/BOTS.md). Offered only when the manager says a host may. */
const bots = ref(defaultBotChoice());
const botOffer = computed(() => toggles.catalog.value.bots);
const botCounts = computed(() => botCountChoices(maxPlayers.value, botOffer.value?.max));
const difficultyItems = computed(() =>
  (botOffer.value?.difficulties ?? []).map((value) => ({ value, title: getText({ key: `rooms.bots.difficulties.${value}` }) }))
);
watch(maxPlayers, (value) => {
  bots.value = clampBotChoice(bots.value, value, botOffer.value?.max);
});
watch(botOffer, (offer) => {
  if (offer && !offer.difficulties.includes(bots.value.difficulty)) bots.value = { ...bots.value, difficulty: offer.defaultDifficulty };
});

/** How much the skills of accounts count in the room (docs/PROGRESSION.md). Offered only when the manager says a host may choose. */
const skillOffer = computed(() => toggles.catalog.value.skills);
const skillCap = ref(1);
const skillCapItems = computed(() =>
  (skillOffer.value?.caps ?? []).map((value) => {
    const { key, percent } = skillCapKey(value);
    return { value, title: getText({ key, params: { percent } }) };
  })
);
watch(skillOffer, (offer) => {
  if (offer && !offer.caps.includes(skillCap.value)) skillCap.value = offer.defaultCap;
});

const code = computed(() => normalizeInviteCode(codeInput.value));
const codeError = computed(() => (code.value && !isValidInviteCode(code.value) ? getText({ key: "rooms.invalidCode" }) : ""));
const canJoinWithCode = computed(() => !props.disabled && isValidInviteCode(code.value));
const creating = computed(() => creation.status.value === "connecting" || creation.status.value === "waiting");

/** Survival against a swarm, offered only to a tab opened with `?survival` while it is being built (game/survivalDev.ts). */
const survivalOffer = survivalOffered();
const survival = ref(survivalOffer);

async function createRoom() {
  try {
    const picked = withSkills(withBots(choicesBody(gameplay.value), bots.value, maxPlayers.value, botOffer.value), skillCap.value, skillOffer.value);
    const choices = survival.value ? withSurvivalMode(picked) : picked;
    const created = await creation.create({ name: roomName.value, maxPlayers: maxPlayers.value, gameplay: choices });
    dialog.value = false;
    await router.push({ name: "/game/snake/2d", query: { room: created.roomId, code: created.code } });
  } catch {
    // The reason is shown from creation.error.
  }
}

function joinWithCode() {
  return router.push({ name: "join", params: { code: code.value } });
}

function close() {
  void creation.cancel();
  dialog.value = false;
}
</script>

<template>
  <div class="actions">
    <VBtn block color="secondary" :disabled="disabled" @click="dialog = true">
      {{ getText({ key: "rooms.create" }) }}
    </VBtn>

    <div class="divider" role="separator">
      <span>{{ getText({ key: "rooms.orCode" }) }}</span>
    </div>

    <div class="code-row">
      <VTextField
        v-model="codeInput"
        :label="getText({ key: 'rooms.code' })"
        :error-messages="codeError"
        maxlength="40"
        autocomplete="off"
        autocapitalize="characters"
        clearable
        @keyup.enter="canJoinWithCode && joinWithCode()"
      />
      <VBtn :disabled="!canJoinWithCode" @click="joinWithCode">{{ getText({ key: "buttons.join" }) }}</VBtn>
    </div>
  </div>

  <VDialog v-model="dialog" max-width="680" width="92vw" persistent scrollable>
    <VCard :title="getText({ key: 'rooms.createTitle' })">
      <VCardText class="dialog-body">
        <VTextField v-model="roomName" :label="getText({ key: 'rooms.name' })" maxlength="32" />
        <VSelect
          v-model="maxPlayers"
          :items="playerChoices"
          :label="getText({ key: 'rooms.maxPlayers' })"
          :hint="getText({ key: 'rooms.maxPlayersHint' })"
          persistent-hint
        />
        <VSwitch
          v-if="survivalOffer"
          v-model="survival"
          :label="getText({ key: 'survival.switch' })"
          :hint="getText({ key: 'survival.hint' })"
          persistent-hint
          color="secondary"
          density="compact"
          data-test="room-survival"
        />
        <section v-if="botOffer && !survival" class="bots" data-test="room-bots">
          <VSwitch
            v-model="bots.enabled"
            :label="getText({ key: 'rooms.bots.switch' })"
            :hint="getText({ key: 'rooms.bots.hint' })"
            persistent-hint
            color="secondary"
            density="compact"
          />
          <div v-if="bots.enabled" class="bots-row">
            <VSelect v-model="bots.count" :items="botCounts" :label="getText({ key: 'rooms.bots.count' })" data-test="room-bots-count" />
            <VSelect
              v-model="bots.difficulty"
              :items="difficultyItems"
              item-title="title"
              item-value="value"
              :label="getText({ key: 'rooms.bots.difficulty' })"
              data-test="room-bots-difficulty"
            />
          </div>
        </section>
        <VSelect
          v-if="skillOffer"
          v-model="skillCap"
          :items="skillCapItems"
          item-title="title"
          item-value="value"
          :label="getText({ key: 'rooms.skills.label' })"
          :hint="getText({ key: 'rooms.skills.hint' })"
          persistent-hint
          data-test="room-skills"
        />
        <VExpansionPanels variant="accordion">
          <VExpansionPanel>
            <VExpansionPanelTitle>{{ getText({ key: "gameplayPicker.title" }) }}</VExpansionPanelTitle>
            <VExpansionPanelText>
              <RoomConfigPanel v-model="gameplay" :catalog="toggles.catalog.value" />
            </VExpansionPanelText>
          </VExpansionPanel>
        </VExpansionPanels>
        <div v-if="creating" class="note" role="status">{{ getText({ key: "rooms.creating" }) }}</div>
        <div v-else-if="creation.error.value" class="note error" role="alert">{{ creation.error.value }}</div>
      </VCardText>
      <VCardActions class="dialog-actions">
        <VBtn variant="text" color="default" @click="close">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
        <VSpacer />
        <VBtn :disabled="creating" @click="createRoom">{{ getText({ key: "rooms.createAction" }) }}</VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>

<style scoped>
.actions {
  display: flex;
  flex-direction: column;
  gap: 16px;
}
.divider {
  display: flex;
  align-items: center;
  gap: 12px;
  color: var(--snake-muted);
  font-size: 0.8rem;
  text-transform: uppercase;
  letter-spacing: 0.08em;
}
.divider::before,
.divider::after {
  content: "";
  flex: 1;
  height: 2px;
  background: var(--snake-line);
}
.code-row {
  display: flex;
  align-items: flex-start;
  gap: 12px;
}
.code-row .v-text-field {
  flex: 1;
  min-width: 0;
}
.code-row .v-btn {
  margin-top: 1px;
}
.dialog-body {
  display: flex;
  flex-direction: column;
  gap: 16px;
}
.bots-row {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
  margin-top: 12px;
}
.bots-row .v-select {
  flex: 1 1 160px;
  min-width: 0;
}
.note {
  font-size: 0.9rem;
  color: var(--snake-muted);
}
.note.error {
  color: var(--snake-red);
}
.dialog-actions {
  gap: 8px;
}
</style>
