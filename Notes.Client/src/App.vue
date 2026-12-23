<template>
  <v-app class="app-shell">
    <!-- Public pages (the login page) have no drawer and no account menu -->
    <Menu :has-account="!route.meta.public" :has-drawer="!route.meta.public" />

    <v-main class="app-main">
      <router-view v-slot="{ Component }">
        <template v-if="Component">
          <Suspense>
            <component :is="Component" />

            <template #fallback>
              {{ t("loading") }}
            </template>
          </Suspense>
        </template>
      </router-view>
    </v-main>

    <AlertHolder />
    <ReauthDialog />
    <ReloadPrompt />
  </v-app>
</template>

<script lang="ts" setup>
  import { useLocale, useTheme } from "vuetify/framework"
  import i18n from "@/plugins/i18n.ts"
  import { refreshSession } from "@/services/api.ts"
  import { confirmErase } from "@/services/erase.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { useSyncStore } from "@/stores/sync.ts"

  const { t } = useI18n()
  const appStore = useAppStore()
  const sessionStore = useSessionStore()
  const syncStore = useSyncStore()
  const theme = useTheme()
  const locale = useLocale()
  const route = useRoute()
  const router = useRouter()

  // Initialize settings
  theme.change(appStore.theme)
  watch(() => appStore.locale, newLocale => {
    if (newLocale) {
      document.documentElement.lang = newLocale
      locale.current.value = newLocale
      i18n.global.locale.value = newLocale
    }
  }, { immediate: true })

  // Online, the server refreshes the cached identity; offline, the cached one is used
  router.isReady().then(refreshSession)

  // An earlier page that was erased and couldn't tell the server
  void confirmErase()

  // The signed-in user's local data syncs while the session lasts. When it ends (401), the data stays on the device.
  watch(() => sessionStore.userId, userId => {
    if (userId === undefined) {
      syncStore.stop()
    } else {
      void syncStore.start(userId)
    }
  }, { immediate: true })
</script>
