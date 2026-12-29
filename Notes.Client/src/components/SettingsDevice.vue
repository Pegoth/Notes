<template>
  <!-- Kept in the app store, so in this browser's local storage like the theme -->
  <v-card id="device" prepend-icon="mdi-monitor-cellphone" :subtitle="t('subtitle')" :title="t('title')">
    <v-card-text class="d-flex flex-column ga-4">
      <v-select
        :hint="viewHint"
        :items="views"
        :label="t('view')"
        :model-value="appStore.notesView"
        persistent-hint
        :prepend-inner-icon="viewIcons[appStore.notesView]"
        variant="outlined"
        @update:model-value="setView"
      />

      <!-- The layouts are shared by the devices; which one this device shows isn't -->
      <v-select
        v-if="appStore.notesView === 'dashboard'"
        v-model="dashboardId"
        :hint="t('dashboardHint')"
        :items="dashboards"
        :label="t('dashboard')"
        :no-data-text="t('noDashboards')"
        persistent-hint
        prepend-inner-icon="mdi-view-dashboard-outline"
        variant="outlined"
      >
        <!-- Inside the field; its clicks don't open the list -->
        <template #append-inner>
          <Tooltip location="left" :text="t('manageDashboards')">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="t('manageDashboards')"
                density="comfortable"
                icon="mdi-cog-outline"
                size="small"
                to="/settings/dashboards"
                variant="text"
                v-bind="tooltipProps"
                @click.stop
                @mousedown.stop
              />
            </template>
          </Tooltip>
        </template>
      </v-select>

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
            @update:model-value="setNumber('cardWidth', $event)"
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
            @update:model-value="setNumber('cardHeight', $event)"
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

      <v-select
        v-model="appStore.tableEditor"
        :hint="t('tableEditorHint')"
        :items="tableEditors"
        :label="t('tableEditor')"
        persistent-hint
        prepend-inner-icon="mdi-table-edit"
        variant="outlined"
      />

      <v-select
        v-model="appStore.moveTicked"
        :hint="t('moveTickedHint')"
        :items="moveTickedModes"
        :label="t('moveTicked')"
        persistent-hint
        prepend-inner-icon="mdi-order-bool-descending"
        variant="outlined"
      />

      <v-number-input
        v-if="appStore.moveTicked !== 'off'"
        :hint="t('moveTickedDelayHint', { n: moveTickedDelay.default })"
        :label="t('moveTickedDelay')"
        :max="moveTickedDelay.max"
        :min="moveTickedDelay.min"
        :model-value="appStore.moveTickedDelay"
        persistent-hint
        prepend-inner-icon="mdi-timer-outline"
        :step="moveTickedDelay.step"
        :suffix="t('seconds')"
        variant="outlined"
        @update:model-value="setNumber('moveTickedDelay', $event)"
      />
    </v-card-text>
  </v-card>
</template>

<script setup lang="ts">
  import { nativeInfo } from "@/services/native.ts"
  import { moveTickedDelay } from "@/services/tickMoves.ts"
  import { type MoveTicked, type NotesViewMode, type TableEditor, useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { cardHeight, cardWidth } from "@/utils/cardSize.ts"
  import { DEFAULT_COLUMNS, DEFAULT_ROWS } from "@/utils/dashboardLayout.ts"

  const { t } = useI18n()
  const appStore = useAppStore()
  const notesStore = useNotesStore()

  // The first dashboard stands in for a choice that is unset or gone
  const dashboardId = computed({
    get: () => notesStore.currentDashboard?.id ?? null,
    set: id => {
      appStore.dashboardId = id
    }
  })

  const dashboards = computed(() => notesStore.liveDashboards.map(dashboard => ({
    title: dashboard.name,
    value: dashboard.id,
    props: { subtitle: `${dashboard.columns} × ${dashboard.rows}` }
  })))

  // The Dashboard view needs a dashboard: the first time it is chosen, one is made
  async function setView(view: NotesViewMode) {
    appStore.notesView = view
    if (view === "dashboard" && notesStore.loaded && notesStore.liveDashboards.length === 0) {
      appStore.dashboardId = await notesStore.addDashboard({ name: t("defaultName"), columns: DEFAULT_COLUMNS, rows: DEFAULT_ROWS })
    }
  }

  // An emptied field keeps the last number; what uses it takes a value out of range back into it
  function setNumber(key: "cardWidth" | "cardHeight" | "moveTickedDelay", value: number | null) {
    if (typeof value === "number" && Number.isFinite(value)) {
      appStore[key] = value
    }
  }

  const viewIcons: Record<NotesViewMode, string> = {
    card: "mdi-view-grid-outline",
    continuous: "mdi-view-agenda-outline",
    dashboard: "mdi-view-dashboard-outline"
  }

  // Vuetify hands each item's props to its list item
  const views = computed(() => (Object.keys(viewIcons) as NotesViewMode[]).map(view => ({
    title: t(`views.${view}`),
    value: view,
    props: { prependIcon: viewIcons[view] }
  })))

  const viewHint = computed(() => nativeInfo.value?.widgetsFollowView ? `${t("viewHint")}. ${t("viewHintWidgets")}` : t("viewHint"))

  const tableEditors = computed(() => (["off", "inline", "dialog"] satisfies TableEditor[]).map(editor => ({ title: t(`tableEditors.${editor}`), value: editor })))
  const moveTickedModes = computed(() => (["off", "bottom", "separator"] satisfies MoveTicked[]).map(mode => ({ title: t(`moveTickedModes.${mode}`), value: mode })))
</script>

<i18n lang="json" locale="en">
{
  "title": "This device",
  "subtitle": "Not shared with your other devices",
  "view": "Notes view",
  "viewHint": "Card shows the notes in a grid of cards that are all the same size; Continuous shows them whole, in one column; Dashboard shows them where you placed them, on screens at least 600 px wide",
  "viewHintWidgets": "The widgets show long notes whole in Continuous, and only their start otherwise",
  "views": {
    "card": "Card",
    "continuous": "Continuous",
    "dashboard": "Dashboard"
  },
  "dashboard": "Dashboard",
  "dashboardHint": "The layouts are shared by your devices; each device shows the one chosen here",
  "noDashboards": "No dashboards yet",
  "manageDashboards": "Manage dashboards",
  "defaultName": "Dashboard",
  "cardWidth": "Card width",
  "cardWidthHint": "The least width: cards widen to fill the row. Default: {n} px",
  "cardHeight": "Card height",
  "cardHeightHint": "Longer notes scroll inside their card. Default: {n} px",
  "openWithEditOnly": "Open notes only with Editor button",
  "openWithEditOnlyHint": "When off, notes have no Edit button and a click on a note opens it, except on its checkboxes, the text of its checklist entries and its other buttons",
  "tableEditor": "Table editor",
  "tableEditorHint": "Inline shows tables as grids between the lines while you edit a text note; Dedicated keeps them as text, and the Table button opens the one at the caret in a dialog. Checklists use the dialog for both. When disabled, tables are only edited as text",
  "tableEditors": {
    "off": "Disable table editor",
    "inline": "Inline table editor",
    "dialog": "Dedicated table editor"
  },
  "moveTicked": "Move ticked entries to the bottom",
  "moveTickedHint": "An entry ticked on this device moves below the others of its level, with its sub-entries; unticked, it goes back above the ticked ones. It really moves in the note, so your other devices show it there too",
  "moveTickedModes": {
    "off": "Off",
    "bottom": "On, to the end of the list",
    "separator": "On, to the next separator (---)"
  },
  "moveTickedDelay": "Wait before moving",
  "moveTickedDelayHint": "Unticking the entry in this time keeps it where it is; ticking another one of the note starts the wait again. With 0 it moves at once. Default: {n} s",
  "seconds": "s"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Ez az eszköz",
  "subtitle": "Nem kerül át a többi eszközre",
  "view": "Jegyzetek nézete",
  "viewHint": "A Kártya egyforma méretű kártyák rácsában mutatja a jegyzeteket; a Folyamatos egy oszlopban, teljes egészükben; az Irányítópult ott, ahová elhelyezte őket, legalább 600 px széles képernyőn",
  "viewHintWidgets": "A widgetek a hosszú jegyzeteket a Folyamatos nézetben egészben mutatják, egyébként csak az elejüket",
  "views": {
    "card": "Kártya",
    "continuous": "Folyamatos",
    "dashboard": "Irányítópult"
  },
  "dashboard": "Irányítópult",
  "dashboardHint": "Az elrendezések közösek az eszközein; minden eszköz az itt választottat mutatja",
  "noDashboards": "Még nincs irányítópult",
  "manageDashboards": "Irányítópultok kezelése",
  "defaultName": "Irányítópult",
  "cardWidth": "Kártyák szélessége",
  "cardWidthHint": "A legkisebb szélesség: a kártyák kiszélesednek, hogy kitöltsék a sort. Alapérték: {n} px",
  "cardHeight": "Kártyák magassága",
  "cardHeightHint": "A hosszabb jegyzetek a kártyájukon belül görgethetők. Alapérték: {n} px",
  "openWithEditOnly": "Jegyzetek megnyitása csak Szerkesztés gombbal",
  "openWithEditOnlyHint": "Kikapcsolva a jegyzeteken nincs Szerkesztés gomb, és a jegyzetre kattintás megnyitja, kivéve a jelölőnégyzeteken, a teendőlista elemeinek szövegén és a többi gombon",
  "tableEditor": "Táblázatszerkesztő",
  "tableEditorHint": "A beágyazott a szöveges jegyzet szerkesztésekor rácsként mutatja a táblázatokat a sorok között; a különálló szövegként hagyja őket, és a Táblázat gomb párbeszédablakban nyitja meg a kurzornál lévőt. Teendőlistában mindkettő a párbeszédablakot használja. Kikapcsolva a táblázatok csak szövegként szerkeszthetők",
  "tableEditors": {
    "off": "Táblázatszerkesztő kikapcsolása",
    "inline": "Beágyazott táblázatszerkesztő",
    "dialog": "Különálló táblázatszerkesztő"
  },
  "moveTicked": "Kipipált elemek áthelyezése a lista aljára",
  "moveTickedHint": "Az ezen az eszközön kipipált elem az alelemeivel együtt a vele egy szinten lévők alá kerül; ha leveszi a pipát, visszakerül a kipipáltak fölé. Az elem a jegyzetben is átkerül, ezért a többi eszközén is ott látszik",
  "moveTickedModes": {
    "off": "Ki",
    "bottom": "Be, a lista végére",
    "separator": "Be, az elválasztóig (---)"
  },
  "moveTickedDelay": "Várakozás az áthelyezés előtt",
  "moveTickedDelayHint": "Ha ennyi időn belül leveszi a pipát, az elem a helyén marad; a jegyzet egy másik elemének kipipálása újrakezdi a várakozást. 0 esetén azonnal átkerül. Alapérték: {n} mp",
  "seconds": "mp"
}
</i18n>
