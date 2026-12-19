<template>
  <v-card id="sessions" prepend-icon="mdi-devices" :subtitle="t('subtitle')" :title="t('title')">
    <v-progress-linear v-if="loading" indeterminate />

    <v-card-text v-if="failed" class="d-flex align-center ga-2">
      {{ t("loadFailed") }}
      <v-btn prepend-icon="mdi-refresh" :text="t('retry')" variant="text" @click="load" />
    </v-card-text>

    <v-list v-else-if="sessions" lines="two">
      <v-list-item
        v-for="session in orderedSessions"
        :key="session.id"
        :class="{ 'ms-8': session.parentSessionId }"
        :prepend-icon="kindIcons[session.kind]"
      >
        <v-list-item-title class="d-flex align-center ga-2">
          <span class="text-truncate">{{ getName(session) }}</span>

          <v-chip
            v-if="session.isCurrent"
            class="flex-shrink-0"
            color="primary"
            size="x-small"
            :text="t('current')"
          />
        </v-list-item-title>

        <v-list-item-subtitle>{{ getDetails(session) }}</v-list-item-subtitle>

        <template #append>
          <ConfirmDialog
            confirm-icon="mdi-logout"
            :confirm-text="t('revoke')"
            :title="t('revoke')"
            @confirm="revoke(session)"
          >
            <template #activator="{ props: confirmProps }">
              <Tooltip location="left" :text="t('revoke')">
                <template #activator="{ props: tooltipProps }">
                  <v-btn
                    :aria-label="t('revoke')"
                    icon="mdi-logout"
                    variant="text"
                    v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                  />
                </template>
              </Tooltip>
            </template>

            {{ session.isCurrent ? t("revokeCurrentMessage") : t("revokeMessage", { name: getName(session) }) }}
          </ConfirmDialog>
        </template>
      </v-list-item>
    </v-list>

    <v-divider />

    <v-card-actions>
      <v-spacer />

      <ConfirmDialog
        confirm-icon="mdi-logout-variant"
        :confirm-text="t('logoutEverywhere')"
        :title="t('logoutEverywhere')"
        @confirm="logoutEverywhere"
      >
        <template #activator="{ props }">
          <v-btn color="error" prepend-icon="mdi-logout-variant" :text="t('logoutEverywhere')" v-bind="props" />
        </template>

        {{ t("logoutEverywhereMessage") }}
      </ConfirmDialog>
    </v-card-actions>
  </v-card>
</template>

<script setup lang="ts">
  import type { SessionData, SessionKind } from "@/models/api.ts"
  import { mergeProps } from "vue"
  import { addAlert } from "@/services/alert.ts"
  import { endSession, useApi } from "@/services/api.ts"
  import { describeUserAgent } from "@/utils/userAgent.ts"

  const { t, d } = useI18n()
  const { accountApi } = useApi()
  const sessions = ref<SessionData[]>()
  const loading = ref(false)
  const failed = ref(false)

  const kindIcons: Record<SessionKind, string> = {
    Web: "mdi-web",
    App: "mdi-cellphone",
    Device: "mdi-widgets-outline",
    // Listed under Connected apps instead
    Connector: "mdi-connection"
  }

  // Most recently used first, with each app's widget session right below the app
  const orderedSessions = computed(() => {
    const list = sessions.value ?? []
    const ids = new Set(list.map(s => s.id))

    return list
      .filter(s => !s.parentSessionId || !ids.has(s.parentSessionId))
      .flatMap(parent => [parent, ...list.filter(s => s.parentSessionId === parent.id)])
  })

  function getName(session: SessionData) {
    if (session.kind === "Device") {
      return t("kinds.Device")
    }

    return session.deviceName ?? describeUserAgent(session.userAgent) ?? t(`kinds.${session.kind}`)
  }

  function getDetails(session: SessionData) {
    const lastSeen = t("lastSeen", { date: d(new Date(session.lastSeenAt), "shortDateTime") })
    return session.ipAddress ? `${lastSeen} · ${session.ipAddress}` : lastSeen
  }

  async function load() {
    loading.value = true
    try {
      sessions.value = await accountApi.sessions()
      failed.value = false
    } catch {
      failed.value = true
    } finally {
      loading.value = false
    }
  }

  async function revoke(session: SessionData) {
    await accountApi.revokeSession(session.id)

    if (session.isCurrent) {
      await endSession()
      return
    }

    // Its widget session went with it
    sessions.value = sessions.value?.filter(s => s.id !== session.id && s.parentSessionId !== session.id)
    addAlert({ type: "success", message: t("revoked") })
  }

  async function logoutEverywhere() {
    await accountApi.logoutEverywhere()
    await endSession()
  }

  onMounted(load)
</script>

<i18n lang="json" locale="en">
{
  "title": "Sessions",
  "subtitle": "Where you are logged in",
  "loadFailed": "The sessions couldn't be loaded.",
  "current": "This device",
  "lastSeen": "Last seen {date}",
  "kinds": {
    "Web": "Browser",
    "App": "Android app",
    "Device": "Home screen widget",
    "Connector": "Connected app"
  },
  "revoke": "Log out this session",
  "revokeMessage": "Log out {name}?",
  "revokeCurrentMessage": "This is the session you are using now, so you will have to log in again.",
  "revoked": "Session logged out.",
  "logoutEverywhere": "Log out everywhere",
  "logoutEverywhereMessage": "Log out every session, including this one? Widgets stop updating until the app logs in again."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Munkamenetek",
  "subtitle": "Ahol be van jelentkezve",
  "loadFailed": "Nem sikerült betölteni a munkameneteket.",
  "current": "Ez az eszköz",
  "lastSeen": "Utoljára aktív: {date}",
  "kinds": {
    "Web": "Böngésző",
    "App": "Android alkalmazás",
    "Device": "Kezdőképernyő-modul",
    "Connector": "Csatlakoztatott alkalmazás"
  },
  "revoke": "Munkamenet kijelentkeztetése",
  "revokeMessage": "Kijelentkezteti ezt a munkamenetet: {name}?",
  "revokeCurrentMessage": "Ezt a munkamenetet használja most, ezért újra be kell jelentkeznie.",
  "revoked": "A munkamenet kijelentkeztetve.",
  "logoutEverywhere": "Kijelentkezés mindenhol",
  "logoutEverywhereMessage": "Kijelentkezteti az összes munkamenetet, ezt is beleértve? A modulok addig nem frissülnek, amíg az alkalmazás újra be nem jelentkezik."
}
</i18n>
