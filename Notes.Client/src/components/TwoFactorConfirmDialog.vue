<template>
  <!-- persistent while it shows the new codes: a click beside it would lose them -->
  <v-dialog v-model="visible" max-width="100%" :persistent="!!codes" width="500px">
    <v-card prepend-icon="mdi-shield-key-outline" :title="t(`${action}.title`)">
      <template v-if="codes">
        <v-card-text>
          <RecoveryCodes :codes="codes" />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn color="primary" :text="t('saved')" variant="tonal" @click="visible = false" />
        </v-card-actions>
      </template>

      <v-form v-else :key="formKey" @submit.prevent="confirm">
        <v-card-text>
          <p class="mb-4">{{ t(`${action}.message`) }}</p>

          <!-- Lets password managers match the password to the account -->
          <input autocomplete="username" class="d-none" readonly :value="sessionStore.userName">

          <PasswordField v-model="password" autocomplete="current-password" autofocus :label="t('currentPassword')" />
          <TwoFactorCodeField v-model="code" allow-recovery />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :disabled="saving" :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            :color="action === 'disable' ? 'error' : 'primary'"
            :loading="saving"
            :text="t(`${action}.confirm`)"
            type="submit"
            variant="tonal"
          />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { SubmitEventPromise } from "vuetify"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { useSessionStore } from "@/stores/session.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    // The last two: whether a login with a passkey also needs a code
    action: "disable" | "replace" | "askAfterPasskey" | "skipAfterPasskey"
  }>()

  const { t } = useI18n()
  const { accountApi } = useApi()
  const sessionStore = useSessionStore()
  const formKey = ref(0)
  const password = ref("")
  const code = ref("")
  const saving = ref(false)
  const codes = ref<string[]>()

  // Start empty every time
  watch(visible, isVisible => {
    if (isVisible) {
      password.value = ""
      code.value = ""
      codes.value = undefined
      formKey.value++
    }
  })

  async function confirm(event: SubmitEventPromise) {
    if (saving.value || !(await event).valid) return

    saving.value = true
    try {
      const request = { password: password.value, code: code.value }
      if (props.action === "replace") {
        codes.value = await accountApi.replaceRecoveryCodes(request)
        return
      }

      await (props.action === "disable"
        ? accountApi.disableTwoFactor(request)
        : accountApi.setAskAfterPasskey({ ...request, askForCode: props.action === "askAfterPasskey" }))
      visible.value = false
      addAlert({ type: "success", message: t(`${props.action}.done`) })
    } catch(error) {
      // Already reported; a wrong password or code keeps the dialog open
      if (error instanceof ApiError && error.code === "TwoFactorChanged") {
        visible.value = false
      }
    } finally {
      saving.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "currentPassword": "Current password",
  "saved": "I saved them",
  "disable": {
    "title": "Turn off two-factor authentication",
    "message": "Logging in will need only your password. The key in your authenticator app and your recovery codes stop working.",
    "confirm": "Turn off",
    "done": "Two-factor authentication was turned off."
  },
  "replace": {
    "title": "New recovery codes",
    "message": "Your earlier recovery codes stop working, the unused ones too.",
    "confirm": "Create new codes"
  },
  "askAfterPasskey": {
    "title": "Ask for a code after a passkey",
    "message": "Logging in with a passkey will also need a code from your authenticator app.",
    "confirm": "Ask for it",
    "done": "Logging in with a passkey now also needs a code."
  },
  "skipAfterPasskey": {
    "title": "No code after a passkey",
    "message": "A passkey will be enough to log in, so anyone who can unlock your device or password manager gets in without your authenticator app. Logging in with the password still needs a code.",
    "confirm": "Don't ask for it",
    "done": "Logging in with a passkey needs no code now."
  }
}
</i18n>

<i18n lang="json" locale="hu">
{
  "currentPassword": "Jelenlegi jelszó",
  "saved": "Elmentettem",
  "disable": {
    "title": "Kétlépcsős azonosítás kikapcsolása",
    "message": "A bejelentkezéshez elég lesz a jelszava. A hitelesítő alkalmazásban lévő kulcs és a helyreállítási kódjai nem működnek tovább.",
    "confirm": "Kikapcsolás",
    "done": "A kétlépcsős azonosítás ki van kapcsolva."
  },
  "replace": {
    "title": "Új helyreállítási kódok",
    "message": "A korábbi helyreállítási kódjai nem működnek tovább, a fel nem használtak sem.",
    "confirm": "Új kódok létrehozása"
  },
  "askAfterPasskey": {
    "title": "Kód kérése az azonosítókulcs után",
    "message": "Az azonosítókulccsal való bejelentkezéshez a hitelesítő alkalmazás kódja is kell majd.",
    "confirm": "Kérje",
    "done": "Az azonosítókulccsal való bejelentkezéshez mostantól kód is kell."
  },
  "skipAfterPasskey": {
    "title": "Nincs kód az azonosítókulcs után",
    "message": "A bejelentkezéshez elég lesz egy azonosítókulcs, így aki fel tudja oldani az eszközét vagy a jelszókezelőjét, a hitelesítő alkalmazása nélkül is bejut. A jelszavas bejelentkezéshez továbbra is kell kód.",
    "confirm": "Ne kérje",
    "done": "Az azonosítókulccsal való bejelentkezéshez mostantól nem kell kód."
  }
}
</i18n>
