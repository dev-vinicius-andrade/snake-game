<script setup lang="ts">
import { useLocale } from "@/composables/useLocale";
import { whenLabel } from "@/game/mcpTab";
import { styleErrorKey, styleName, styleText, type StylesList, type StyleSummary } from "@/game/gameStyles";
import { getText } from "@/helpers";

/**
 * The Styles menu of the Rules tab: the game styles the manager read from the repository (name and description in the page's language), the invalid ones
 * marked with why, a notice when the list is stale, each to show what it changes or to apply; reading the folder again and exporting the current game as one.
 */
defineProps<{ list: StylesList | null; busy: boolean; error: string | null }>();
const emit = defineEmits<{
  (event: "open"): void;
  (event: "show", id: string): void;
  (event: "apply", id: string): void;
  (event: "refresh"): void;
  (event: "export"): void;
}>();

const { locale } = useLocale();

const subtitle = (style: StyleSummary) =>
  style.valid ? styleText(style.description, locale.value) : style.errors.map((entry) => (entry.key ? `${entry.key}: ${entry.message}` : entry.message)).join(" ");

function opened(open: boolean) {
  if (open) emit("open");
}
</script>

<template>
  <VMenu location="bottom end" :close-on-content-click="true" @update:model-value="opened">
    <template #activator="{ props: menu }">
      <VBtn v-bind="menu" variant="tonal" size="small" prepend-icon="mdi-palette-swatch-outline" data-test="rules-styles">
        {{ getText({ key: "admin.rules.styles.styles" }) }}
      </VBtn>
    </template>
    <VCard min-width="320" max-width="480">
      <VProgressLinear v-if="busy" indeterminate color="primary" />
      <VAlert v-if="error" type="error" variant="tonal" density="compact" class="ma-2" role="alert" data-test="rules-styles-error">
        {{ getText({ key: styleErrorKey(error) }) }}
      </VAlert>
      <VAlert v-if="list?.stale" type="warning" variant="tonal" density="compact" class="ma-2" data-test="rules-styles-stale">
        {{ getText({ key: list.fetchedAt ? "admin.rules.styles.stale" : "admin.rules.styles.staleNever" }) }}
      </VAlert>
      <VList density="compact" data-test="rules-styles-list">
        <VListItem v-if="list && list.styles.length === 0" :subtitle="getText({ key: 'admin.rules.styles.none' })" data-test="rules-styles-empty" />
        <VListItem v-for="style in list?.styles ?? []" :key="style.id" :title="styleName(style, locale)" :subtitle="subtitle(style)" :data-style="style.id" lines="two">
          <template v-if="!style.valid" #prepend>
            <VIcon icon="mdi-alert-circle-outline" color="error" :aria-label="getText({ key: 'admin.rules.styles.invalidMark' })" data-test="rules-style-invalid" />
          </template>
          <template #append>
            <VBtn
              icon="mdi-file-compare"
              size="small"
              variant="text"
              :disabled="busy"
              :title="getText({ key: 'admin.rules.styles.show' })"
              :aria-label="getText({ key: 'admin.rules.styles.show' })"
              data-test="rules-style-show"
              @click="emit('show', style.id)"
            />
            <VBtn
              icon="mdi-check"
              size="small"
              variant="text"
              :disabled="busy || !style.valid"
              :title="getText({ key: 'admin.rules.styles.apply' })"
              :aria-label="getText({ key: 'admin.rules.styles.apply' })"
              data-test="rules-style-apply"
              @click="emit('apply', style.id)"
            />
          </template>
        </VListItem>
        <VListItem
          v-if="list?.fetchedAt"
          :subtitle="getText({ key: 'admin.rules.styles.fetched', params: { date: whenLabel(list.fetchedAt, locale) } })"
          data-test="rules-styles-fetched"
        />
        <VDivider class="my-1" />
        <VListItem prepend-icon="mdi-refresh" :title="getText({ key: 'admin.rules.styles.refresh' })" :disabled="busy" data-test="rules-styles-refresh" @click="emit('refresh')" />
        <VListItem
          prepend-icon="mdi-file-export-outline"
          :title="getText({ key: 'admin.rules.styles.exportAs' })"
          :disabled="busy"
          data-test="rules-styles-export"
          @click="emit('export')"
        />
      </VList>
    </VCard>
  </VMenu>
</template>
