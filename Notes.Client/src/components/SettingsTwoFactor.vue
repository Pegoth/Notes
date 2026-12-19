<template>
  <!-- Offline it stays hidden: whether it is on isn't known -->
  <div v-if="status" class="d-flex flex-wrap align-center ga-2">
    <div class="two-factor__text">
      <div class="text-title-small">{{ t("title") }}</div>
      <div class="text-body-small text-medium-emphasis">{{ details }}</div>
    </div>

    <template v-if="status.enabled">
      <v-btn :text="t('replace')" variant="text" @click="startConfirm('replace')" />
      <v-btn color="error" :text="t('turnOff')" variant="text" @click="startConfirm('disable')" />
    </template>

    <v-btn
      v-else
      color="primary"
      :loading="starting"
      :text="t('turnOn')"
      variant="tonal"
      @click="startSetup"
    />

    <TwoFactorSetupDialog v-model="setupVisible" :setup="setup" @enabled="onEnabled" />
    <TwoFactorConfirmDialog v-model="confirmVisible" :action="action" />
  </div>
</template>

<script setup lang="ts">
  import type { TwoFactorResponse, TwoFactorSetupResponse } from "@/models/api.ts"
  import { useApi } from "@/services/api.ts"

  const emits = defineEmits<{
    (e: "sessions-changed"): void
  }>()

  const { t, d } = useI18n()
  const { accountApi } = useApi()
  const status = ref<TwoFactorResponse>()
  const starting = ref(false)
  const setup = ref<TwoFactorSetupResponse>()
  const setupVisible = ref(false)
  const action = ref<"disable" | "replace">("disable")
  const confirmVisible = ref(false)

  const details = computed(() => status.value?.enabled && status.value.enabledAt
    ? t("on", { date: d(new Date(status.value.enabledAt), "shortDateTime"), count: status.value.recoveryCodesLeft })
    : t("off"))

  // Asks for the password first when it wasn't entered recently
  async function startSetup() {
    starting.value = true
    try {
      setup.value = await accountApi.setupTwoFactor()
      setupVisible.value = true
    } catch {
      // Already reported, or cancelled. It may have been turned on elsewhere.
      await load()
    } finally {
      starting.value = false
    }
  }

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
    try {
      status.value = await accountApi.twoFactor()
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

<style scoped>
  .two-factor__text {
    flex: 1 1 240px;
  }
</style>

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
