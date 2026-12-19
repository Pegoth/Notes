<template>
  <PageTitle :title="t('pages./connect')" />

  <div class="page overflow-y-auto">
    <div class="connect mx-auto pa-4 w-100">
      <!-- The request can't be answered. The reason is never taken from the address, which anyone can write. -->
      <v-empty-state v-if="problem" icon="mdi-link-off" :text="t(`problems.${problem}.text`)" :title="t(`problems.${problem}.title`)">
        <template #actions>
          <v-btn prepend-icon="mdi-note-multiple-outline" :text="t('toNotes')" to="/" variant="tonal" />
        </template>
      </v-empty-state>

      <!-- A cancelled password prompt, or offline -->
      <v-empty-state v-else-if="failed" icon="mdi-shield-lock-outline" :text="t('loadFailed')">
        <template #actions>
          <v-btn :text="t('deny')" variant="plain" @click="deny" />
          <v-btn prepend-icon="mdi-refresh" :text="t('retry')" variant="tonal" @click="load" />
        </template>
      </v-empty-state>

      <v-card v-else-if="data" prepend-icon="mdi-connection" :subtitle="t('signedInAs', { name: sessionStore.userName })" :title="t('title', { app: data.client.name })">
        <v-form @submit.prevent="allow">
          <v-card-text>
            <v-alert
              v-if="route.query.expired"
              class="mb-4"
              density="compact"
              :text="t('expired')"
              type="info"
              variant="tonal"
            />

            <v-alert
              class="mb-4"
              density="compact"
              icon="mdi-shield-alert-outline"
              :text="isLocal ? t('warningLocal', { app: data.client.name }) : t('warning', { app: data.client.name, host: redirectHost })"
              type="warning"
              variant="tonal"
            />

            <ConnectionNameField v-model="name" />

            <p v-if="replaced" class="text-body-small mt-2 px-4">
              <v-icon icon="mdi-swap-horizontal" size="small" />
              {{ t("replaces", { name: replaced.name, date: d(new Date(replaced.lastSeenAt), "shortDateTime") }) }}
            </p>

            <ConnectionPermissions v-model="permissions" class="mt-4" :groups="data.groups" />
            <p class="text-body-small text-medium-emphasis mt-4">{{ t("later") }}</p>
          </v-card-text>

          <v-divider />

          <v-card-actions>
            <v-spacer />
            <v-btn :disabled="allowing" :text="t('deny')" variant="plain" @click="deny" />

            <v-btn
              color="primary"
              :loading="allowing"
              prepend-icon="mdi-check"
              :text="t('allow')"
              type="submit"
              variant="tonal"
            />
          </v-card-actions>
        </v-form>
      </v-card>

      <v-progress-linear v-else indeterminate />
    </div>
  </div>
</template>

<script setup lang="ts">
  import type { ConnectionRequestResponse } from "@/models/api.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { useApi } from "@/services/api.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { defaultPermissions } from "@/utils/connectionPermissions.ts"
  import { getAuthorizeUrl, getConnectProblem, getRedirectHost, isLoopback } from "@/utils/connectRequest.ts"

  // Where /api/OAuth/Authorize sends the browser with an AI app's request, unchanged. Allow and Deny go back there with the answer.
  const { t, d } = useI18n()
  const { connectionsApi } = useApi()
  const sessionStore = useSessionStore()
  const route = useRoute()
  const data = ref<ConnectionRequestResponse>()
  const failed = ref(false)
  const allowing = ref(false)
  const name = ref("")
  const permissions = ref(defaultPermissions())

  // The address as it is: the server compares the request with the one that is approved
  const params = new URLSearchParams(location.search)
  const problem = getConnectProblem(params)
  const redirectHost = getRedirectHost(params)
  const isLocal = isLoopback(redirectHost)

  // The server replaces a connection of the same app and name
  const replaced = computed(() => data.value?.connections.find(c => c.name === name.value.trim()))

  async function load() {
    failed.value = false
    try {
      const response = await connectionsApi.request(params.get("client_id")!)

      // Connecting again starts from what was allowed before
      const earlier = response.connections.find(c => c.name === response.client.name)
      name.value = response.client.name
      permissions.value = earlier?.permissions ?? defaultPermissions()
      data.value = response
    } catch {
      failed.value = true
    }
  }

  async function allow(event: SubmitEventPromise) {
    if (allowing.value || !(await event).valid) return

    allowing.value = true
    try {
      const { ticket } = await connectionsApi.approve({
        clientId: params.get("client_id")!,
        redirectUri: params.get("redirect_uri")!,
        codeChallenge: params.get("code_challenge")!,
        name: name.value.trim(),
        permissions: permissions.value
      })

      // The button keeps loading until the browser has left
      location.assign(getAuthorizeUrl(params, { ticket }))
    } catch {
      // Already reported
      allowing.value = false
    }
  }

  function deny() {
    location.assign(getAuthorizeUrl(params, { denied: "true" }))
  }

  if (!problem) {
    void load()
  }
</script>

<style scoped>
  .connect {
    max-width: 632px;
  }

  .connect :deep(.v-card-title) {
    white-space: normal;
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "{app} wants to use your notes",
  "signedInAs": "Signed in as {name}",
  "warning": "Continue only if you have just started this in {app}. The access goes to {host}.",
  "warningLocal": "Continue only if you have just started this in {app}. The access goes to an app on this device.",
  "expired": "The approval took too long. Please choose again.",
  "replaces": "This replaces the connection \"{name}\", last used {date}. Use another name to keep both.",
  "later": "You can change this or disconnect the app any time in Settings, under Connected apps.",
  "allow": "Allow",
  "deny": "Deny",
  "loadFailed": "The request couldn't be loaded.",
  "toNotes": "To my notes",
  "problems": {
    "client": {
      "title": "Unknown app",
      "text": "This app isn't set up on this server. Check the client ID you entered in it, or ask the owner of the server to add the app."
    },
    "request": {
      "title": "The app's request is invalid",
      "text": "Nothing was connected. Start connecting again in the app."
    }
  }
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "{app} használni szeretné a jegyzeteit",
  "signedInAs": "Bejelentkezve: {name}",
  "warning": "Csak akkor folytassa, ha most indította el ezt itt: {app}. A hozzáférést ez az oldal kapja: {host}.",
  "warningLocal": "Csak akkor folytassa, ha most indította el ezt itt: {app}. A hozzáférést egy ezen az eszközön futó alkalmazás kapja.",
  "expired": "A jóváhagyás túl sokáig tartott. Válasszon újra.",
  "replaces": "Ez lecseréli a(z) „{name}” kapcsolatot (utoljára használva: {date}). Ha mindkettőt meg szeretné tartani, adjon meg másik nevet.",
  "later": "Ezt bármikor módosíthatja, és a kapcsolatot is bonthatja a Beállítások Csatlakoztatott alkalmazások részében.",
  "allow": "Engedélyezés",
  "deny": "Elutasítás",
  "loadFailed": "Nem sikerült betölteni a kérést.",
  "toNotes": "A jegyzeteimhez",
  "problems": {
    "client": {
      "title": "Ismeretlen alkalmazás",
      "text": "Ez az alkalmazás nincs beállítva ezen a szerveren. Ellenőrizze az alkalmazásban megadott ügyfél-azonosítót, vagy kérje meg a szerver tulajdonosát, hogy vegye fel az alkalmazást."
    },
    "request": {
      "title": "Az alkalmazás kérése érvénytelen",
      "text": "Nem jött létre kapcsolat. Indítsa újra a csatlakoztatást az alkalmazásban."
    }
  }
}
</i18n>
