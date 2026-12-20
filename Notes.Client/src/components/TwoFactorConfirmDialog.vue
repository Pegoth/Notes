<template>
  <!-- persistent while it shows the new codes: a click beside it would lose them -->
  <v-dialog v-model="visible" max-width="100%" :persistent="!!codes" width="500px">
    <v-card class="two-factor" prepend-icon="mdi-shield-key-outline" :title="t(`${action}.title`)">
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
    action: "disable" | "replace"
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
      } else {
        await accountApi.disableTwoFactor(request)
        visible.value = false
        addAlert({ type: "success", message: t("disable.done") })
      }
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

<style scoped>
  /* Wrapped on phones instead of cut */
  .two-factor > :deep(.v-card-item) .v-card-title {
    white-space: normal;
  }
</style>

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
  }
}
</i18n>
