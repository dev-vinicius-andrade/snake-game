<script setup lang="ts">
import { computed } from "vue";
import type { RewardConfig } from "@/composables/useAdminGameplay";
import { POWER_UP_EFFECTS, powerUpAmountRule, powerUpNameKey } from "@/game/powerUps";
import { getText } from "@/helpers";

/** The fields of one reward of the catalog: what it gives besides mass and foods. Everything off gives nothing. */
const props = defineProps<{
  /** The reward being edited; its fields change in place. */
  reward: RewardConfig;
  /** The perks of the list, for the perk a tier surge lifts. */
  perks: Array<{ id: string; name: string }>;
}>();

const emit = defineEmits<{ (event: "update:reward", value: RewardConfig): void }>();
function updateField<K extends keyof RewardConfig>(key: K, value: RewardConfig[K]) {
  emit("update:reward", { ...props.reward, [key]: value });
}

const surgePerks = computed(() => [{ id: "", name: getText({ key: "admin.gameplay.rewardSurgeRandom" }) }, ...props.perks]);

const powerUpEffects = computed(() => [
  { id: "", name: getText({ key: "admin.gameplay.rewardPowerUpNone" }) },
  ...POWER_UP_EFFECTS.map((effect) => ({ id: effect, name: getText({ key: powerUpNameKey(effect) }) })),
]);

const hasPowerUp = computed(() => !!props.reward.powerUpEffect?.trim());

const AMOUNT_LABELS = { share: "admin.gameplay.rewardPowerUpAmountShare", strength: "admin.gameplay.rewardPowerUpAmount", switch: "admin.gameplay.rewardPowerUpAmountSwitch" } as const;
const amountLabel = computed(() => getText({ key: AMOUNT_LABELS[powerUpAmountRule(props.reward.powerUpEffect ?? "")] }));
</script>

<template>
  <div class="reward" data-reward>
    <div class="reward-group">
      <VTextField :model-value="reward.bonusMass" @update:model-value="(v: string) => updateField('bonusMass', Number(v))" type="number" min="0" max="10000" density="compact" hide-details :label="getText({ key: 'admin.gameplay.rewardBonusMass' })" />
      <VTextField :model-value="reward.extraLives" @update:model-value="(v: string) => updateField('extraLives', Number(v))" type="number" min="0" max="5" density="compact" hide-details :label="getText({ key: 'admin.gameplay.rewardLives' })" />
      <div class="reward-switches">
        <VSwitch :model-value="reward.grantsRandomPerk" @update:model-value="(v: unknown) => updateField('grantsRandomPerk', !!v)" color="primary" density="compact" hide-details :label="getText({ key: 'admin.gameplay.rewardRandomPerk' })" />
        <VSwitch :model-value="reward.mend" @update:model-value="(v: unknown) => updateField('mend', !!v)" color="primary" density="compact" hide-details :label="getText({ key: 'admin.gameplay.rewardMend' })" />
      </div>
    </div>
    <div class="reward-surge" data-surge>
      <div class="reward-surge-title">{{ getText({ key: "admin.gameplay.rewardSurge" }) }}</div>
      <div class="reward-group">
        <VTextField :model-value="reward.tierSurgeMin" @update:model-value="(v: string) => updateField('tierSurgeMin', Number(v))" type="number" min="0" max="10" density="compact" hide-details :label="getText({ key: 'admin.gameplay.rewardSurgeMin' })" />
        <VTextField :model-value="reward.tierSurgeMax" @update:model-value="(v: string) => updateField('tierSurgeMax', Number(v))" type="number" min="0" max="10" density="compact" hide-details :label="getText({ key: 'admin.gameplay.rewardSurgeMax' })" />
        <VSelect
          :model-value="reward.tierSurgePerk ?? ''"
          @update:model-value="(perk: string) => updateField('tierSurgePerk', perk)"
          :items="surgePerks"
          item-title="name"
          item-value="id"
          density="compact"
          hide-details
          :label="getText({ key: 'admin.gameplay.rewardSurgePerk' })"
        />
      </div>
    </div>
    <div class="reward-surge" data-power-up>
      <div class="reward-surge-title">{{ getText({ key: "admin.gameplay.rewardPowerUp" }) }}</div>
      <div class="reward-group">
        <VSelect
          :model-value="reward.powerUpEffect ?? ''"
          @update:model-value="(effect: string) => updateField('powerUpEffect', effect)"
          :items="powerUpEffects"
          item-title="name"
          item-value="id"
          density="compact"
          :label="getText({ key: 'admin.gameplay.rewardPowerUpEffect' })"
          :hint="getText({ key: 'admin.gameplay.rewardPowerUpHelp' })"
          persistent-hint
        />
        <VTextField
          :model-value="reward.powerUpAmount"
          @update:model-value="(v: string) => updateField('powerUpAmount', Number(v))"
          type="number"
          min="0"
          step="any"
          density="compact"
          hide-details
          :disabled="!hasPowerUp"
          :label="amountLabel"
        />
        <VTextField
          :model-value="reward.powerUpSeconds"
          @update:model-value="(v: string) => updateField('powerUpSeconds', Number(v))"
          type="number"
          min="1"
          max="120"
          density="compact"
          hide-details
          :disabled="!hasPowerUp"
          :label="getText({ key: 'admin.gameplay.rewardPowerUpSeconds' })"
        />
      </div>
    </div>
  </div>
</template>

<style scoped>
.reward-group {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
  gap: 12px;
  align-items: center;
}
.reward-group > * {
  min-width: 0;
}
.reward-switches {
  display: flex;
  flex-wrap: wrap;
  gap: 4px 16px;
}
.reward-surge {
  margin-top: 12px;
  padding: 8px 10px 10px;
  border: 1px dashed var(--snake-line);
}
.reward-surge-title {
  margin-bottom: 8px;
  font-size: 13px;
  font-weight: bold;
}
</style>
