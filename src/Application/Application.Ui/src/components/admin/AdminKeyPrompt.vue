<script setup lang="ts">
import { ref } from "vue";
import { getText } from "@/helpers";

/**
 * For an admin who is in with an account: a button that asks for the site admin key, which only the owner has. With it the page can do what the owner
 * alone does (make and revoke MCP keys, put an event Live). The key is typed here and handed up; this component keeps nothing.
 */
defineProps<{ busy: boolean; error: string }>();
const emit = defineEmits<{ (event: "submit", key: string): void; (event: "open"): void }>();

const open = ref(false);
const keyInput = ref("");

function show() {
  keyInput.value = "";
  emit("open");
  open.value = true;
}

function submit() {
  if (keyInput.value.trim()) emit("submit", keyInput.value);
}

/** The key was taken: the dialog closes and forgets what was typed. */
function close() {
  keyInput.value = "";
  open.value = false;
}

defineExpose({ show, close });
</script>

<template>
  <VBtn data-test="admin-use-key" @click="show">{{ getText({ key: "admin.useKey" }) }}</VBtn>
  <VDialog v-model="open" max-width="460">
    <VCard :title="getText({ key: 'admin.useKey' })">
      <VCardText>
        <p class="text-body-2 mb-3">{{ getText({ key: "admin.useKeyHint" }) }}</p>
        <VTextField
          v-model="keyInput"
          type="password"
          autocomplete="off"
          autofocus
          :label="getText({ key: 'admin.adminKey' })"
          variant="outlined"
          data-test="admin-use-key-input"
          @keyup.enter="submit"
        />
        <div v-if="error" class="text-error" role="alert" data-test="admin-use-key-error">{{ error }}</div>
      </VCardText>
      <VCardActions>
        <VSpacer />
        <VBtn @click="close">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
        <VBtn color="primary" :loading="busy" :disabled="!keyInput.trim()" data-test="admin-use-key-submit" @click="submit">{{ getText({ key: "admin.signIn" }) }}</VBtn>
      </VCardActions>
    </VCard>
  </VDialog>
</template>
