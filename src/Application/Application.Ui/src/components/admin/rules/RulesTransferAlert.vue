<script setup lang="ts">
import { transferErrorKey } from "@/game/rulesTransfer";
import { getText } from "@/helpers";

/** Why a preset, export or import call failed, with the server's reasons when it refused the values or the name. */
defineProps<{ error: string | null; messages: string[] }>();
</script>

<template>
  <VAlert v-if="error" type="error" variant="tonal" density="compact" class="mb-3" role="alert" data-test="rules-transfer-error">
    {{ getText({ key: transferErrorKey(error) }) }}
    <ul v-if="messages.length > 0" class="rules-transfer-messages">
      <li v-for="message in messages" :key="message">{{ message }}</li>
    </ul>
  </VAlert>
</template>

<style scoped>
.rules-transfer-messages {
  margin: 4px 0 0 16px;
}
</style>
