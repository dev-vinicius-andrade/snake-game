<script setup lang="ts">
import { getText } from "@/helpers";

/** An amount of coins with the coin next to it: a balance, a price, what a life gave. */
const props = defineProps<{ coins: number; plus?: boolean }>();
</script>

<template>
  <span class="coins" :aria-label="getText({ key: 'shop.coins', params: { coins: props.coins } })" data-test="coins">
    <span class="coin" aria-hidden="true" />
    <span aria-hidden="true">{{ props.plus ? "+" : "" }}{{ props.coins }}</span>
  </span>
</template>

<style scoped>
.coins {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}
/* A pixel coin: a square of gold with a lighter corner and a darker rim. */
.coin {
  width: 10px;
  height: 10px;
  background: #ffd23f;
  box-shadow:
    inset 2px 2px 0 #fff3b0,
    inset -2px -2px 0 #b8860b;
}
</style>
