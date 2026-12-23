<template>
  <v-app class="app-shell">
    <!-- Public pages (the login page) have no drawer, and an account menu only for who is logged in on a sharing link's page -->
    <Menu v-if="!meta.standalone" :has-account="!meta.public || (sessionStore.isLoggedIn && route.path === '/share')" :has-drawer="!meta.public" />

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
  import { getVisitorSettings } from "@/utils/visitor.ts"

  const { t } = useI18n()
  const appStore = useAppStore()
  const sessionStore = useSessionStore()
  const syncStore = useSyncStore()
  const theme = useTheme()
  const locale = useLocale()
  const route = useRoute()
  const router = useRouter()

  // The first page is known before the router has loaded it, so nothing shows that doesn't belong to it
  const meta = computed(() => route.matched.length > 0 ? route.meta : router.resolve(location.pathname).meta)

  // Initialize settings
  const visitor = meta.value.standalone ? getVisitorSettings() : undefined
  theme.change(visitor?.theme ?? appStore.theme)
  watch(() => visitor?.locale ?? appStore.locale, newLocale => {
    if (newLocale) {
      document.documentElement.lang = newLocale
      locale.current.value = newLocale
      i18n.global.locale.value = newLocale
    }
  }, { immediate: true })

  // Online, the server refreshes the cached identity; offline, the cached one is used
  router.isReady().then(() => meta.value.standalone ? undefined : refreshSession())

  // An earlier page that was erased and couldn't tell the server
  void confirmErase()

  // The signed-in user's local data syncs while the session lasts. When it ends (401), the data stays on the device.
  watch(() => meta.value.standalone ? undefined : sessionStore.userId, userId => {
    if (userId === undefined) {
      syncStore.stop()
    } else {
      void syncStore.start(userId)
    }
  }, { immediate: true })
</script>
