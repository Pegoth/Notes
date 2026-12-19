<template>
  <v-card id="account" prepend-icon="mdi-account-outline" :subtitle="t('signedInAs', { name: sessionStore.userName })" :title="t('title')">
    <v-card-text>
      <v-row>
        <v-col cols="12" md="6">
          <v-form :key="usernameFormKey" @submit.prevent="changeUsername">
            <div class="text-subtitle-1 mb-2">{{ t("userName.title") }}</div>
            <UserNameField v-model="newUsername" is-new :label="t('userName.new')" />
            <PasswordField v-model="usernamePassword" autocomplete="current-password" :label="t('currentPassword')" />

            <div class="d-flex">
              <v-spacer />

              <v-btn
                color="primary"
                :loading="savingUsername"
                :text="t('userName.save')"
                type="submit"
                variant="tonal"
              />
            </div>
          </v-form>
        </v-col>

        <v-col cols="12" md="6">
          <v-form :key="passwordFormKey" @submit.prevent="changePassword">
            <div class="text-subtitle-1 mb-2">{{ t("password.title") }}</div>

            <!-- Lets password managers match the new password to the account -->
            <input autocomplete="username" class="d-none" readonly :value="sessionStore.userName">

            <PasswordField v-model="currentPassword" autocomplete="current-password" :label="t('currentPassword')" />
            <PasswordField v-model="newPassword" autocomplete="new-password" is-new :label="t('password.new')" />
            <PasswordField v-model="confirmPassword" autocomplete="new-password" :label="t('password.confirm')" :matches="newPassword" />

            <div class="d-flex">
              <v-spacer />

              <v-btn
                color="primary"
                :loading="savingPassword"
                :text="t('password.save')"
                type="submit"
                variant="tonal"
              />
            </div>
          </v-form>
        </v-col>

        <v-col cols="12">
          <SettingsTwoFactor @sessions-changed="emits('sessions-changed')" />
        </v-col>
      </v-row>
    </v-card-text>
  </v-card>
</template>

<script setup lang="ts">
  import type { SubmitEventPromise } from "vuetify"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { useSessionStore } from "@/stores/session.ts"

  const emits = defineEmits<{
    (e: "sessions-changed"): void
  }>()

  const { t } = useI18n()
  const { accountApi } = useApi()
  const sessionStore = useSessionStore()
  // Changing a key remounts its form, which clears the fields and their validation
  const usernameFormKey = ref(0)
  const passwordFormKey = ref(0)

  const newUsername = ref("")
  const usernamePassword = ref("")
  const savingUsername = ref(false)

  const currentPassword = ref("")
  const newPassword = ref("")
  const confirmPassword = ref("")
  const savingPassword = ref(false)

  async function changeUsername(event: SubmitEventPromise) {
    if (savingUsername.value || !(await event).valid) return

    savingUsername.value = true
    try {
      const username = newUsername.value.trim()
      await accountApi.changeUserName({ newUserName: username, password: usernamePassword.value })
      sessionStore.userName = username

      newUsername.value = ""
      usernamePassword.value = ""
      usernameFormKey.value++

      addAlert({ type: "success", message: t("userName.saved") })
    } finally {
      savingUsername.value = false
    }
  }

  async function changePassword(event: SubmitEventPromise) {
    if (savingPassword.value || !(await event).valid) return

    savingPassword.value = true
    try {
      await accountApi.changePassword({ currentPassword: currentPassword.value, newPassword: newPassword.value })

      currentPassword.value = ""
      newPassword.value = ""
      confirmPassword.value = ""
      passwordFormKey.value++

      addAlert({ type: "success", message: t("password.saved") })
      emits("sessions-changed")
    } finally {
      savingPassword.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Account",
  "signedInAs": "Signed in as {name}",
  "currentPassword": "Current password",
  "userName": {
    "title": "Change user name",
    "new": "New user name",
    "save": "Change user name",
    "saved": "User name changed."
  },
  "password": {
    "title": "Change password",
    "new": "New password",
    "confirm": "New password again",
    "save": "Change password",
    "saved": "Password changed. Your other sessions were logged out."
  }
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Fiók",
  "signedInAs": "Bejelentkezve: {name}",
  "currentPassword": "Jelenlegi jelszó",
  "userName": {
    "title": "Felhasználónév módosítása",
    "new": "Új felhasználónév",
    "save": "Felhasználónév módosítása",
    "saved": "A felhasználónév megváltozott."
  },
  "password": {
    "title": "Jelszó módosítása",
    "new": "Új jelszó",
    "confirm": "Új jelszó még egyszer",
    "save": "Jelszó módosítása",
    "saved": "A jelszó megváltozott. A többi munkamenete kijelentkezett."
  }
}
</i18n>
