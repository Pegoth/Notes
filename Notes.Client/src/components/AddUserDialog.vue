<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-account-plus-outline" :title="t('title')">
      <v-form :key="formKey" @submit.prevent="save">
        <v-card-text>
          <!-- Off, so the browser doesn't offer to save another user's password -->
          <UserNameField v-model="username" autocomplete="off" autofocus is-new />
          <PasswordField v-model="password" autocomplete="new-password" is-new />
          <PasswordField v-model="confirmPassword" autocomplete="new-password" :label="t('confirmPassword')" :matches="password" />
          <v-checkbox v-model="isAdmin" hide-details :label="t('isAdmin')" />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :disabled="saving" :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            color="primary"
            :loading="saving"
            :text="t('add')"
            type="submit"
            variant="tonal"
          />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { AdminUserData } from "@/models/api.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"

  const visible = defineModel<boolean>({ required: true })

  const emits = defineEmits<{
    (e: "added", user: AdminUserData): void
  }>()

  const { t } = useI18n()
  const { adminApi } = useApi()
  const formKey = ref(0)
  const username = ref("")
  const password = ref("")
  const confirmPassword = ref("")
  const isAdmin = ref(false)
  const saving = ref(false)

  // Start empty every time
  watch(visible, isVisible => {
    if (isVisible) {
      username.value = ""
      password.value = ""
      confirmPassword.value = ""
      isAdmin.value = false
      formKey.value++
    }
  })

  async function save(event: SubmitEventPromise) {
    if (saving.value || !(await event).valid) return

    saving.value = true
    try {
      const user = await adminApi.createUser({ userName: username.value.trim(), password: password.value, isAdmin: isAdmin.value })

      emits("added", user)
      visible.value = false
      addAlert({ type: "success", message: t("added", { name: user.userName }) })
    } finally {
      saving.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Add user",
  "confirmPassword": "Password again",
  "isAdmin": "Admin (can manage users)",
  "add": "Add",
  "added": "{name} was added."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Felhasználó hozzáadása",
  "confirmPassword": "Jelszó még egyszer",
  "isAdmin": "Adminisztrátor (kezelheti a felhasználókat)",
  "add": "Hozzáadás",
  "added": "{name} hozzáadva."
}
</i18n>
