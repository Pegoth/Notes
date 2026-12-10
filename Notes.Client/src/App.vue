<template>
  <v-app class="app-shell">
    <Menu />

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
  </v-app>
</template>

<script lang="ts" setup>
  import { useTheme } from "vuetify/framework"
  import { useAppStore } from "@/stores/app.ts"

  const { t } = useI18n()
  const appStore = useAppStore()
  const theme = useTheme()

  // Initialize settings
  theme.change(appStore.theme)
</script>
