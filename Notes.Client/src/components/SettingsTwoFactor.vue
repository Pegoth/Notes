<template>
  <!-- Offline it stays hidden: whether it is on isn't known -->
  <SettingsRow v-if="status" icon="mdi-shield-key-outline" :subtitle="details" :title="t('title')">
    <template v-if="status.enabled">
      <v-btn :text="t('replace')" variant="text" @click="startConfirm('replace')" />
      <v-btn color="error" :text="t('turnOff')" variant="text" @click="startConfirm('disable')" />
    </template>

    <v-btn
      v-else
      color="primary"
      :text="t('turnOn')"
      variant="tonal"
      @click="setupVisible = true"
    />

    <TwoFactorSetupDialog v-model="setupVisible" @enabled="onEnabled" />
    <TwoFactorConfirmDialog v-model="confirmVisible" :action="action" />
  </SettingsRow>
</template>

<script setup lang="ts">
  import type { TwoFactorResponse } from "@/models/api.ts"
  import { useApi } from "@/services/api.ts"

  const emits = defineEmits<{
    (e: "changed" | "sessions-changed"): void
  }>()

  const { t, d } = useI18n()
  const { accountApi } = useApi()
  const status = ref<TwoFactorResponse>()
  const setupVisible = ref(false)
  const action = ref<"disable" | "replace">("disable")
  const confirmVisible = ref(false)

  const details = computed(() => status.value?.enabled && status.value.enabledAt
    ? t("on", { date: d(new Date(status.value.enabledAt), "shortDateTime"), count: status.value.recoveryCodesLeft })
    : t("off"))

  function startConfirm(newAction: "disable" | "replace") {
    action.value = newAction
    confirmVisible.value = true
  }

  function onEnabled(loggedOutOthers: boolean) {
    if (loggedOutOthers) {
      emits("sessions-changed")
    }
  }

  async function load() {
    const wasEnabled = status.value?.enabled
    try {
      status.value = await accountApi.twoFactor()
      if (wasEnabled !== undefined && wasEnabled !== status.value.enabled) {
        emits("changed")
      }
    } catch {
      // Offline, or already reported
    }
  }

  // Also after a cancelled or failed change: it may have been turned on or off elsewhere
  watch([setupVisible, confirmVisible], visible => {
    if (!visible.includes(true)) {
      void load()
    }
  })

  onMounted(load)
</script>

<i18n lang="json" locale="en">
{
  "title": "Two-factor authentication",
  "off": "Off. When it is on, logging in also needs a code from an authenticator app.",
  "on": "On since {date}. Unused recovery codes: {count}.",
  "turnOn": "Turn on",
  "turnOff": "Turn off",
  "replace": "New recovery codes"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Kétlépcsős azonosítás",
  "off": "Kikapcsolva. Ha be van kapcsolva, a bejelentkezéshez egy hitelesítő alkalmazás kódja is kell.",
  "on": "Bekapcsolva: {date}. Fel nem használt helyreállítási kódok: {count}.",
  "turnOn": "Bekapcsolás",
  "turnOff": "Kikapcsolás",
  "replace": "Új helyreállítási kódok"
}
</i18n>
