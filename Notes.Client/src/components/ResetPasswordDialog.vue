<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-lock-reset" :subtitle="user?.userName" :title="t('title')">
      <v-form :key="formKey" @submit.prevent="save">
        <v-card-text>
          <p class="mb-4">{{ t("message") }} <template v-if="appStore.passkeysEnabled">{{ t("passkeys") }}</template></p>

          <PasswordField
            v-model="password"
            autocomplete="new-password"
            autofocus
            is-new
            :label="t('newPassword')"
          />

          <PasswordField v-model="confirmPassword" autocomplete="new-password" :label="t('confirmPassword')" :matches="password" />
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
  import type { AdminUserData } from "@/models/api.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { useAppStore } from "@/stores/app.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    user?: AdminUserData
  }>()

  const { t } = useI18n()
  const { adminApi } = useApi()
  const appStore = useAppStore()
  const formKey = ref(0)
  const password = ref("")
  const confirmPassword = ref("")
  const saving = ref(false)

  // Start empty every time
  watch(visible, isVisible => {
    if (isVisible) {
      password.value = ""
      confirmPassword.value = ""
      formKey.value++
    }
  })

  async function save(event: SubmitEventPromise) {
    if (!props.user || saving.value || !(await event).valid) return

    saving.value = true
    try {
      await adminApi.resetPassword(props.user.id, { newPassword: password.value })

      visible.value = false
      addAlert({ type: "success", message: t("saved", { name: props.user.userName }) })
    } finally {
      saving.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Reset password",
  "message": "Sets a new password and logs the user out everywhere.",
  "passkeys": "Their passkeys are deleted.",
  "newPassword": "New password",
  "confirmPassword": "New password again",
  "saved": "The password of {name} was reset."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Jelszó visszaállítása",
  "message": "Új jelszót állít be, és a felhasználót mindenhol kijelentkezteti.",
  "passkeys": "Az azonosítókulcsai törlődnek.",
  "newPassword": "Új jelszó",
  "confirmPassword": "Új jelszó még egyszer",
  "saved": "{name} jelszava visszaállítva."
}
</i18n>
