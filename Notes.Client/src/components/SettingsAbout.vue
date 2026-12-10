<template>
  <v-card id="about" prepend-icon="mdi-information-outline" :title="t('title')">
    <v-list>
      <v-list-item prepend-icon="mdi-server" :subtitle="serverText" :title="t('server')" />
      <v-list-item prepend-icon="mdi-application-outline" :subtitle="clientText" :title="t('client')" />
    </v-list>
  </v-card>
</template>

<script setup lang="ts">
  import type { InfoResponse } from "@/models/api.ts"
  import { PROTOCOL_VERSION, useApi } from "@/services/api.ts"

  const { t, d } = useI18n()
  const { infoApi } = useApi()
  const info = ref<InfoResponse>()
  const failed = ref(false)

  const serverText = computed(() => {
    if (info.value) {
      return t("serverValue", { version: info.value.version, protocol: info.value.protocolVersion, min: info.value.minProtocolVersion })
    }

    return failed.value ? t("unavailable") : t("loading")
  })

  const clientText = computed(() => t("clientValue", {
    version: String(import.meta.env.VITE_APP_VERSION),
    protocol: PROTOCOL_VERSION,
    built: d(new Date(String(import.meta.env.VITE_BUILD_TIME)), "shortDateTime")
  }))

  onMounted(async() => {
    try {
      info.value = await infoApi.get()
    } catch {
      failed.value = true
    }
  })
</script>

<i18n lang="json" locale="en">
{
  "title": "About",
  "server": "Server",
  "serverValue": "Version {version} · protocol {protocol} (oldest supported: {min})",
  "unavailable": "Not reachable",
  "client": "This app",
  "clientValue": "Version {version} · protocol {protocol} · built {built}"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Névjegy",
  "server": "Szerver",
  "serverValue": "Verzió: {version} · protokoll: {protocol} (legrégebbi támogatott: {min})",
  "unavailable": "Nem érhető el",
  "client": "Ez az alkalmazás",
  "clientValue": "Verzió: {version} · protokoll: {protocol} · készült: {built}"
}
</i18n>
