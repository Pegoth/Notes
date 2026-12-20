<template>
  <!-- Settings lists it only where the server lets AI apps connect (Mcp:Enabled), but its address opens it anywhere -->
  <v-card
    v-if="!data?.enabled"
    id="connections"
    :loading="!data && !failed"
    prepend-icon="mdi-connection"
    :title="t('title')"
  >
    <v-card-text v-if="data">{{ t("disabled") }}</v-card-text>

    <v-card-text v-else-if="failed" class="d-flex align-center ga-2">
      {{ t("loadFailed") }}
      <v-btn prepend-icon="mdi-refresh" :text="t('retry')" variant="text" @click="load" />
    </v-card-text>
  </v-card>

  <v-card
    v-else
    id="connections"
    class="connections"
    prepend-icon="mdi-connection"
    :subtitle="t('subtitle')"
    :title="t('title')"
  >
    <v-list v-if="data.connections.length > 0" lines="two">
      <v-list-item
        v-for="connection in data.connections"
        :key="connection.id"
        :prepend-icon="connection.clientId ? 'mdi-robot-outline' : 'mdi-key-outline'"
      >
        <v-list-item-title>{{ connection.name }}</v-list-item-title>
        <v-list-item-subtitle class="connections__details">{{ getAccess(connection) }}</v-list-item-subtitle>
        <v-list-item-subtitle class="connections__details">{{ getDetails(connection) }}</v-list-item-subtitle>

        <template #append>
          <Tooltip location="left" :text="t('edit')">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="t('editOf', { name: connection.name })"
                icon="mdi-pencil-outline"
                variant="text"
                v-bind="tooltipProps"
                @click="startEdit(connection)"
              />
            </template>
          </Tooltip>

          <ConfirmDialog
            confirm-icon="mdi-link-off"
            :confirm-text="t('disconnect')"
            :title="t('disconnect')"
            @confirm="disconnect(connection)"
          >
            <template #activator="{ props: confirmProps }">
              <Tooltip location="left" :text="t('disconnect')">
                <template #activator="{ props: tooltipProps }">
                  <v-btn
                    :aria-label="t('disconnectOf', { name: connection.name })"
                    color="error"
                    icon="mdi-link-off"
                    variant="text"
                    v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                  />
                </template>
              </Tooltip>
            </template>

            {{ t("disconnectMessage", { name: connection.name }) }}
          </ConfirmDialog>
        </template>
      </v-list-item>
    </v-list>

    <v-card-text v-else class="text-medium-emphasis">{{ t("empty") }}</v-card-text>

    <v-divider />

    <v-card-text>
      <div class="text-title-small mb-2">{{ t("connect") }}</div>
      <p class="mb-4">{{ t("connectText") }}</p>

      <CopyField :label="t('address')" :value="data.mcpUrl ?? ''" />

      <div class="connections__clients mt-3">
        <CopyField
          v-for="client in data.clients"
          :key="client.id"
          :label="t('clientId', { name: client.name })"
          :value="client.id"
        />
      </div>

      <p class="text-body-small text-medium-emphasis mt-4">{{ t("tokenText") }}</p>
    </v-card-text>

    <v-divider />

    <v-card-actions>
      <v-spacer />

      <v-btn
        color="primary"
        prepend-icon="mdi-key-plus"
        :text="t('createToken')"
        variant="tonal"
        @click="startCreate"
      />
    </v-card-actions>

    <ConnectionDialog
      v-model="dialogVisible"
      :connection="editing"
      :groups="data.groups"
      @changed="onChanged"
      @created="onCreated"
    />

    <AccessTokenDialog v-model="tokenVisible" :created="created" :mcp-url="data.mcpUrl ?? ''" />
  </v-card>
</template>

<script setup lang="ts">
  import type { AccessTokenCreateResponse, ConnectionData, ConnectionsResponse } from "@/models/api.ts"
  import { mergeProps } from "vue"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { hasGroupLimits, levelOf } from "@/utils/connectionPermissions.ts"

  const { t, d } = useI18n()
  const { connectionsApi } = useApi()
  const appStore = useAppStore()
  const data = ref<ConnectionsResponse>()
  const failed = ref(false)
  const dialogVisible = ref(false)
  // The connection being edited; undefined while creating an access token
  const editing = ref<ConnectionData>()
  const tokenVisible = ref(false)
  const created = ref<AccessTokenCreateResponse>()

  // The token is gone for good once its dialog closes
  watch(tokenVisible, isVisible => {
    if (!isVisible) {
      created.value = undefined
    }
  })

  function getAccess(connection: ConnectionData) {
    const level = t(`levels.${levelOf(connection.permissions.actions)}`)
    return hasGroupLimits(connection.permissions) ? `${level} · ${t("limited")}` : level
  }

  function getDetails(connection: ConnectionData) {
    const lastUsed = t("lastUsed", { date: d(new Date(connection.lastSeenAt), "shortDateTime") })
    const app = connection.clientName ?? t("accessToken")
    return app === connection.name ? lastUsed : `${app} · ${lastUsed}`
  }

  function startCreate() {
    editing.value = undefined
    dialogVisible.value = true
  }

  // Loaded again first: the groups and the permissions may have changed since (the app gets access to the groups it makes)
  async function startEdit(connection: ConnectionData) {
    const id = connection.id
    await load()
    editing.value = data.value?.connections.find(c => c.id === id)
    dialogVisible.value = editing.value !== undefined
  }

  function onChanged(connection: ConnectionData) {
    if (data.value) {
      data.value.connections = data.value.connections.map(c => c.id === connection.id ? connection : c)
    }

    addAlert({ type: "success", message: t("saved") })
  }

  function onCreated(response: AccessTokenCreateResponse) {
    data.value?.connections.unshift(response.connection)
    created.value = response
    tokenVisible.value = true
  }

  async function disconnect(connection: ConnectionData) {
    await connectionsApi.disconnect(connection.id)

    if (data.value) {
      data.value.connections = data.value.connections.filter(c => c.id !== connection.id)
    }

    addAlert({ type: "success", message: t("disconnected", { name: connection.name }) })
  }

  async function load() {
    try {
      data.value = await connectionsApi.list()
      appStore.connectionsEnabled = data.value.enabled
      failed.value = false
    } catch {
      failed.value = true
    }
  }

  onMounted(load)
</script>

<style scoped>
  /* Wrapped on phones instead of cut */
  .connections > :deep(.v-card-item) .v-card-title,
  .connections > :deep(.v-card-item) .v-card-subtitle {
    white-space: normal;
  }

  .connections__details {
    -webkit-line-clamp: none;
  }

  .connections__clients {
    display: grid;
    gap: 12px;
    grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "Connected apps",
  "subtitle": "AI apps that can use your notes",
  "disabled": "This server doesn't let AI apps connect.",
  "loadFailed": "The connected apps couldn't be loaded.",
  "empty": "No app is connected.",
  "levels": {
    "read": "Read only",
    "edit": "Read and edit",
    "full": "Full access",
    "custom": "Custom access"
  },
  "limited": "some groups limited",
  "accessToken": "Access token",
  "lastUsed": "Last used {date}",
  "edit": "Edit",
  "editOf": "Edit {name}",
  "saved": "Saved. It applies from the app's next request.",
  "disconnect": "Disconnect",
  "disconnectOf": "Disconnect {name}",
  "disconnectMessage": "Disconnect {name}? It loses access to your notes at once. What it changed stays.",
  "disconnected": "{name} was disconnected.",
  "connect": "Connect an app",
  "connectText": "Add a connector (MCP server) with this address in the AI app, and the client ID made for that app. It then opens a page here, where you choose what it may do.",
  "address": "Address",
  "clientId": "Client ID for {name}",
  "tokenText": "For an app that isn't listed here, or for a script, create an access token.",
  "createToken": "Create access token"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Csatlakoztatott alkalmazások",
  "subtitle": "AI alkalmazások, amelyek használhatják a jegyzeteit",
  "disabled": "Ez a szerver nem engedi az AI alkalmazások csatlakozását.",
  "loadFailed": "Nem sikerült betölteni a csatlakoztatott alkalmazásokat.",
  "empty": "Nincs csatlakoztatott alkalmazás.",
  "levels": {
    "read": "Csak olvasás",
    "edit": "Olvasás és szerkesztés",
    "full": "Teljes hozzáférés",
    "custom": "Egyéni hozzáférés"
  },
  "limited": "egyes csoportok korlátozva",
  "accessToken": "Hozzáférési token",
  "lastUsed": "Utoljára használva: {date}",
  "edit": "Szerkesztés",
  "editOf": "Szerkesztés: {name}",
  "saved": "Mentve. Az alkalmazás következő kérésétől érvényes.",
  "disconnect": "Kapcsolat bontása",
  "disconnectOf": "Kapcsolat bontása: {name}",
  "disconnectMessage": "Bontja a kapcsolatot ezzel: {name}? Azonnal elveszíti a hozzáférését a jegyzeteihez. Amit módosított, az megmarad.",
  "disconnected": "A kapcsolat bontva: {name}.",
  "connect": "Alkalmazás csatlakoztatása",
  "connectText": "Vegyen fel az AI alkalmazásban egy csatlakozót (MCP-szervert) ezzel a címmel és az adott alkalmazáshoz tartozó ügyfél-azonosítóval. Az alkalmazás ezután megnyit itt egy oldalt, ahol kiválaszthatja, mit tehet.",
  "address": "Cím",
  "clientId": "Ügyfél-azonosító: {name}",
  "tokenText": "Az itt nem szereplő alkalmazásokhoz és a szkriptekhez hozzon létre hozzáférési tokent.",
  "createToken": "Hozzáférési token létrehozása"
}
</i18n>
