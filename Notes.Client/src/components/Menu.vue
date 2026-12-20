<template>
  <v-app-bar color="primary" elevation="0">
    <template v-if="hasDrawer" #prepend>
      <v-app-bar-nav-icon density="default" @click="appStore.isDrawerOpen = !appStore.isDrawerOpen" />
    </template>

    <template #append>
      <SyncStatus v-if="hasAccount" />

      <v-select
        v-model="appStore.locale"
        density="default"
        item-title="text"
        item-value="value"
        :items="languages"
        prepend-inner-icon="mdi-earth"
        variant="underlined"
      />

      <DarkModeToggle />
      <UserMenu v-if="hasAccount" />
    </template>
  </v-app-bar>

  <v-navigation-drawer v-if="hasDrawer" v-model="appStore.isDrawerOpen" elevation="0">
    <!-- The default "list" open strategy closes every group when a link item becomes active, so "multiple" keeps the persisted state -->
    <v-list
      v-model:opened="appStore.openedMenuGroups"
      class="d-flex flex-column h-100"
      nav
      open-strategy="multiple"
    >
      <v-list-item link prepend-icon="mdi-note-multiple-outline" :title="t('pages./')" to="/" />

      <v-list-group value="groups">
        <template #activator="{ props: activatorProps }">
          <v-list-item v-bind="activatorProps" prepend-icon="mdi-folder-multiple-outline" :title="t('pages./groups')" />
        </template>

        <v-list-item
          v-for="group in groups"
          :key="group.id"
          class="menu__group"
          link
          prepend-icon="mdi-folder-outline"
          :title="group.name"
          :to="`/groups/${group.id}`"
        >
          <template v-if="group.hiddenFromHome" #append>
            <Tooltip location="end" :text="t('hidden')">
              <template #activator="{ props: tooltipProps }">
                <v-icon class="menu__hidden-icon" icon="mdi-eye-off-outline" v-bind="tooltipProps" />
              </template>
            </Tooltip>
          </template>
        </v-list-item>

        <v-list-item v-if="groups.length === 0" disabled :title="t('noGroups')" />
      </v-list-group>

      <v-spacer />
      <v-divider />
      <v-list-item link prepend-icon="mdi-history" :title="t('pages./history')" to="/history" />

      <v-list-item
        :active="route.name === '/settings/[[section]]'"
        link
        prepend-icon="mdi-cog-outline"
        :title="t('pages./settings')"
        to="/settings"
      />
    </v-list>
  </v-navigation-drawer>
</template>

<script setup lang="ts">
  import { useLocale } from "vuetify/framework"
  import i18n, { supportedLanguages } from "@/plugins/i18n.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"

  withDefaults(defineProps<{
    hasDrawer?: boolean
    hasAccount?: boolean
  }>(), {
    hasDrawer: true,
    hasAccount: true
  })

  const { t } = useI18n()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  const route = useRoute()
  const locale = useLocale()
  const languages = supportedLanguages.map(l => ({ value: l, text: t("language", 1, { locale: l }) }))

  // Sorted by name
  const groups = computed(() => notesStore.liveGroups)

  watch(() => appStore.locale, newLocale => {
    if (newLocale) {
      document.documentElement.lang = newLocale
      locale.current.value = newLocale
      i18n.global.locale.value = newLocale
    }
  }, { immediate: true })
</script>

<style scoped>
  /* Vuetify spaces and dims only an icon directly in the item's append area, and on mobile Tooltip wraps it in a div */
  .menu__group :deep(.v-list-item__append .v-list-item__spacer) {
    width: var(--v-list-prepend-gap, 32px);
  }

  .menu__hidden-icon {
    opacity: var(--v-medium-emphasis-opacity);
  }

  .v-list-item--active .menu__hidden-icon {
    opacity: 1;
  }
</style>

<i18n lang="json" locale="en">
{
  "language": "English",
  "noGroups": "No groups yet",
  "hidden": "Not on the home page"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "language": "Magyar",
  "noGroups": "Még nincsenek csoportok",
  "hidden": "Nem látszik a kezdőlapon"
}
</i18n>
