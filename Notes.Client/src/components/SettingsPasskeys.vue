<template>
  <!-- Hidden where the server has passkeys turned off. Offline its last answer counts. -->
  <v-card
    v-if="appStore.passkeysEnabled"
    id="passkeys"
    prepend-icon="mdi-fingerprint"
    :subtitle="t('subtitle')"
    :title="t('title')"
  >
    <v-progress-linear v-if="!data && !failed" indeterminate />

    <v-card-text v-if="failed" class="d-flex align-center ga-2">
      {{ t("loadFailed") }}
      <v-btn prepend-icon="mdi-refresh" :text="t('retry')" variant="text" @click="load" />
    </v-card-text>

    <template v-else-if="data">
      <v-list v-if="data.passkeys.length > 0" lines="two">
        <v-list-item v-for="passkey in data.passkeys" :key="passkey.id" prepend-icon="mdi-key-variant">
          <v-list-item-title>{{ passkey.name }}</v-list-item-title>
          <v-list-item-subtitle>{{ getDetails(passkey) }}</v-list-item-subtitle>

          <template #append>
            <ConfirmDialog
              confirm-icon="mdi-delete"
              :confirm-text="t('delete')"
              :title="t('deleteTitle')"
              @confirm="remove(passkey)"
            >
              <template #activator="{ props: confirmProps }">
                <Tooltip location="left" :text="t('delete')">
                  <template #activator="{ props: tooltipProps }">
                    <v-btn
                      :aria-label="t('deleteOf', { name: passkey.name })"
                      color="error"
                      icon="mdi-delete-outline"
                      variant="text"
                      v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                    />
                  </template>
                </Tooltip>
              </template>

              {{ t("deleteMessage", { name: passkey.name }) }}
            </ConfirmDialog>
          </template>
        </v-list-item>
      </v-list>

      <v-card-text v-else>{{ t("empty") }}</v-card-text>

      <!-- It changes only once the dialog confirmed it, so the click itself does nothing -->
      <v-switch
        v-if="hasTwoFactor"
        class="px-4 pb-2"
        color="primary"
        hide-details
        :label="t('askForCode')"
        :model-value="data.asksForCode"
        @click.prevent="startConfirm"
      />
    </template>

    <v-divider />

    <v-card-text v-if="!canUsePasskeys" class="text-medium-emphasis">{{ isNativeApp ? t("unsupportedApp") : t("unsupported") }}</v-card-text>

    <v-card-actions v-else>
      <v-spacer />

      <v-btn
        color="primary"
        :disabled="!data"
        prepend-icon="mdi-plus"
        :text="t('add')"
        variant="tonal"
        @click="addVisible = true"
      />
    </v-card-actions>

    <PasskeyAddDialog v-model="addVisible" :has-two-factor="hasTwoFactor" />
    <TwoFactorConfirmDialog v-model="confirmVisible" :action="action" />
  </v-card>
</template>

<script setup lang="ts">
  import type { PasskeyData, PasskeysResponse } from "@/models/api.ts"
  import { mergeProps } from "vue"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { isNativeApp } from "@/services/native.ts"
  import { canUsePasskeys } from "@/services/passkeys.ts"
  import { useAppStore } from "@/stores/app.ts"

  const { t, d } = useI18n()
  const { accountApi } = useApi()
  const appStore = useAppStore()
  const data = ref<PasskeysResponse>()
  const failed = ref(false)
  const addVisible = ref(false)
  const action = ref<"askAfterPasskey" | "skipAfterPasskey">("skipAfterPasskey")
  const confirmVisible = ref(false)

  // Without two-factor authentication there is no code to ask for
  const hasTwoFactor = computed(() => typeof data.value?.asksForCode === "boolean")

  function getDetails(passkey: PasskeyData) {
    const added = t("added", { date: d(new Date(passkey.createdAt), "shortDateTime") })
    return passkey.lastUsedAt
      ? `${added} · ${t("lastUsed", { date: d(new Date(passkey.lastUsedAt), "shortDateTime") })}`
      : added
  }

  function startConfirm() {
    action.value = data.value?.asksForCode ? "skipAfterPasskey" : "askAfterPasskey"
    confirmVisible.value = true
  }

  async function remove(passkey: PasskeyData) {
    await accountApi.deletePasskey(passkey.id)

    if (data.value) {
      data.value.passkeys = data.value.passkeys.filter(p => p.id !== passkey.id)
    }

    addAlert({ type: "success", message: t("deleted", { name: passkey.name }) })
  }

  async function load() {
    try {
      data.value = await accountApi.passkeys()
      appStore.passkeysEnabled = data.value.enabled
      failed.value = false
    } catch {
      failed.value = true
    }
  }

  // Also after a cancelled or failed change: it may have been changed elsewhere
  watch([addVisible, confirmVisible], visible => {
    if (!visible.includes(true)) {
      void load()
    }
  })

  onMounted(load)
</script>

<i18n lang="json" locale="en">
{
  "title": "Passkeys",
  "subtitle": "Log in with your fingerprint, face or screen lock",
  "loadFailed": "The passkeys couldn't be loaded.",
  "empty": "You have no passkeys. One is enough for all devices that share a password manager, such as your phone's app and its browser.",
  "added": "Added {date}",
  "lastUsed": "last used {date}",
  "askForCode": "Ask for a two-factor code after a passkey when logging in",
  "add": "Add a passkey",
  "deleteOf": "Delete {name}",
  "deleteTitle": "Delete passkey",
  "deleteMessage": "Delete {name}? You can't log in with it any more. Your password manager may keep offering it until you delete it there too.",
  "deleted": "{name} was deleted.",
  "unsupported": "Passkeys can't be used here. They need https, the server's name instead of its IP address, and a browser that knows them.",
  "unsupportedApp": "Passkeys can't be used in this version of the app. Update Notes and Android System WebView."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Azonosítókulcsok",
  "subtitle": "Bejelentkezés ujjlenyomattal, arccal vagy képernyőzárral",
  "loadFailed": "Nem sikerült betölteni az azonosítókulcsokat.",
  "empty": "Nincs azonosítókulcsa. Egy elég minden eszközhöz, amely ugyanazt a jelszókezelőt használja, például a telefon alkalmazásához és böngészőjéhez.",
  "added": "Hozzáadva: {date}",
  "lastUsed": "utoljára használva: {date}",
  "askForCode": "Bejelentkezéskor az azonosítókulcs után is kérjen kétlépcsős kódot",
  "add": "Azonosítókulcs hozzáadása",
  "deleteOf": "Törlés: {name}",
  "deleteTitle": "Azonosítókulcs törlése",
  "deleteMessage": "Törli ezt: {name}? Többé nem jelentkezhet be vele. A jelszókezelője továbbra is felajánlhatja, amíg ott is nem törli.",
  "deleted": "{name} törölve.",
  "unsupported": "Itt nem használhatók azonosítókulcsok. Ehhez https, az IP-cím helyett a szerver neve és egy ezt ismerő böngésző kell.",
  "unsupportedApp": "Az alkalmazás ezen verziójában nem használhatók azonosítókulcsok. Frissítse a Notest és az Android System WebView-t."
}
</i18n>
