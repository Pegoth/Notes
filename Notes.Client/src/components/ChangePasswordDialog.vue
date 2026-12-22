<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-lock-outline" :title="t('title')">
      <v-form :key="formKey" @submit.prevent="save">
        <v-card-text>
          <p class="mb-4">{{ t("message") }} <template v-if="appStore.passkeysEnabled">{{ t("passkeys") }}</template></p>

          <!-- Lets password managers match the new password to the account -->
          <input autocomplete="username" class="d-none" readonly :value="sessionStore.userName">

          <PasswordField v-model="currentPassword" autocomplete="current-password" autofocus :label="t('currentPassword')" />
          <PasswordField v-model="newPassword" autocomplete="new-password" is-new :label="t('new')" />
          <PasswordField v-model="confirmPassword" autocomplete="new-password" :label="t('confirmNew')" :matches="newPassword" />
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
  import { useAppStore } from "@/stores/app.ts"
  import { useSessionStore } from "@/stores/session.ts"

  const visible = defineModel<boolean>({ required: true })

  const emits = defineEmits<{
    (e: "changed"): void
  }>()

  const { t } = useI18n()
  const { accountApi } = useApi()
  const appStore = useAppStore()
  const sessionStore = useSessionStore()
  const formKey = ref(0)
  const currentPassword = ref("")
  const newPassword = ref("")
  const confirmPassword = ref("")
  const saving = ref(false)

  function clear() {
    currentPassword.value = ""
    newPassword.value = ""
    confirmPassword.value = ""
  }

  // Start empty every time, and keep no password once it closes
  watch(visible, isVisible => {
    clear()
    if (isVisible) {
      formKey.value++
    }
  })

  async function save(event: SubmitEventPromise) {
    if (saving.value || !(await event).valid) return

    saving.value = true
    try {
      await accountApi.changePassword({ currentPassword: currentPassword.value, newPassword: newPassword.value })

      visible.value = false
      addAlert({ type: "success", message: t("saved") })
      emits("changed")
    } catch {
      // Already reported; the dialog stays open with what was entered
    } finally {
      saving.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Change password",
  "message": "Logs out your other sessions and disconnects the connected apps.",
  "passkeys": "Your passkeys keep working, so check their list too if someone else knew the password.",
  "currentPassword": "Current password",
  "new": "New password",
  "confirmNew": "New password again",
  "saved": "Password changed. Your other sessions were logged out."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Jelszó módosítása",
  "message": "Kijelentkezteti a többi munkamenetét, és bontja a csatlakoztatott alkalmazások kapcsolatát.",
  "passkeys": "Az azonosítókulcsai tovább működnek, ezért ha más is tudta a jelszót, nézze át a listájukat is.",
  "currentPassword": "Jelenlegi jelszó",
  "new": "Új jelszó",
  "confirmNew": "Új jelszó még egyszer",
  "saved": "A jelszó megváltozott. A többi munkamenete kijelentkezett."
}
</i18n>
