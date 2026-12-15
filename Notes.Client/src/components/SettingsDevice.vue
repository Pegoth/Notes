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

  const { t } = useI18n()
  const appStore = useAppStore()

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
  "viewHint": "Card shows the notes in a grid, each at most a set height; Continuous shows them whole, in one column",
  "views": {
    "card": "Card",
    "continuous": "Continuous"
  },
  "openWithEditOnly": "Open notes only with Editor button",
  "openWithEditOnlyHint": "When off, notes have no Edit button and a click on a note opens it, except on its checkboxes, the text of its checklist entries and its other buttons"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Ez az eszköz",
  "subtitle": "Nem kerül át a többi eszközre",
  "view": "Jegyzetek nézete",
  "viewHint": "A Kártya rácsban mutatja a jegyzeteket, legfeljebb adott magasságban; a Folyamatos egy oszlopban, teljes egészükben",
  "views": {
    "card": "Kártya",
    "continuous": "Folyamatos"
  },
  "openWithEditOnly": "Jegyzetek megnyitása csak Szerkesztés gombbal",
  "openWithEditOnlyHint": "Kikapcsolva a jegyzeteken nincs Szerkesztés gomb, és a jegyzetre kattintás megnyitja, kivéve a jelölőnégyzeteken, a teendőlista elemeinek szövegén és a többi gombon"
}
</i18n>
