<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-account-key" :title="t('title')">
      <v-form :key="formKey" @submit.prevent="save">
        <v-card-text>
          <UserNameField v-model="username" autofocus is-new :label="t('new')" />
          <PasswordField v-model="password" autocomplete="current-password" :label="t('currentPassword')" />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :disabled="saving" :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            color="primary"
            :loading="saving"
            :text="t('save')"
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
  import { useSessionStore } from "@/stores/session.ts"

  const visible = defineModel<boolean>({ required: true })

  const { t } = useI18n()
  const { accountApi } = useApi()
  const sessionStore = useSessionStore()
  const formKey = ref(0)
  const username = ref("")
  const password = ref("")
  const saving = ref(false)

  // Start empty every time
  watch(visible, isVisible => {
    if (isVisible) {
      username.value = ""
      password.value = ""
      formKey.value++
    }
  })

  async function save(event: SubmitEventPromise) {
    if (saving.value || !(await event).valid) return

    saving.value = true
    try {
      const newUsername = username.value.trim()
      await accountApi.changeUserName({ newUserName: newUsername, password: password.value })
      sessionStore.userName = newUsername

      visible.value = false
      addAlert({ type: "success", message: t("saved") })
    } catch {
      // Already reported; the dialog stays open with what was entered
    } finally {
      saving.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Change user name",
  "new": "New user name",
  "currentPassword": "Current password",
  "saved": "User name changed."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Felhasználónév módosítása",
  "new": "Új felhasználónév",
  "currentPassword": "Jelenlegi jelszó",
  "saved": "A felhasználónév megváltozott."
}
</i18n>
