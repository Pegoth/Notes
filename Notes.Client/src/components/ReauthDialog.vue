<template>
  <v-dialog v-model="visible" max-width="100%" width="440px">
    <v-card prepend-icon="mdi-shield-lock-outline" :title="t('title')">
      <v-form @submit.prevent="confirm">
        <v-card-text>
          <p class="mb-4">{{ t("message") }}</p>

          <!-- Lets password managers match the password to the account -->
          <input autocomplete="username" class="d-none" readonly :value="sessionStore.userName">

          <PasswordField v-model="password" autocomplete="current-password" autofocus />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :disabled="saving" :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            color="primary"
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
  import type { SubmitEventPromise } from "vuetify"
  import { useApi } from "@/services/api.ts"
  import { reauthRequest } from "@/services/reauth.ts"
  import { useSessionStore } from "@/stores/session.ts"

  const { t } = useI18n()
  const { authApi } = useApi()
  const sessionStore = useSessionStore()
  const password = ref("")
  const saving = ref(false)

  const visible = computed({
    get: () => !!reauthRequest.value,
    // Closing the dialog any other way than confirming cancels the action
    set: value => {
      if (!value) {
        reauthRequest.value?.resolve(false)
      }
    }
  })

  watch(visible, isVisible => {
    if (isVisible) {
      password.value = ""
    }
  })

  async function confirm(event: SubmitEventPromise) {
    if (saving.value || !(await event).valid) return

    saving.value = true
    try {
      const response = await authApi.reauthenticate(password.value)
      sessionStore.freshUntil = response.validUntil
      reauthRequest.value?.resolve(true)
    } catch {
      // Already reported; a wrong password keeps the dialog open
    } finally {
      saving.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Confirm your password",
  "message": "Admin actions need your password again from time to time."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Jelszó megerősítése",
  "message": "Az adminisztrátori műveletekhez időnként újra meg kell adnia a jelszavát."
}
</i18n>
