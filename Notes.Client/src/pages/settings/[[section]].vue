<template>
  <PageTitle :title="routeSection ? t(`sections.${routeSection}`) : t('pages./settings')" />

  <div class="page">
    <div ref="scroller" class="overflow-y-auto">
      <!-- The sections beside the open one, or on narrow screens one at a time: first the list, then a section -->
      <div v-if="!smAndDown" class="settings settings--wide d-flex align-start ga-4 mx-auto pa-4">
        <v-list :aria-label="t('pages./settings')" class="settings__list pa-0" nav>
          <v-list-item
            v-for="item in sections"
            :key="item.id"
            :active="item.id === section"
            color="primary"
            link
            :prepend-icon="item.icon"
            :title="t(`sections.${item.id}`)"
            :to="`/settings/${item.id}`"
          />
        </v-list>

        <div class="settings__section">
          <SettingsSection v-if="section" :key="section" :section="section" />
        </div>
      </div>

      <div v-else-if="section" class="settings">
        <v-btn
          class="mt-2 ms-2"
          prepend-icon="mdi-arrow-left"
          :text="t('pages./settings')"
          variant="text"
          @click="backToList"
        />

        <SettingsSection :key="section" class="px-4 pt-2 pb-4" :section="section" />
      </div>

      <v-list v-else :aria-label="t('pages./settings')" lines="two">
        <v-list-item
          v-for="item in sections"
          :key="item.id"
          append-icon="mdi-chevron-right"
          link
          :prepend-icon="item.icon"
          :subtitle="subtitles[item.id]"
          :title="t(`sections.${item.id}`)"
          :to="`/settings/${item.id}`"
        />
      </v-list>
    </div>
  </div>
</template>

<script setup lang="ts">
  import { useDisplay } from "vuetify/framework"
  import { useLastSyncAt } from "@/composables/useLastSyncAt.ts"
  import { useApi } from "@/services/api.ts"
  import { isNativeApp } from "@/services/native.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { isSettingsSection, type SettingsSectionId, settingsSections } from "@/utils/settingsSections.ts"

  const { t, d } = useI18n()
  const { connectionsApi } = useApi()
  const { smAndDown } = useDisplay()
  const route = useRoute("/settings/[[section]]")
  const router = useRouter()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  const sessionStore = useSessionStore()
  const lastSyncAt = useLastSyncAt()
  const scroller = useTemplateRef<HTMLElement>("scroller")

  const routeSection = computed(() => {
    const value = route.params.section
    return isSettingsSection(value) ? value : undefined
  })

  // Wide screens always show a section, so /settings opens the first one there
  const section = computed(() => routeSection.value ?? (smAndDown.value ? undefined : settingsSections[0]!.id))

  // Connected apps is listed only where the server has the feature, or while its address is open
  const sections = computed(() => settingsSections.filter(s => s.id !== "connections" || appStore.connectionsEnabled || section.value === s.id))

  const subtitles = computed<Record<SettingsSectionId, string>>(() => ({
    groups: t("groupCount", notesStore.liveGroups.length),
    dashboards: t("dashboardCount", notesStore.liveDashboards.length),
    sharing: t("sharingText"),
    device: isNativeApp ? t("deviceTextApp") : t("deviceText"),
    account: sessionStore.userName ?? "",
    connections: t("connectionsText"),
    sync: lastSyncAt.value ? t("lastSync", { date: d(lastSyncAt.value, "shortDateTime") }) : t("neverSynced"),
    about: t("version", { version: String(import.meta.env.VITE_APP_VERSION) })
  }))

  // An unknown section goes to the list
  watch(() => route.params.section, value => {
    if (value && !isSettingsSection(value)) {
      void router.replace("/settings")
    }
  }, { immediate: true })

  watch(section, () => scroller.value?.scrollTo(0, 0))

  // Goes back when the list is the previous page, so the Back button doesn't return to the section afterwards
  function backToList() {
    if (router.options.history.state.back === "/settings") {
      router.back()
    } else {
      void router.replace("/settings")
    }
  }

  // The last answer is kept, so the list doesn't change under the pointer; the section itself asks on its own
  onMounted(async() => {
    if (section.value === "connections") return

    try {
      const response = await connectionsApi.list()
      appStore.connectionsEnabled = response.enabled
    } catch {
      // Offline, or already reported
    }
  })
</script>

<style scoped>
  /* The rows of the list and the cards wrap on phones instead of being cut */
  .page :deep(.v-list-item-title) {
    white-space: normal;
  }

  .page :deep(.v-list-item-subtitle) {
    -webkit-line-clamp: none;
  }

  .settings--wide {
    max-width: 1240px;
  }

  /* Stays in view while a long section scrolls */
  .settings__list {
    background: transparent;
    flex: 0 0 272px;
    position: sticky;
    top: 16px;
  }

  .settings__section {
    flex: 1 1 0;
    min-width: 0;
  }
</style>

<i18n lang="json" locale="en">
{
  "sections": {
    "groups": "Groups",
    "dashboards": "Dashboards",
    "sharing": "Sharing",
    "device": "This device",
    "account": "Account",
    "connections": "Connected apps",
    "sync": "Sync",
    "about": "About"
  },
  "groupCount": "No groups yet | 1 group | {n} groups",
  "dashboardCount": "No dashboards yet | 1 dashboard | {n} dashboards",
  "sharingText": "Notes you share, ignored users",
  "deviceText": "Notes view, opening notes",
  "deviceTextApp": "Notes view, opening notes, widgets",
  "connectionsText": "AI apps that can use your notes",
  "lastSync": "Last synced {date}",
  "neverSynced": "Not synced yet",
  "version": "Version {version}"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "sections": {
    "groups": "Csoportok",
    "dashboards": "Irányítópultok",
    "sharing": "Megosztás",
    "device": "Ez az eszköz",
    "account": "Fiók",
    "connections": "Csatlakoztatott alkalmazások",
    "sync": "Szinkronizálás",
    "about": "Névjegy"
  },
  "groupCount": "Még nincsenek csoportok | 1 csoport | {n} csoport",
  "dashboardCount": "Még nincs irányítópult | 1 irányítópult | {n} irányítópult",
  "sharingText": "Megosztott jegyzetei, mellőzött felhasználók",
  "deviceText": "Jegyzetek nézete és megnyitása",
  "deviceTextApp": "Jegyzetek nézete és megnyitása, widgetek",
  "connectionsText": "AI alkalmazások, amelyek használhatják a jegyzeteit",
  "lastSync": "Utoljára szinkronizálva: {date}",
  "neverSynced": "Még nem volt szinkronizálás",
  "version": "Verzió: {version}"
}
</i18n>
