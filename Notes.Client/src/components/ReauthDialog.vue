<template>
  <v-dialog v-model="visible" max-width="100%" width="440px">
    <v-card prepend-icon="mdi-shield-lock-outline" :title="needsCode || hasPasskey ? t('codeTitle') : t('title')">
      <v-form ref="form" @submit.prevent="confirm">
        <v-card-text>
          <template v-if="hasPasskey">
            <v-btn
              block
              class="mb-4"
              color="primary"
              :disabled="saving"
              :loading="askingPasskey"
              prepend-icon="mdi-fingerprint"
              :text="t('usePasskey')"
              variant="tonal"
              @click="confirmWithPasskey"
            />

            <p class="mb-4">{{ needsCode ? t("orCode") : t("orPassword") }}</p>
          </template>

          <template v-if="needsCode">
            <p v-if="!hasPasskey" class="mb-4">{{ t("codeMessage") }}</p>
            <TwoFactorCodeField v-model="code" allow-recovery autofocus />
          </template>

          <template v-else>
            <p v-if="!hasPasskey" class="mb-4">{{ t("message") }}</p>

            <!-- Lets password managers match the password to the account -->
            <input autocomplete="username" class="d-none" readonly :value="sessionStore.userName">

            <PasswordField v-model="password" autocomplete="current-password" autofocus />
          </template>
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :disabled="saving" :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            color="primary"
            :disabled="askingPasskey"
            :loading="saving"
            :text="t('confirm')"
            type="submit"
            variant="tonal"
          />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { ReauthenticateResponse } from "@/models/api.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { askForPasskey, canUsePasskeys, PasskeyError, showPasskeyError } from "@/services/passkeys.ts"
  import { reauthRequest } from "@/services/reauth.ts"
  import { useSessionStore } from "@/stores/session.ts"

  const { t } = useI18n()
  const { accountApi, authApi } = useApi()
  const sessionStore = useSessionStore()
  const form = useTemplateRef("form")
  const password = ref("")
  const code = ref("")
  // With two-factor authentication a code replaces the password
  const needsCode = ref(false)
  // A passkey replaces both
  const hasPasskey = ref(false)
  const saving = ref(false)
  const askingPasskey = ref(false)
  const isReady = ref(false)

  const visible = computed({
    get: () => !!reauthRequest.value && isReady.value,
    // Closing the dialog any other way than confirming cancels the action
    set: value => {
      if (!value) {
        reauthRequest.value?.resolve(false)
      }
    }
  })

  // Shown once it is known what to ask for. When that fails it asks for the password, and the server says if it wants a code.
  watch(reauthRequest, async request => {
    isReady.value = false
    if (!request) return

    password.value = ""
    code.value = ""
    const [twoFactor, passkeys] = await Promise.allSettled([
      accountApi.twoFactor(),
      canUsePasskeys.value ? accountApi.passkeys() : undefined
    ])
    needsCode.value = twoFactor.status === "fulfilled" && twoFactor.value.enabled
    hasPasskey.value = passkeys.status === "fulfilled" && !!passkeys.value?.passkeys.length

    isReady.value = reauthRequest.value === request
  })

  function onConfirmed(response: ReauthenticateResponse) {
    sessionStore.freshUntil = response.validUntil
    reauthRequest.value?.resolve(true)
  }

  async function confirmWithPasskey() {
    // The dialog may be closed, and opened for something else, while the browser asks
    const request = reauthRequest.value
    if (saving.value || askingPasskey.value) return

    askingPasskey.value = true
    // The click left the password or the code empty, which is no mistake here
    form.value?.resetValidation()
    try {
      const passkey = await askForPasskey(await authApi.startPasskeyReauthentication())
      if (reauthRequest.value !== request) return

      onConfirmed(await authApi.reauthenticate({ passkey }))
    } catch(error) {
      // Those of the server were already reported. The password or a code still works.
      if (error instanceof PasskeyError) {
        showPasskeyError(error)
      }
    } finally {
      askingPasskey.value = false
    }
  }

  async function confirm(event: SubmitEventPromise) {
    if (saving.value || askingPasskey.value || !(await event).valid) return

    saving.value = true
    try {
      onConfirmed(await authApi.reauthenticate(needsCode.value ? { code: code.value } : { password: password.value }))
    } catch(error) {
      // Already reported; a wrong password or code keeps the dialog open
      if (error instanceof ApiError && error.code === "TwoFactorRequired") {
        needsCode.value = true
      }
    } finally {
      saving.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Confirm your password",
  "message": "This needs your password again from time to time.",
  "codeTitle": "Confirm it's you",
  "codeMessage": "This needs a code from your authenticator app from time to time.",
  "usePasskey": "Use a passkey",
  "orCode": "Or enter a code from your authenticator app:",
  "orPassword": "Or enter your password:"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Jelszó megerősítése",
  "message": "Ehhez időnként újra meg kell adnia a jelszavát.",
  "codeTitle": "Személyazonosság megerősítése",
  "codeMessage": "Ehhez időnként meg kell adnia egy kódot a hitelesítő alkalmazásából.",
  "usePasskey": "Azonosítókulcs használata",
  "orCode": "Vagy adjon meg egy kódot a hitelesítő alkalmazásából:",
  "orPassword": "Vagy adja meg a jelszavát:"
}
</i18n>
