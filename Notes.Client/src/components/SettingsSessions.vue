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
        <v-list-item-title class="d-flex flex-wrap align-center gc-2">
          <span>{{ getName(session) }}</span>

          <v-chip
            v-if="session.isCurrent"
            class="flex-shrink-0"
            color="primary"
            size="x-small"
            :text="t('current')"
          />

          <v-chip
            v-if="session.eraseRequestedAt"
            class="flex-shrink-0"
            color="error"
            size="x-small"
            :text="t('waiting')"
          />
        </v-list-item-title>

        <v-list-item-subtitle>{{ getDetails(session) }}</v-list-item-subtitle>

        <template #append>
          <ConfirmDialog
            v-if="session.eraseRequestedAt"
            confirm-icon="mdi-close-circle-outline"
            :confirm-text="t('stopWaiting')"
            :title="t('stopWaiting')"
            @confirm="stopWaiting(session)"
          >
            <template #activator="{ props: confirmProps }">
              <Tooltip location="left" :text="t('stopWaiting')">
                <template #activator="{ props: tooltipProps }">
                  <v-btn
                    :aria-label="t('stopWaiting')"
                    icon="mdi-close-circle-outline"
                    variant="text"
                    v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                  />
                </template>
              </Tooltip>
            </template>

            {{ t("stopWaitingMessage", { name: getName(session) }) }}
          </ConfirmDialog>

          <ConfirmDialog
            v-else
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
            <EraseDeviceOption v-if="canErase(session)" v-model="eraseNotes" />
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

  const emits = defineEmits<{
    (e: "passkeys-changed"): void
  }>()

  const { t, d } = useI18n()
  const { accountApi } = useApi()
  const sessions = ref<SessionData[]>()
  const loading = ref(false)
  const failed = ref(false)
  // The checkbox of the open logout dialog
  const eraseNotes = ref(false)

  const kindIcons: Record<SessionKind, string> = {
    Web: "mdi-web",
    App: "mdi-cellphone",
    Device: "mdi-widgets-outline",
    // Listed under Connected apps instead
    Connector: "mdi-connection"
  }

  // Most recently used first, with each app's widget session right below the app. A device waiting to be erased is one row, because its widget is logged out too.
  const orderedSessions = computed(() => {
    const list = sessions.value ?? []
    const ids = new Set(list.map(s => s.id))

    return list
      .filter(s => !s.parentSessionId || !ids.has(s.parentSessionId))
      .flatMap(parent => [parent, ...list.filter(s => s.parentSessionId === parent.id && !parent.eraseRequestedAt)])
  })

  function getName(session: SessionData) {
    if (session.kind === "Device") {
      return t("kinds.Device")
    }

    return session.deviceName ?? describeUserAgent(session.userAgent) ?? t(`kinds.${session.kind}`)
  }

  // This device deletes its notes when it logs out, and a widget's session has none
  function canErase(session: SessionData) {
    return !session.isCurrent && session.kind !== "Device"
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
    const erase = eraseNotes.value && canErase(session)
    await accountApi.revokeSession(session.id, erase)

    if (erase) {
      addAlert({ type: "success", message: t("eraseRequested", { name: getName(session) }) })
      emits("passkeys-changed")
      await load()
      return
    }

    if (session.isCurrent) {
      await endSession()
      return
    }

    remove(session)
    addAlert({ type: "success", message: t("revoked") })
  }

  async function stopWaiting(session: SessionData) {
    await accountApi.revokeSession(session.id)
    remove(session)
  }

  // Its widget session went with it
  function remove(session: SessionData) {
    sessions.value = sessions.value?.filter(s => s.id !== session.id && s.parentSessionId !== session.id)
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
  "waiting": "Waiting to be erased",
  "eraseRequested": "{name} is logged out. Its notes will be deleted the next time it is online.",
  "stopWaiting": "Stop waiting for this device",
  "stopWaitingMessage": "Stop waiting for {name}? It stays logged out, but the notes on it won't be deleted.",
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
  "waiting": "Törlésre vár",
  "eraseRequested": "{name} kijelentkeztetve. A jegyzetei törlődnek, amikor legközelebb online lesz.",
  "stopWaiting": "Várakozás befejezése erre az eszközre",
  "stopWaitingMessage": "Ne várjon tovább erre: {name}? Kijelentkeztetve marad, de a rajta tárolt jegyzetek nem törlődnek.",
  "logoutEverywhere": "Kijelentkezés mindenhol",
  "logoutEverywhereMessage": "Kijelentkezteti az összes munkamenetet, ezt is beleértve? A modulok addig nem frissülnek, amíg az alkalmazás újra be nem jelentkezik."
}
</i18n>
