<template>
  <PageTitle :title="t('pages./login')" />

  <div class="page align-center justify-center overflow-y-auto pa-4">
    <v-card class="w-100" max-width="400" prepend-icon="mdi-note-multiple-outline" :title="t('title')">
      <v-form ref="form" @submit.prevent="login">
        <v-card-text>
          <template v-if="needsCode">
            <p class="mb-4">{{ t("enterCode") }} <template v-if="passkey">{{ t("skipCode") }}</template></p>
            <TwoFactorCodeField v-model="code" allow-recovery autofocus />
          </template>

          <template v-else>
            <UserNameField v-model="username" autofocus />
            <PasswordField v-model="password" autocomplete="current-password" />
          </template>
        </v-card-text>

        <v-divider />

        <v-card-actions v-if="needsCode">
          <v-btn :disabled="loggingIn" :text="t('back')" variant="plain" @click="goBack" />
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

        <v-card-text v-else>
          <v-btn
            block
            color="primary"
            :disabled="askingPasskey"
            :loading="loggingIn"
            prepend-icon="mdi-login"
            :text="t('login')"
            type="submit"
            variant="tonal"
          />

          <v-btn
            v-if="appStore.passkeysEnabled && canUsePasskeys"
            block
            class="mt-3"
            color="primary"
            :disabled="loggingIn"
            :loading="askingPasskey"
            prepend-icon="mdi-fingerprint"
            :text="t('usePasskey')"
            variant="tonal"
            @click="loginWithPasskey"
          />
        </v-card-text>
      </v-form>
    </v-card>
  </div>
</template>

<script setup lang="ts">
  import type { MeResponse, PasskeyAnswerData } from "@/models/api.ts"
  import type { NativeInfo } from "@/services/native.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { confirmErase } from "@/services/erase.ts"
  import { getNativeInfo, isNativeApp, notifyLoggedIn } from "@/services/native.ts"
  import { askForPasskey, canUsePasskeys, forgetPasskey, PasskeyError, showPasskeyError } from "@/services/passkeys.ts"
  import { requestPersistentStorage } from "@/services/storage.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { useSyncStore } from "@/stores/sync.ts"
  import { getLoginRedirect } from "@/utils/loginRedirect.ts"

  definePage({
    meta: { public: true }
  })

  const { t } = useI18n()
  const { authApi, infoApi } = useApi()
  const appStore = useAppStore()
  const sessionStore = useSessionStore()
  const syncStore = useSyncStore()
  const route = useRoute()
  const router = useRouter()
  const form = useTemplateRef("form")
  const username = ref("")
  const password = ref("")
  const code = ref("")
  // The passkey that answered, while the login still needs a code
  const passkey = shallowRef<PasskeyAnswerData>()
  // The password or the passkey was right, and the user has two-factor authentication
  const needsCode = ref(false)
  const loggingIn = ref(false)
  const askingPasskey = ref(false)

  // The password, or the code after a password or a passkey
  async function login(event: SubmitEventPromise) {
    if (loggingIn.value || askingPasskey.value || !(await event).valid) return

    await finishLogin(native => {
      const request = {
        code: needsCode.value ? code.value : undefined,
        kind: isNativeApp ? "App" : "Web",
        deviceName: native?.deviceName
      } as const

      return passkey.value
        ? authApi.loginWithPasskey({ ...request, passkey: passkey.value })
        : authApi.login({ ...request, userName: username.value, password: password.value })
    })
  }

  async function loginWithPasskey() {
    if (loggingIn.value || askingPasskey.value) return

    askingPasskey.value = true
    // The click left the user name empty, which is no mistake here
    form.value?.resetValidation()
    try {
      passkey.value = await askForPasskey(await authApi.startPasskeyLogin())
    } catch(error) {
      // Those of the server were already reported
      if (error instanceof PasskeyError) {
        showPasskeyError(error)
      }

      return
    } finally {
      askingPasskey.value = false
    }

    const answer = passkey.value
    await finishLogin(native => authApi.loginWithPasskey({
      passkey: answer,
      kind: isNativeApp ? "App" : "Web",
      deviceName: native?.deviceName
    }))
  }

  function goBack() {
    needsCode.value = false
    passkey.value = undefined
  }

  async function finishLogin(send: (native?: NativeInfo) => Promise<MeResponse>) {
    loggingIn.value = true
    try {
      // The login replaces the cookie that an erase is confirmed with
      await confirmErase()
      // Inside the Android app the session is an App session, named after the device
      const me = await send(await getNativeInfo())
      sessionStore.set(me)
      notifyLoggedIn()
      // Not awaited: Firefox asks the user, which mustn't hold up the login
      void requestPersistentStorage()
      // The first sync fills the local data before the notes are shown; a failure is retried in the background
      await syncStore.start(me.userId)
      await router.replace(getLoginRedirect(route.query.redirect, route.hash))
    } catch(error) {
      if (!(error instanceof ApiError)) throw error

      if (error.code === "TwoFactorRequired") {
        code.value = ""
        needsCode.value = true
        return
      }

      // Already reported. A wrong code can be entered again, but a refused passkey must be asked for again.
      if (error.code === "UnknownPasskey" && passkey.value) {
        void forgetPasskey(passkey.value)
      }

      if (passkey.value && (!needsCode.value || error.code === "PasskeyExpired")) {
        goBack()
      }
    } finally {
      loggingIn.value = false
    }
  }

  // Offline its last answer counts
  onMounted(async() => {
    try {
      appStore.passkeysEnabled = (await infoApi.get()).passkeys
    } catch {
      // The login will say it
    }
  })
</script>

<i18n lang="json" locale="en">
{
  "title": "Notes",
  "login": "Log in",
  "usePasskey": "Log in with a passkey",
  "enterCode": "Your account has two-factor authentication. Enter a code to log in.",
  "skipCode": "In Settings, under Passkeys, you can turn off this question after a passkey."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Jegyzetek",
  "login": "Bejelentkezés",
  "usePasskey": "Belépés azonosítókulccsal",
  "enterCode": "A fiókja kétlépcsős azonosítást használ. A bejelentkezéshez adjon meg egy kódot.",
  "skipCode": "A Beállításokban, az Azonosítókulcsoknál kikapcsolhatja ezt a kérdést az azonosítókulcs után."
}
</i18n>
