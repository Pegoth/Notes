<template>
  <v-text-field
    v-model="model"
    :label="fieldLabel"
    prepend-inner-icon="mdi-lock-outline"
    :rules="rules"
    :type="visible ? 'text' : 'password'"
  >
    <!-- Replaces append-inner-icon, whose generated aria-label is "<label> appended action" -->
    <template #append-inner>
      <v-icon
        :aria-label="visible ? t('hide') : t('show')"
        :icon="visible ? 'mdi-eye-off' : 'mdi-eye'"
        @click="visible = !visible"
        @keydown.enter.space.prevent.stop="visible = !visible"
      />
    </template>
  </v-text-field>
</template>

<script setup lang="ts">
  const model = defineModel<string>({ required: true })

  const props = defineProps<{
    label?: string
    // A password being set: 8 to 256 characters, as on the server
    isNew?: boolean
    // The value this one must repeat
    matches?: string
  }>()

  const { t } = useI18n()
  const visible = ref(false)
  const fieldLabel = computed(() => props.label ?? t("password"))

  const rules = computed(() => [
    (value: string) => !!value || t("required", { field: fieldLabel.value }),
    (value: string) => !props.isNew || (value.length >= 8 && value.length <= 256) || t("length", { min: 8, max: 256 }),
    (value: string) => props.matches === undefined || value === props.matches || t("mismatch")
  ])
</script>

<i18n lang="json" locale="en">
{
  "password": "Password",
  "show": "Show password",
  "hide": "Hide password",
  "length": "The password must be {min} to {max} characters long.",
  "mismatch": "The passwords don't match."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "password": "Jelszó",
  "show": "Jelszó megjelenítése",
  "hide": "Jelszó elrejtése",
  "length": "A jelszónak {min}–{max} karakter hosszúnak kell lennie.",
  "mismatch": "A jelszavak nem egyeznek."
}
</i18n>
