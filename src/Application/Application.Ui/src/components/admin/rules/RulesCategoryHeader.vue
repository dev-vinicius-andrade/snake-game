<script setup lang="ts">
import { shallowRef } from "vue";
import { getText } from "@/helpers";

/** The title of a category, with a reset of the whole category that asks first. */
const props = defineProps<{ label: string; busy: boolean }>();
const emit = defineEmits<{ (event: "reset"): void }>();

const asking = shallowRef(false);

function confirm() {
  asking.value = false;
  emit("reset");
}
</script>

<template>
  <div class="rules-category-header">
    <h3 class="text-subtitle-1 font-weight-bold">{{ props.label }}</h3>
    <VBtn size="small" variant="text" prepend-icon="mdi-restore" :loading="busy" data-test="rules-reset-category" @click="asking = true">
      {{ getText({ key: "admin.rules.resetCategory" }) }}
    </VBtn>

    <VDialog v-model="asking" max-width="460">
      <VCard :title="getText({ key: 'admin.rules.resetCategoryTitle', params: { category: label } })">
        <VCardText>{{ getText({ key: "admin.rules.resetCategoryText", params: { category: label } }) }}</VCardText>
        <VCardActions>
          <VSpacer />
          <VBtn @click="asking = false">{{ getText({ key: "buttons.cancel" }) }}</VBtn>
          <VBtn color="error" data-test="rules-reset-category-confirm" @click="confirm">{{ getText({ key: "admin.rules.resetCategory" }) }}</VBtn>
        </VCardActions>
      </VCard>
    </VDialog>
  </div>
</template>

<style scoped>
.rules-category-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  margin: 8px 0 4px;
}
</style>
