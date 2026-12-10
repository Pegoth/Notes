<template>
  <v-menu location="bottom end">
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
</template>

<script setup lang="ts">
  import { useIntervalFn, useNow } from "@vueuse/core"
  import { endSession, useApi } from "@/services/api.ts"
  import { useSessionStore } from "@/stores/session.ts"

  const { t } = useI18n()
  const { authApi } = useApi()
  const sessionStore = useSessionStore()
  const now = useNow({ scheduler: callback => useIntervalFn(callback, 5000) })
  const loggingOut = ref(false)

  // Admin actions ask for the password again once this runs out
  const isFresh = computed(() => !!sessionStore.freshUntil && Date.parse(sessionStore.freshUntil) > now.value.getTime())

  async function logout() {
    loggingOut.value = true
    try {
      await authApi.logout()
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
  "logout": "Log out"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "account": "Fiók",
  "signedInAs": "Bejelentkezve: {name}",
  "passwordNeeded": "Jelszót fog kérni",
  "logout": "Kijelentkezés"
}
</i18n>
