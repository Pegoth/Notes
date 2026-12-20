<template>
  <div>
    <!-- The key remounts the field, so the browser offers the right autofill and the validation starts over -->
    <v-text-field
      :key="String(useRecoveryCode)"
      v-model="model"
      :autocomplete="useRecoveryCode ? 'off' : 'one-time-code'"
      :autofocus="autofocus || switched"
      :hint="useRecoveryCode ? t('recoveryHint') : undefined"
      :inputmode="useRecoveryCode ? 'text' : 'numeric'"
      :label="useRecoveryCode ? t('recoveryCode') : t('code')"
      maxlength="32"
      persistent-hint
      prepend-inner-icon="mdi-shield-key-outline"
      :rules="rules"
      spellcheck="false"
    />

    <v-btn
      v-if="allowRecovery"
      class="mt-1"
      color="primary"
      size="small"
      :text="useRecoveryCode ? t('useApp') : t('useRecovery')"
      variant="text"
      @click="switchKind"
    />
  </div>
</template>

<script setup lang="ts">
  const model = defineModel<string>({ required: true })

  defineProps<{
    // A recovery code works too
    allowRecovery?: boolean
    autofocus?: boolean
  }>()

  const { t } = useI18n()
  const useRecoveryCode = ref(false)
  const switched = ref(false)

  function switchKind() {
    model.value = ""
    useRecoveryCode.value = !useRecoveryCode.value
    switched.value = true
  }

  // Only the form of the code; spaces and hyphens don't count on the server either
  const rules = computed(() => [
    (value: string) => {
      const code = (value ?? "").replace(/[\s-]/g, "")
      return useRecoveryCode.value
        ? /^[a-z2-7]{16}$/i.test(code) || t("recoveryInvalid")
        : /^\d{6}$/.test(code) || t("codeInvalid")
    }
  ])
</script>

<i18n lang="json" locale="en">
{
  "code": "Code from the app",
  "codeInvalid": "Enter the 6 digits that your authenticator app shows.",
  "recoveryCode": "Recovery code",
  "recoveryHint": "Each recovery code works once.",
  "recoveryInvalid": "A recovery code has 16 letters and digits.",
  "useApp": "Use the authenticator app",
  "useRecovery": "Use a recovery code"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "code": "Az alkalmazásban látható kód",
  "codeInvalid": "Adja meg a hitelesítő alkalmazásban látható 6 számjegyet.",
  "recoveryCode": "Helyreállítási kód",
  "recoveryHint": "Minden helyreállítási kód egyszer használható.",
  "recoveryInvalid": "A helyreállítási kód 16 betűből és számjegyből áll.",
  "useApp": "Hitelesítő alkalmazás használata",
  "useRecovery": "Helyreállítási kód használata"
}
</i18n>
