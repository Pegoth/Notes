<template>
  <v-dialog v-model="visible" max-width="100%" scrollable width="600px">
    <v-card
      :prepend-icon="connection ? 'mdi-connection' : 'mdi-key-plus'"
      :subtitle="connection ? (connection.clientName ?? t('accessToken')) : t('addSubtitle')"
      :title="connection ? t('editTitle') : t('addTitle')"
    >
      <v-divider />

      <v-card-text>
        <v-form id="connection-form" :key="formKey" @submit.prevent="save">
          <ConnectionNameField v-model="name" :autofocus="!connection" />
          <ConnectionPermissions v-model="permissions" class="mt-4" :groups="groups" />
        </v-form>
      </v-card-text>

      <v-divider />

      <v-card-actions>
        <v-spacer />
        <v-btn :disabled="saving" :text="t('cancel')" variant="plain" @click="visible = false" />

        <v-btn
          color="primary"
          form="connection-form"
          :loading="saving"
          :text="connection ? t('save') : t('add')"
          type="submit"
          variant="tonal"
        />
      </v-card-actions>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { AccessTokenCreateResponse, ConnectionData, ConnectionGroupOptionData } from "@/models/api.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { useApi } from "@/services/api.ts"
  import { defaultPermissions } from "@/utils/connectionPermissions.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    // The connection to change; undefined creates an access token
    connection?: ConnectionData
    groups: ConnectionGroupOptionData[]
  }>()

  const emits = defineEmits<{
    (e: "changed", connection: ConnectionData): void
    (e: "created", response: AccessTokenCreateResponse): void
  }>()

  const { t } = useI18n()
  const { connectionsApi } = useApi()
  const formKey = ref(0)
  const name = ref("")
  const permissions = ref(defaultPermissions())
  const saving = ref(false)

  // Start from the connection every time
  watch(visible, isVisible => {
    if (isVisible) {
      name.value = props.connection?.name ?? ""
      permissions.value = props.connection?.permissions ?? defaultPermissions()
      formKey.value++
    }
  })

  async function save(event: SubmitEventPromise) {
    if (saving.value || !(await event).valid) return

    saving.value = true
    try {
      const request = { name: name.value.trim(), permissions: permissions.value }
      if (props.connection) {
        emits("changed", await connectionsApi.update(props.connection.id, request))
      } else {
        emits("created", await connectionsApi.createToken(request))
      }

      visible.value = false
    } catch {
      // Already reported, or the password prompt was cancelled: the dialog stays open with what was entered
    } finally {
      saving.value = false
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "addTitle": "New access token",
  "addSubtitle": "For AI apps and scripts that can send a token",
  "add": "Create",
  "editTitle": "Edit connection",
  "accessToken": "Access token"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "addTitle": "Új hozzáférési token",
  "addSubtitle": "Olyan AI alkalmazásokhoz és szkriptekhez, amelyek tokent tudnak küldeni",
  "add": "Létrehozás",
  "editTitle": "Kapcsolat szerkesztése",
  "accessToken": "Hozzáférési token"
}
</i18n>
