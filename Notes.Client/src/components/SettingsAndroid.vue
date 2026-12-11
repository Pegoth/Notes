<template>
  <v-card id="android" prepend-icon="mdi-cellphone" :title="t('title')">
    <v-list>
      <v-list-item prepend-icon="mdi-server-network" :subtitle="serverUrl" :title="t('server')" />
      <v-list-item prepend-icon="mdi-application-outline" :subtitle="appText" :title="t('app')" />
    </v-list>

    <v-card-text>
      <v-select
        :disabled="!nativeInfo"
        :hint="t('widgetRefreshHint')"
        :items="refreshItems"
        :label="t('widgetRefresh')"
        :model-value="nativeInfo?.widgetRefreshMinutes"
        persistent-hint
        prepend-inner-icon="mdi-widgets-outline"
        variant="outlined"
        @update:model-value="setWidgetRefresh"
      />
    </v-card-text>

    <v-card-actions>
      <v-spacer />

      <!-- The address is checked and saved natively, because changing it reloads this page from the new server -->
      <v-btn
        color="primary"
        prepend-icon="mdi-pencil-outline"
        :text="t('changeServer')"
        variant="tonal"
        @click="openNativeSettings"
      />
    </v-card-actions>
  </v-card>
</template>

<script setup lang="ts">
  import { nativeInfo, openNativeSettings, setWidgetRefresh, WIDGET_REFRESH_CHOICES } from "@/services/native.ts"

  const { t } = useI18n()

  const serverUrl = location.origin
  const appText = computed(() => nativeInfo.value
    ? t("appValue", { version: nativeInfo.value.appVersion, device: nativeInfo.value.deviceName })
    : t("loading"))

  const refreshItems = computed(() => WIDGET_REFRESH_CHOICES.map(minutes => ({
    value: minutes,
    title: refreshText(minutes)
  })))

  function refreshText(minutes: number) {
    if (minutes === 0) {
      return t("refreshOff")
    }

    return minutes < 60 ? t("minutes", { n: minutes }) : t("hours", minutes / 60)
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Android app",
  "server": "Server",
  "app": "App",
  "appValue": "Version {version} · {device}",
  "widgetRefresh": "Widget refresh",
  "widgetRefreshHint": "How often the home-screen widgets check the server",
  "refreshOff": "Off",
  "minutes": "Every {n} minutes",
  "hours": "Every hour | Every {n} hours",
  "changeServer": "Change server"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Android alkalmazás",
  "server": "Szerver",
  "app": "Alkalmazás",
  "appValue": "Verzió: {version} · {device}",
  "widgetRefresh": "Widgetek frissítése",
  "widgetRefreshHint": "Milyen gyakran nézik meg a kezdőképernyő widgetjei a szervert",
  "refreshOff": "Ki",
  "minutes": "{n} percenként",
  "hours": "Óránként | {n} óránként",
  "changeServer": "Szerver módosítása"
}
</i18n>
