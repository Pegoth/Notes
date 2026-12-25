<template>
  <v-checkbox
    v-model="erase"
    class="mt-2"
    color="error"
    hide-details
    :label="t('label')"
  />

  <p v-if="erase" class="text-body-medium mt-2">{{ t("explanation", { days: 30 }) }} <template v-if="appStore.passkeysEnabled">{{ t("passkeys") }}</template> <template v-if="appStore.connectionsEnabled">{{ t("connections") }}</template></p>
</template>

<script setup lang="ts">
  import { useAppStore } from "@/stores/app.ts"

  // Whether to delete the notes on the device too. Off every time the dialog around it opens, and once it closed.
  const erase = defineModel<boolean>({ required: true })

  const { t } = useI18n()
  const appStore = useAppStore()

  erase.value = false
  onUnmounted(() => {
    erase.value = false
  })
</script>

<i18n lang="json" locale="en">
{
  "label": "Also delete the notes stored on it",
  "explanation": "This happens the next time the device is online: in a browser when Notes is opened there, in the Android app also when a widget refreshes. Changes it hasn't synced are lost. A browser where Notes isn't opened for {days} days forgets its login, and then keeps its notes.",
  "passkeys": "The passkeys that were added on it are deleted now.",
  "connections": "The AI apps that were connected on it are disconnected now."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "label": "A rajta tárolt jegyzetek törlése is",
  "explanation": "Ez akkor történik meg, amikor az eszköz legközelebb online lesz: böngészőben a Notes megnyitásakor, az Android alkalmazásban egy modul frissülésekor is. A még nem szinkronizált módosításai elvesznek. Az a böngésző, amelyben {days} napig nem nyitják meg a Notest, elfelejti a bejelentkezést, és a jegyzetei rajta maradnak.",
  "passkeys": "A rajta hozzáadott azonosítókulcsok most törlődnek.",
  "connections": "A rajta csatlakoztatott AI alkalmazások kapcsolata most megszűnik."
}
</i18n>
