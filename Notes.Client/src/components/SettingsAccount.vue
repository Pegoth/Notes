<template>
  <v-card id="account" prepend-icon="mdi-account-outline" :title="t('title')">
    <div class="pb-2">
      <SettingsRow icon="mdi-account-key" :subtitle="sessionStore.userName" :title="t('userName')">
        <v-btn
          :aria-label="t('changeUserName')"
          color="primary"
          :text="t('change')"
          variant="tonal"
          @click="usernameVisible = true"
        />
      </SettingsRow>

      <SettingsRow icon="mdi-lock-outline" :title="t('password')">
        <v-btn
          :aria-label="t('changePassword')"
          color="primary"
          :text="t('change')"
          variant="tonal"
          @click="passwordVisible = true"
        />
      </SettingsRow>

      <SettingsTwoFactor @changed="emits('two-factor-changed')" @sessions-changed="emits('sessions-changed')" />
    </div>

    <ChangeUserNameDialog v-model="usernameVisible" />
    <ChangePasswordDialog v-model="passwordVisible" @changed="emits('sessions-changed')" />
  </v-card>
</template>

<script setup lang="ts">
  import { useSessionStore } from "@/stores/session.ts"

  const emits = defineEmits<{
    (e: "sessions-changed" | "two-factor-changed"): void
  }>()

  const { t } = useI18n()
  const sessionStore = useSessionStore()
  const usernameVisible = ref(false)
  const passwordVisible = ref(false)
</script>

<i18n lang="json" locale="en">
{
  "title": "Account",
  "userName": "User name",
  "password": "Password",
  "change": "Change",
  "changeUserName": "Change user name",
  "changePassword": "Change password"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Fiók",
  "userName": "Felhasználónév",
  "password": "Jelszó",
  "change": "Módosítás",
  "changeUserName": "Felhasználónév módosítása",
  "changePassword": "Jelszó módosítása"
}
</i18n>
