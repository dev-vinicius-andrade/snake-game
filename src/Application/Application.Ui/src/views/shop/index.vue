<script setup lang="ts">
import { useNow } from "@vueuse/core";
import { computed, onMounted, ref, watch } from "vue";
import { RouterLink } from "vue-router";
import TopBar from "@/components/brand/TopBar.vue";
import CoinBalance from "@/components/shop/CoinBalance.vue";
import ShopItem from "@/components/shop/ShopItem.vue";
import { useAccount } from "@/composables/useAccount";
import { useCosmetics } from "@/composables/useCosmetics";
import { useWallet } from "@/composables/useWallet";
import { shopShelves } from "@/game/shop";
import { getText } from "@/helpers";
import type { Cosmetic } from "@/render/cosmetics";

/** The shop (docs/COSMETICS.md): what coins buy, by kind. Anyone may look; buying and wearing take an account. */
const accounts = useAccount();
const shop = useCosmetics();
const wallet = useWallet();

const loaded = ref(false);
const busy = ref(false);
const refusal = ref<string | null>(null);

/** The time, by the minute: enough to say how many hours something has left and to take it off its shelf when they are over. */
const now = useNow({ interval: 60_000 });
/** What the shop sells, and what the player owns that left it. */
const everything = computed(() => [...shop.cosmetics.value, ...shop.others.value]);
const shelves = computed(() => shopShelves(everything.value, wallet.wallet.value, now.value.getTime()));
watch(
  () => wallet.wallet.value?.owned,
  (owned) => {
    if (owned) void shop.ensure(owned);
  }
);
const coins = computed(() => wallet.wallet.value?.coins ?? null);
const refusalText = computed(() => {
  if (refusal.value === null) return "";
  const key = `shop.errors.${refusal.value}`;
  const text = getText({ key });
  return text === key ? getText({ key: "shop.errors.failed" }) : text;
});

onMounted(async () => {
  await Promise.all([shop.load(), wallet.load()]);
  await shop.ensure(wallet.wallet.value?.owned ?? []);
  loaded.value = true;
});

/** One change at a time: the answer to each is the whole wallet. */
async function act(change: () => Promise<string | null>) {
  if (busy.value) return;
  busy.value = true;
  refusal.value = await change();
  busy.value = false;
}

const buy = (cosmetic: Cosmetic) => act(() => wallet.buy(cosmetic.id));
const wear = (cosmetic: Cosmetic) => act(() => wallet.equip(cosmetic.kind, cosmetic.id));
const takeOff = (cosmetic: Cosmetic) => act(() => wallet.equip(cosmetic.kind, null));

function signOut() {
  void accounts.logout();
  void wallet.load();
}
</script>

<template>
  <main class="shop">
    <TopBar @sign-out="signOut" />
    <header class="head">
      <RouterLink class="back" :to="{ name: 'home' }">{{ getText({ key: "shop.back" }) }}</RouterLink>
      <h1 class="title">{{ getText({ key: "shop.title" }) }}</h1>
      <p class="hint">{{ getText({ key: "shop.hint" }) }}</p>
      <p v-if="coins !== null" class="balance" data-test="shop-balance">
        {{ getText({ key: "shop.balance" }) }} <CoinBalance :coins="coins" />
      </p>
      <p v-else-if="loaded && wallet.status.value === 'signedOut'" class="hint" data-test="shop-signed-out">
        {{ getText({ key: "shop.signedOut" }) }}
        <RouterLink :to="{ name: 'account' }">{{ getText({ key: "account.link" }) }}</RouterLink>
      </p>
    </header>

    <VAlert v-if="wallet.status.value === 'error'" type="warning" variant="tonal" role="alert">{{ getText({ key: "shop.walletError" }) }}</VAlert>
    <VAlert v-if="refusal !== null" type="warning" variant="tonal" role="alert" closable data-test="shop-refusal" @click:close="refusal = null">
      {{ refusalText }}
    </VAlert>
    <p v-if="loaded && shelves.length === 0" class="hint" data-test="shop-empty">{{ getText({ key: "shop.empty" }) }}</p>

    <section v-for="shelf in shelves" :key="shelf.kind" class="shelf" :aria-label="getText({ key: `shop.kinds.${shelf.kind}` })">
      <h2 class="shelf-title">{{ getText({ key: `shop.kinds.${shelf.kind}` }) }}</h2>
      <p class="hint">{{ getText({ key: `shop.kindHints.${shelf.kind}` }) }}</p>
      <div class="items">
        <ShopItem
          v-for="entry in shelf.entries"
          :key="entry.cosmetic.id"
          :cosmetic="entry.cosmetic"
          :owned="entry.owned"
          :equipped="entry.equipped"
          :coins="coins"
          :busy="busy"
          :hours-left="entry.hoursLeft"
          @buy="buy(entry.cosmetic)"
          @wear="wear(entry.cosmetic)"
          @take-off="takeOff(entry.cosmetic)"
        />
      </div>
    </section>
  </main>
</template>

<style scoped>
.shop {
  display: flex;
  flex-direction: column;
  gap: 20px;
  width: 100%;
  max-width: 960px;
  margin: 0 auto;
  padding: max(48px, env(safe-area-inset-top)) 16px max(24px, env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.head {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.back {
  color: var(--snake-muted);
  font-size: 0.95rem;
}
.title {
  margin: 0;
  font-family: var(--snake-pixel-font);
  font-size: 1.1rem;
  line-height: 1.5;
}
.hint {
  margin: 0;
  color: var(--snake-muted);
  font-size: 0.95rem;
}
.balance {
  display: flex;
  align-items: center;
  gap: 8px;
  margin: 0;
  font-size: 1.1rem;
}
.shelf {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.shelf-title {
  margin: 0;
  font-size: 1.1rem;
}
.items {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(200px, 1fr));
  gap: 12px;
}
</style>
