<template>
  <!-- The scrim takes the click that closes the menu (see NotificationBell) -->
  <v-menu location="bottom end" scrim="transparent">
    <template #activator="{ props }">
      <v-btn :aria-label="t('account')" icon="mdi-account" v-bind="props" />
    </template>

    <v-list>
      <v-list-item prepend-icon="mdi-account-circle-outline" :title="t('signedInAs', { name: sessionStore.userName })" />

      <v-divider />

      <v-list-item
        v-if="sessionStore.isAdmin"
        :base-color="isFresh ? undefined : 'error'"
        prepend-icon="mdi-shield-account-outline"
        :subtitle="isFresh ? undefined : t('passwordNeeded')"
        :title="t('pages./admin')"
        to="/admin"
      />

      <v-list-item :disabled="loggingOut" prepend-icon="mdi-logout" :title="t('logout')" @click="logout" />
    </v-list>
  </v-menu>

  <!-- Logging out deletes the local data, including what didn't reach the server -->
  <v-dialog v-model="unsyncedDialog" max-width="100%" width="600px">
    <v-card>
      <v-toolbar :title="t('unsyncedTitle')">
        <template #append>
          <v-btn :aria-label="t('close')" flat icon="mdi-close" @click="unsyncedDialog = false" />
        </template>
      </v-toolbar>

      <v-card-text>{{ t("unsyncedText", unsyncedCount) }}</v-card-text>

      <v-card-actions>
        <v-spacer />
        <v-btn :text="t('cancel')" variant="plain" @click="unsyncedDialog = false" />

        <v-btn
          color="error"
          prepend-icon="mdi-logout"
          :text="t('logoutAnyway')"
          variant="tonal"
          @click="unsyncedDialog = false; finishLogout()"
        />
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import { useIntervalFn, useNow } from "@vueuse/core"
  import { endSession, useApi } from "@/services/api.ts"
  import { clearNativeDeviceToken } from "@/services/native.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { useSyncStore } from "@/stores/sync.ts"

  const { t } = useI18n()
  const { authApi } = useApi()
  const sessionStore = useSessionStore()
  const syncStore = useSyncStore()
  const now = useNow({ scheduler: callback => useIntervalFn(callback, 5000) })
  const loggingOut = ref(false)
  const unsyncedDialog = ref(false)
  const unsyncedCount = ref(0)

  // Admin actions ask for the password again once this runs out
  const isFresh = computed(() => !!sessionStore.freshUntil && Date.parse(sessionStore.freshUntil) > now.value.getTime())

  // One last sync first; changes that still didn't reach the server need a confirmation
  async function logout() {
    loggingOut.value = true
    try {
      unsyncedCount.value = await syncStore.finalSync()
    } finally {
      loggingOut.value = false
    }

    if (unsyncedCount.value > 0) {
      unsyncedDialog.value = true
    } else {
      await finishLogout()
    }
  }

  async function finishLogout() {
    loggingOut.value = true
    try {
      await authApi.logout()
      await syncStore.deleteLocalData()
      // The widgets' device session ended with this session; the app also clears the widgets
      clearNativeDeviceToken()
      await endSession()
    } finally {
      loggingOut.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "account": "Account",
  "signedInAs": "Signed in as {name}",
  "passwordNeeded": "Asks for your password",
  "logout": "Log out",
  "unsyncedTitle": "Unsynced changes",
  "unsyncedText": "1 change hasn't reached the server yet. Logging out deletes it from this device. | {n} changes haven't reached the server yet. Logging out deletes them from this device.",
  "logoutAnyway": "Log out anyway"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "account": "Fiók",
  "signedInAs": "Bejelentkezve: {name}",
  "passwordNeeded": "Jelszót fog kérni",
  "logout": "Kijelentkezés",
  "unsyncedTitle": "Nem szinkronizált módosítások",
  "unsyncedText": "{n} módosítás még nem jutott el a szerverre. A kijelentkezés törli ezt az eszközről. | {n} módosítás még nem jutott el a szerverre. A kijelentkezés törli ezeket az eszközről.",
  "logoutAnyway": "Kijelentkezés mégis"
}
</i18n>
