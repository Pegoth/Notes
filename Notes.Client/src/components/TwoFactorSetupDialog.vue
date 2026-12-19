<template>
  <!-- persistent: a click beside it would lose the recovery codes or the scanned key -->
  <v-dialog v-model="visible" max-width="100%" persistent width="560px">
    <v-card class="two-factor" prepend-icon="mdi-shield-key-outline" :title="codes ? t('doneTitle') : t('title')">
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

      <v-form v-else-if="setup" @submit.prevent="enable">
        <v-card-text>
          <p class="mb-4">{{ t("scan") }}</p>

          <div class="d-flex justify-center mb-4">
            <QrCode :label="t('qrCode')" :value="setup.uri" />
          </div>

          <CopyField class="mb-4" :label="t('key')" :value="setup.key" />

          <p class="mb-4">{{ t("enterCode") }}</p>
          <TwoFactorCodeField v-model="code" />
          <v-checkbox v-model="logOutOthers" density="compact" hide-details :label="t('logOutOthers')" />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :disabled="saving" :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            color="primary"
            :loading="saving"
            :text="t('turnOn')"
            type="submit"
            variant="tonal"
          />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { TwoFactorSetupResponse } from "@/models/api.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    // The new key, which the server sends only once
    setup?: TwoFactorSetupResponse
  }>()

  const emits = defineEmits<{
    (e: "enabled", loggedOutOthers: boolean): void
  }>()

  const { t } = useI18n()
  const { accountApi } = useApi()
  const code = ref("")
  const logOutOthers = ref(false)
  const saving = ref(false)
  const codes = ref<string[]>()

  watch(() => props.setup, () => {
    code.value = ""
    logOutOthers.value = false
    codes.value = undefined
  })

  async function enable(event: SubmitEventPromise) {
    if (saving.value || !(await event).valid) return

    saving.value = true
    try {
      codes.value = await accountApi.enableTwoFactor({ code: code.value, logOutOtherSessions: logOutOthers.value })
      emits("enabled", logOutOthers.value)
    } catch(error) {
      // Already reported. Another code can't help when the setup is too old or it was turned on elsewhere.
      if (error instanceof ApiError && (error.code === "TwoFactorSetupExpired" || error.code === "TwoFactorChanged")) {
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
  "title": "Turn on two-factor authentication",
  "doneTitle": "Two-factor authentication is on",
  "scan": "Scan this with an authenticator app, such as Google Authenticator or Ente Auth. If the app is on this device, copy the key into it instead.",
  "qrCode": "QR code with the key",
  "key": "Key",
  "enterCode": "Then enter the code that the app shows:",
  "logOutOthers": "Log out my other devices and connected apps",
  "turnOn": "Turn on",
  "saved": "I saved them"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Kétlépcsős azonosítás bekapcsolása",
  "doneTitle": "A kétlépcsős azonosítás be van kapcsolva",
  "scan": "Olvassa be ezt egy hitelesítő alkalmazással, például a Google Hitelesítővel vagy az Ente Authtal. Ha az alkalmazás ezen az eszközön van, másolja be inkább a kulcsot.",
  "qrCode": "QR-kód a kulccsal",
  "key": "Kulcs",
  "enterCode": "Ezután adja meg az alkalmazásban látható kódot:",
  "logOutOthers": "A többi eszközöm és a csatlakoztatott alkalmazások kijelentkeztetése",
  "turnOn": "Bekapcsolás",
  "saved": "Elmentettem"
}
</i18n>
