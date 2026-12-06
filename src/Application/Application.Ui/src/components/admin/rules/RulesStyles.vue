<script setup lang="ts">
import { shallowRef } from "vue";
import type { GameStylesHttp } from "@/composables/useGameStyles";
import { useGameStyles } from "@/composables/useGameStyles";
import type { TransferSettings } from "@/composables/useGameSettingsTransfer";
import type { StyleAction } from "@/game/gameStyles";
import RulesStyleDialog from "./RulesStyleDialog.vue";
import RulesStylesMenu from "./RulesStylesMenu.vue";

/**
 * The game styles of the Rules tab (docs/GAME_STYLES.md), next to the presets: the menu of the styles the manager read from the repository and the dialog
 * that shows, applies or exports one. Applying takes the settings it saved into the tab, as a preset does.
 */
const props = defineProps<{ settings: TransferSettings; labelOf: (key: string) => string; stylesHttp?: GameStylesHttp }>();
const emit = defineEmits<{ (event: "done", noticeKey: string): void }>();

const styles = useGameStyles(props.settings, props.stylesHttp ? { http: props.stylesHttp } : {});
const action = shallowRef<StyleAction | null>(null);

function open(next: StyleAction) {
  action.value = next;
}

function done(noticeKey: string) {
  action.value = null;
  emit("done", noticeKey);
}
</script>

<template>
  <RulesStylesMenu
    :list="styles.list.value"
    :busy="styles.busy.value"
    :error="action === null ? styles.error.value : null"
    @open="styles.load"
    @show="open({ kind: 'show', id: $event })"
    @apply="open({ kind: 'apply', id: $event })"
    @refresh="styles.refresh"
    @export="open({ kind: 'export' })"
  />
  <RulesStyleDialog :action="action" :styles="styles" :label-of="labelOf" @close="action = null" @done="done" />
</template>
