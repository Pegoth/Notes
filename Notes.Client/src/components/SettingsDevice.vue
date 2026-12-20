<template>
  <!-- Kept in the app store, so in this browser's local storage like the theme -->
  <v-card id="device" prepend-icon="mdi-monitor-cellphone" :subtitle="t('subtitle')" :title="t('title')">
    <v-card-text class="d-flex flex-column ga-4">
      <v-select
        v-model="appStore.notesView"
        :hint="t('viewHint')"
        :items="views"
        :label="t('view')"
        persistent-hint
        :prepend-inner-icon="viewIcons[appStore.notesView]"
        variant="outlined"
      />

      <!-- The card view's size; a value out of range is taken back into it when the field loses the focus -->
      <v-row v-if="appStore.notesView === 'card'" density="compact">
        <v-col cols="12" sm="6">
          <v-number-input
            :hint="t('cardWidthHint', { n: cardWidth.default })"
            :label="t('cardWidth')"
            :max="cardWidth.max"
            :min="cardWidth.min"
            :model-value="appStore.cardWidth"
            persistent-hint
            prepend-inner-icon="mdi-arrow-expand-horizontal"
            :step="cardWidth.step"
            suffix="px"
            variant="outlined"
            @update:model-value="setSize('cardWidth', $event)"
          />
        </v-col>

        <v-col cols="12" sm="6">
          <v-number-input
            :hint="t('cardHeightHint', { n: cardHeight.default })"
            :label="t('cardHeight')"
            :max="cardHeight.max"
            :min="cardHeight.min"
            :model-value="appStore.cardHeight"
            persistent-hint
            prepend-inner-icon="mdi-arrow-expand-vertical"
            :step="cardHeight.step"
            suffix="px"
            variant="outlined"
            @update:model-value="setSize('cardHeight', $event)"
          />
        </v-col>
      </v-row>

      <v-switch
        v-model="appStore.openWithEditOnly"
        color="primary"
        :hint="t('openWithEditOnlyHint')"
        :label="t('openWithEditOnly')"
        persistent-hint
      />
    </v-card-text>
  </v-card>
</template>

<script setup lang="ts">
  import { type NotesViewMode, useAppStore } from "@/stores/app.ts"
  import { cardHeight, cardWidth } from "@/utils/cardSize.ts"

  const { t } = useI18n()
  const appStore = useAppStore()

  // An emptied field keeps the last size; the grids take a value out of range back into it
  function setSize(key: "cardWidth" | "cardHeight", value: number | null) {
    if (typeof value === "number" && Number.isFinite(value)) {
      appStore[key] = value
    }
  }

  const viewIcons: Record<NotesViewMode, string> = {
    card: "mdi-view-grid-outline",
    continuous: "mdi-view-agenda-outline"
  }

  // Vuetify hands each item's props to its list item
  const views = computed(() => (Object.keys(viewIcons) as NotesViewMode[]).map(view => ({
    title: t(`views.${view}`),
    value: view,
    props: { prependIcon: viewIcons[view] }
  })))
</script>

<i18n lang="json" locale="en">
{
  "title": "This device",
  "subtitle": "Not shared with your other devices",
  "view": "Notes view",
  "viewHint": "Card shows the notes in a grid of cards that are all the same size; Continuous shows them whole, in one column",
  "views": {
    "card": "Card",
    "continuous": "Continuous"
  },
  "cardWidth": "Card width",
  "cardWidthHint": "The least width: cards widen to fill the row. Default: {n} px",
  "cardHeight": "Card height",
  "cardHeightHint": "Longer notes scroll inside their card. Default: {n} px",
  "openWithEditOnly": "Open notes only with Editor button",
  "openWithEditOnlyHint": "When off, notes have no Edit button and a click on a note opens it, except on its checkboxes, the text of its checklist entries and its other buttons"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Ez az eszköz",
  "subtitle": "Nem kerül át a többi eszközre",
  "view": "Jegyzetek nézete",
  "viewHint": "A Kártya egyforma méretű kártyák rácsában mutatja a jegyzeteket; a Folyamatos egy oszlopban, teljes egészükben",
  "views": {
    "card": "Kártya",
    "continuous": "Folyamatos"
  },
  "cardWidth": "Kártyák szélessége",
  "cardWidthHint": "A legkisebb szélesség: a kártyák kiszélesednek, hogy kitöltsék a sort. Alapérték: {n} px",
  "cardHeight": "Kártyák magassága",
  "cardHeightHint": "A hosszabb jegyzetek a kártyájukon belül görgethetők. Alapérték: {n} px",
  "openWithEditOnly": "Jegyzetek megnyitása csak Szerkesztés gombbal",
  "openWithEditOnlyHint": "Kikapcsolva a jegyzeteken nincs Szerkesztés gomb, és a jegyzetre kattintás megnyitja, kivéve a jelölőnégyzeteken, a teendőlista elemeinek szövegén és a többi gombon"
}
</i18n>
