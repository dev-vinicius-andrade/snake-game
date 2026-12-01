<script setup lang="ts">
import { computed } from "vue";
import { cosmeticName } from "@/composables/useCosmetics";
import { useLocale } from "@/composables/useLocale";
import { useSoundPreview } from "@/composables/useSoundPreview";
import { getText } from "@/helpers";
import type { Cosmetic } from "@/render/cosmetics";

/**
 * What the shop shows in place of a picture for a sound (docs/SOUND.md): a play button that previews it, a few seconds for a track. It works without an account: the
 * sounds are made of notes by this browser, so nothing is downloaded and nothing needs to be owned.
 */
const props = defineProps<{ cosmetic: Cosmetic }>();

const preview = useSoundPreview();
const { locale } = useLocale();
const name = computed(() => cosmeticName(props.cosmetic, locale.value));
const playing = computed(() => preview.heard.value === props.cosmetic.id);
/** A style this client has no recipe for (a newer manager) cannot be played here: the button is off, never an error. */
const hasRecipe = computed(() => props.cosmetic.kind !== "music" || props.cosmetic.style !== undefined);
const label = computed(() => getText({ key: playing.value ? "shop.sound.stopListening" : "shop.sound.listen", params: { name: name.value } }));
</script>

<template>
  <div class="sound" :class="{ playing }" :data-test="`sound-preview-${cosmetic.id}`">
    <span class="kind" aria-hidden="true">{{ getText({ key: `shop.sound.kind.${cosmetic.kind}` }) }}</span>
    <button type="button" class="play" :disabled="!hasRecipe" :aria-pressed="playing" :aria-label="label" :title="label" data-test="sound-play" @click="preview.toggle(cosmetic)">
      <span aria-hidden="true">{{ playing ? "■" : "▶" }}</span>
      {{ getText({ key: playing ? "shop.sound.stop" : "shop.sound.play" }) }}
    </button>
    <span class="notes" aria-hidden="true">{{ playing ? "♪ ♫ ♪" : "♪" }}</span>
  </div>
</template>

<style scoped>
.sound {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 6px;
  width: 100%;
  aspect-ratio: 5 / 2;
  box-sizing: border-box;
  border: 2px solid var(--snake-line);
  background: rgba(11, 13, 23, 0.6);
}
.sound.playing {
  border-color: var(--snake-green);
}
.kind {
  color: var(--snake-muted);
  font-size: 0.8rem;
  text-transform: uppercase;
}
.play {
  min-width: 96px;
  min-height: 32px;
  padding: 2px 14px;
  border: 2px solid var(--snake-line);
  background: transparent;
  color: inherit;
  font-family: var(--snake-pixel-font);
  font-size: 0.7rem;
  cursor: pointer;
}
.play:hover:not(:disabled),
.play:focus-visible {
  border-color: var(--snake-green);
}
.play:disabled {
  opacity: 0.4;
  cursor: default;
}
.notes {
  color: var(--snake-green);
  font-size: 0.9rem;
  min-height: 1.2em;
}
</style>
