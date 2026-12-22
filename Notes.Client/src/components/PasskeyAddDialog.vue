<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-fingerprint" :title="t('title')">
      <v-form :key="formKey" @submit.prevent="add">
        <v-card-text>
          <p class="mb-4">{{ t("message") }}</p>

          <!-- Once the server has checked them, a cancelled prompt can be tried again without them -->
          <template v-if="!options">
            <!-- Lets password managers match the password to the account -->
            <input autocomplete="username" class="d-none" readonly :value="sessionStore.userName">

            <PasswordField v-model="password" autocomplete="current-password" autofocus :label="t('currentPassword')" />
            <TwoFactorCodeField v-if="needsCode" v-model="code" allow-recovery />
          </template>

          <ItemNameField v-model="name" class="mt-1" :hint="t('nameHint')" :label="t('name')" />

          <v-alert
            v-if="problem"
            class="mt-4"
            density="compact"
            role="alert"
            :text="problem"
            type="warning"
            variant="tonal"
          />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :disabled="saving" :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            color="primary"
            :loading="saving"
            :text="problem ? t('tryAgain') : t('add')"
            type="submit"
            variant="tonal"
          />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { PasskeyAnswerData, PasskeyOptionsResponse } from "@/models/api.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { nativeInfo } from "@/services/native.ts"
  import { createPasskey, getPasskeyErrorText, PasskeyError } from "@/services/passkeys.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { describeUserAgent } from "@/utils/userAgent.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    hasTwoFactor: boolean
  }>()

  const { t } = useI18n()
  const { accountApi } = useApi()
  const sessionStore = useSessionStore()
  const formKey = ref(0)
  const password = ref("")
  const code = ref("")
  const name = ref("")
  const needsCode = ref(false)
  const saving = ref(false)
  // Why the browser made no passkey
  const problem = ref<string>()
  // What the server sent after checking the password
  const options = shallowRef<PasskeyOptionsResponse>()
  // The new passkey, while the server doesn't have it yet
  const answer = shallowRef<PasskeyAnswerData>()

  // Start empty every time, and keep no password once it closes
  watch(visible, isVisible => {
    reset()
    problem.value = undefined
    if (isVisible) {
      needsCode.value = props.hasTwoFactor
      name.value = nativeInfo.value?.deviceName ?? describeUserAgent(navigator.userAgent) ?? ""
      formKey.value++
    }
  })

  function reset() {
    password.value = ""
    code.value = ""
    options.value = undefined
    answer.value = undefined
  }

  async function add(event: SubmitEventPromise) {
    if (saving.value || !(await event).valid) return

    saving.value = true
    problem.value = undefined
    try {
      options.value ??= await accountApi.startPasskey({ password: password.value, code: needsCode.value ? code.value : undefined })
      answer.value ??= await createPasskey(options.value)
      const passkey = await accountApi.addPasskey({ passkey: answer.value, name: name.value })

      visible.value = false
      addAlert({ type: "success", message: t("added", { name: passkey.name }) })
    } catch(error) {
      onError(error)
    } finally {
      saving.value = false
    }
  }

  // Those of the server were already reported
  function onError(error: unknown) {
    if (error instanceof PasskeyError) {
      problem.value = getPasskeyErrorText(error)
      return
    }

    if (!(error instanceof ApiError)) throw error

    switch (error.code) {
      // Turned on elsewhere meanwhile
      case "TwoFactorRequired": {
        needsCode.value = true
        break
      }
      // These options are used up: start over with the password
      case "PasskeyExpired":
      case "InvalidPasskey": {
        reset()
        formKey.value++
        break
      }
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Add a passkey",
  "message": "Your device or password manager makes a passkey and keeps it. It asks for your fingerprint, face or screen lock whenever it is used, so anyone who can unlock it can log in as you.",
  "currentPassword": "Current password",
  "name": "Name of the passkey",
  "nameHint": "To recognize it in the list, such as the password manager that keeps it",
  "add": "Add",
  "tryAgain": "Try again",
  "added": "{name} was added. You can log in with it now."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Azonosítókulcs hozzáadása",
  "message": "Az eszköze vagy a jelszókezelője létrehoz egy azonosítókulcsot, és megőrzi. Minden használatkor kéri az ujjlenyomatát, az arcát vagy a képernyőzárat, ezért aki ezt fel tudja oldani, az Ön nevében is be tud jelentkezni.",
  "currentPassword": "Jelenlegi jelszó",
  "name": "Az azonosítókulcs neve",
  "nameHint": "Hogy felismerje a listában, például a jelszókezelő neve, amely őrzi",
  "add": "Hozzáadás",
  "tryAgain": "Próbálja újra",
  "added": "{name} hozzáadva. Mostantól bejelentkezhet vele."
}
</i18n>
