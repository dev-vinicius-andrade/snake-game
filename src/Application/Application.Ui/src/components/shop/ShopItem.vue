<script setup lang="ts">
import { computed } from "vue";
import CoinBalance from "@/components/shop/CoinBalance.vue";
import CosmeticPreview from "@/components/shop/CosmeticPreview.vue";
import { cosmeticName } from "@/composables/useCosmetics";
import { useLocale } from "@/composables/useLocale";
import { getText } from "@/helpers";
import type { Cosmetic } from "@/render/cosmetics";

/** One cosmetic of the shop: how it looks, its name and price, and the one thing the player can do with it now. */
const props = defineProps<{
  cosmetic: Cosmetic;
  owned: boolean;
  equipped: boolean;
  /** The coins the player has; null when nobody is signed in, and then nothing can be bought. */
  coins: number | null;
  busy?: boolean;
}>();

const emit = defineEmits<{
  (event: "buy"): void;
  (event: "wear"): void;
  (event: "take-off"): void;
}>();

const { locale } = useLocale();
const name = computed(() => cosmeticName(props.cosmetic, locale.value));
const missing = computed(() => (props.coins === null ? 0 : Math.max(0, props.cosmetic.price - props.coins)));
</script>

<template>
  <article class="item pixel-card" :class="{ worn: equipped }" :data-test="`shop-item-${cosmetic.id}`">
    <CosmeticPreview :cosmetic="cosmetic" />
    <h3 class="name">{{ name }}</h3>
    <p v-if="equipped" class="state" data-test="shop-item-state">{{ getText({ key: "shop.wearing" }) }}</p>
    <p v-else-if="owned" class="state" data-test="shop-item-state">{{ getText({ key: "shop.owned" }) }}</p>
    <p v-else class="state"><CoinBalance :coins="cosmetic.price" /></p>

    <VBtn v-if="equipped" variant="text" block :disabled="busy" data-test="shop-take-off" @click="emit('take-off')">
      {{ getText({ key: "shop.takeOff" }) }}
    </VBtn>
    <VBtn v-else-if="owned" color="primary" block :disabled="busy" data-test="shop-wear" @click="emit('wear')">
      {{ getText({ key: "shop.wear" }) }}
    </VBtn>
    <template v-else-if="coins !== null">
      <VBtn color="primary" block :disabled="busy || missing > 0" data-test="shop-buy" @click="emit('buy')">
        {{ getText({ key: "shop.buy" }) }}
      </VBtn>
      <p v-if="missing > 0" class="missing" data-test="shop-missing">{{ getText({ key: "shop.missing", params: { coins: missing } }) }}</p>
    </template>
  </article>
</template>

<style scoped>
.item {
  display: flex;
  flex-direction: column;
  gap: 8px;
  padding: 12px;
  box-sizing: border-box;
}
.item.worn {
  border-color: var(--snake-green);
}
.name {
  margin: 0;
  font-size: 1rem;
}
.state {
  margin: 0;
  min-height: 1.5em;
  color: var(--snake-muted);
}
.missing {
  margin: 0;
  color: var(--snake-muted);
  font-size: 0.85rem;
  text-align: center;
}
</style>
