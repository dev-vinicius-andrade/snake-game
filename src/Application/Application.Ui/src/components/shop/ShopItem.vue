<script setup lang="ts">
import { computed } from "vue";
import CoinBalance from "@/components/shop/CoinBalance.vue";
import CosmeticPreview from "@/components/shop/CosmeticPreview.vue";
import { cosmeticName } from "@/composables/useCosmetics";
import { useLocale } from "@/composables/useLocale";
import { unlockName } from "@/game/shop";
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
  /** Whole hours until it leaves the shop, for one that is there for a while only. */
  hoursLeft?: number;
}>();

const emit = defineEmits<{
  (event: "buy"): void;
  (event: "wear"): void;
  (event: "take-off"): void;
}>();

const { locale } = useLocale();
const name = computed(() => cosmeticName(props.cosmetic, locale.value));
const missing = computed(() => (props.coins === null ? 0 : Math.max(0, props.cosmetic.price - props.coins)));
/** The achievement that gives it, for one that is not sold. */
const earnedWith = computed(() => (props.cosmetic.unlockedBy ? unlockName(props.cosmetic.unlockedBy, locale.value) : null));
const onOffer = computed(() => props.cosmetic.was !== undefined && !props.owned);
/** The only copy went to somebody else. */
const gone = computed(() => props.cosmetic.soldOut === true && !props.owned);
</script>

<template>
  <article class="item pixel-card" :class="{ worn: equipped, offer: onOffer || cosmetic.unique, gone }" :data-test="`shop-item-${cosmetic.id}`">
    <CosmeticPreview :cosmetic="cosmetic" />
    <h3 class="name">{{ name }}</h3>
    <p v-if="cosmetic.unique || hoursLeft !== undefined" class="state">
      <span v-if="cosmetic.unique" class="tag" data-test="shop-item-unique">{{ getText({ key: "shop.unique" }) }}</span>
      <span v-if="hoursLeft !== undefined" data-test="shop-item-leaves">{{ getText({ key: "shop.leaves", params: { hours: hoursLeft } }) }}</span>
    </p>
    <p v-if="equipped" class="state" data-test="shop-item-state">{{ getText({ key: "shop.wearing" }) }}</p>
    <p v-else-if="owned" class="state" data-test="shop-item-state">{{ getText({ key: "shop.owned" }) }}</p>
    <p v-else-if="gone" class="state" data-test="shop-item-sold-out">{{ getText({ key: "shop.soldOut" }) }}</p>
    <p v-else-if="earnedWith" class="state" data-test="shop-item-locked">{{ getText({ key: "shop.unlockedBy", params: { name: earnedWith } }) }}</p>
    <p v-else class="state">
      <CoinBalance :coins="cosmetic.price" />
      <template v-if="onOffer">
        <s class="was" data-test="shop-item-was">{{ cosmetic.was }}</s>
        <span class="tag" data-test="shop-item-offer">{{ getText({ key: "shop.offer" }) }}</span>
      </template>
    </p>

    <VBtn v-if="equipped" variant="text" block :disabled="busy" data-test="shop-take-off" @click="emit('take-off')">
      {{ getText({ key: "shop.takeOff" }) }}
    </VBtn>
    <VBtn v-else-if="owned" color="primary" block :disabled="busy" data-test="shop-wear" @click="emit('wear')">
      {{ getText({ key: "shop.wear" }) }}
    </VBtn>
    <template v-else-if="coins !== null && !earnedWith && !gone">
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
.item.offer {
  border-color: var(--snake-gold, #ffd23f);
}
.item.gone {
  opacity: 0.6;
}
.name {
  margin: 0;
  font-size: 1rem;
}
.state {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin: 0;
  min-height: 1.5em;
  color: var(--snake-muted);
}
.was {
  opacity: 0.7;
}
.tag {
  padding: 0 6px;
  border: 1px solid currentColor;
  color: var(--snake-gold, #ffd23f);
  font-size: 0.8rem;
}
.missing {
  margin: 0;
  color: var(--snake-muted);
  font-size: 0.85rem;
  text-align: center;
}
</style>
