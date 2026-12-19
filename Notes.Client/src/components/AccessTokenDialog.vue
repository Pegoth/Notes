<template>
  <!-- persistent: a click beside it would lose the token -->
  <v-dialog v-model="visible" max-width="100%" persistent width="600px">
    <v-card prepend-icon="mdi-key-outline" :subtitle="created?.connection.name" :title="t('title')">
      <v-card-text v-if="created" class="d-flex flex-column ga-4">
        <v-alert density="compact" :text="t('once')" type="warning" variant="tonal" />
        <CopyField :label="t('token')" :value="created.token" />
        <CopyField :label="t('address')" :value="mcpUrl" />
        <p class="text-body-small text-medium-emphasis">{{ t("usage") }}</p>
        <CopyField :label="t('header')" :value="`Authorization: Bearer ${created.token}`" />
      </v-card-text>

      <v-divider />

      <v-card-actions>
        <v-spacer />
        <v-btn color="primary" :text="t('done')" variant="tonal" @click="visible = false" />
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { AccessTokenCreateResponse } from "@/models/api.ts"

  const visible = defineModel<boolean>({ required: true })

  defineProps<{
    // The new token, which the server can't show again
    created?: AccessTokenCreateResponse
    mcpUrl: string
  }>()

  const { t } = useI18n()
</script>

<i18n lang="json" locale="en">
{
  "title": "Access token created",
  "once": "Copy the token now: it is shown only this once. Anyone who has it can use your notes as you chose, until you disconnect it.",
  "token": "Token",
  "address": "Address",
  "usage": "Enter it in the AI app as a Bearer token or API key. An app that asks for headers needs this one:",
  "header": "Header",
  "done": "Done"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "A hozzáférési token elkészült",
  "once": "Másolja ki most a tokent: csak most az egyszer látható. Akinek megvan, az a kiválasztott módon használhatja a jegyzeteit, amíg nem bontja a kapcsolatot.",
  "token": "Token",
  "address": "Cím",
  "usage": "Adja meg az AI alkalmazásban Bearer tokenként vagy API-kulcsként. Ha az alkalmazás fejléceket kér, erre van szüksége:",
  "header": "Fejléc",
  "done": "Kész"
}
</i18n>
