<template>
  <PageTitle :title="t('pages./login')" />

  <div class="page align-center justify-center overflow-y-auto pa-4">
    <v-card class="w-100" max-width="400" prepend-icon="mdi-note-multiple-outline" :title="t('title')">
      <v-form @submit.prevent="login">
        <v-card-text>
          <template v-if="needsCode">
            <p class="mb-4">{{ t("enterCode") }}</p>
            <TwoFactorCodeField v-model="code" allow-recovery autofocus />
          </template>

          <template v-else>
            <UserNameField v-model="username" autofocus />
            <PasswordField v-model="password" autocomplete="current-password" />
          </template>
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-btn
            v-if="needsCode"
            :disabled="loggingIn"
            :text="t('back')"
            variant="plain"
            @click="needsCode = false"
          />

          <v-spacer />

          <v-btn
            color="primary"
            :loading="loggingIn"
            prepend-icon="mdi-login"
            :text="t('login')"
            type="submit"
            variant="tonal"
          />
        </v-card-actions>
      </v-form>
    </v-card>
  </div>
</template>

<script setup lang="ts">
  import type { SubmitEventPromise } from "vuetify"
  import { getLoginRedirect } from "@/router"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { confirmErase } from "@/services/erase.ts"
  import { getNativeInfo, isNativeApp, notifyLoggedIn } from "@/services/native.ts"
  import { requestPersistentStorage } from "@/services/storage.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { useSyncStore } from "@/stores/sync.ts"

  definePage({
    meta: { public: true }
  })

  const { t } = useI18n()
  const { authApi } = useApi()
  const sessionStore = useSessionStore()
  const syncStore = useSyncStore()
  const route = useRoute()
  const router = useRouter()
  const username = ref("")
  const password = ref("")
  const code = ref("")
  // The password was right, and the user has two-factor authentication
  const needsCode = ref(false)
  const loggingIn = ref(false)

  async function login(event: SubmitEventPromise) {
    if (loggingIn.value || !(await event).valid) return

    loggingIn.value = true
    try {
      // The login replaces the cookie that an erase is confirmed with
      await confirmErase()
      // Inside the Android app the session is an App session, named after the device
      const native = await getNativeInfo()
      const me = await authApi.login({
        userName: username.value,
        password: password.value,
        code: needsCode.value ? code.value : undefined,
        kind: isNativeApp ? "App" : "Web",
        deviceName: native?.deviceName
      })
      sessionStore.set(me)
      notifyLoggedIn()
      // Not awaited: Firefox asks the user, which mustn't hold up the login
      void requestPersistentStorage()
      // The first sync fills the local data before the notes are shown; a failure is retried in the background
      await syncStore.start(me.userId)
      await router.replace(getLoginRedirect(route.query.redirect))
    } catch(error) {
      if (!(error instanceof ApiError) || error.code !== "TwoFactorRequired") throw error

      code.value = ""
      needsCode.value = true
    } finally {
      loggingIn.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Notes",
  "login": "Log in",
  "enterCode": "Your account has two-factor authentication. Enter a code to log in."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Jegyzetek",
  "login": "Bejelentkezés",
  "enterCode": "A fiókja kétlépcsős azonosítást használ. A bejelentkezéshez adjon meg egy kódot."
}
</i18n>
