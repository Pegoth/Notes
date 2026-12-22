<template>
  <v-banner
    v-if="view"
    class="notice-banner"
    :color="view.color"
    :icon="view.icon"
    role="status"
  >
    <v-banner-text>{{ view.text }}</v-banner-text>

    <template #actions>
      <template v-if="loggedOut">
        <v-btn color="primary" :text="t('later')" @click="loggedOut = undefined" />
        <v-btn color="primary" :text="t('changePassword')" variant="tonal" @click="passwordVisible = true" />
      </template>

      <template v-else-if="notice?.kind === 'NewLogin'">
        <v-btn color="primary" :disabled="answering" :text="t('itWasMe')" @click="answer(false)" />

        <v-btn
          color="primary"
          :loading="answering"
          :text="t('logOut')"
          variant="tonal"
          @click="answer(true)"
        />
      </template>

      <v-btn
        v-else
        color="primary"
        :loading="answering"
        :text="t('ok')"
        @click="answer(false)"
      />
    </template>
  </v-banner>

  <ChangePasswordDialog v-model="passwordVisible" @changed="loggedOut = undefined" />
</template>

<script setup lang="ts">
  import type { NoticeData } from "@/models/api.ts"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { useSyncStore } from "@/stores/sync.ts"
  import { describeUserAgent } from "@/utils/userAgent.ts"

  const { t, d } = useI18n()
  const { accountApi } = useApi()
  const sessionStore = useSessionStore()
  const syncStore = useSyncStore()
  const answering = ref(false)
  const passwordVisible = ref(false)
  // The device that was just logged out: whoever used it knows the password
  const loggedOut = ref<string>()

  // One at a time, the oldest first
  const notice = computed(() => syncStore.openNotices[0])

  const view = computed(() => {
    if (loggedOut.value) {
      return { color: "error", icon: "mdi-lock-alert-outline", text: t("loggedOut", { name: loggedOut.value }) }
    }

    if (!notice.value) {
      return undefined
    }

    const name = getName(notice.value)
    const date = d(new Date(notice.value.at), "shortDateTime")
    return notice.value.kind === "DeviceErased"
      ? { color: "success", icon: "mdi-cellphone-remove", text: t("erased", { name, date }) }
      : { color: "warning", icon: "mdi-shield-alert-outline", text: t("newLogin", { device: [name, notice.value.ipAddress, date].filter(Boolean).join(", ") }) }
  })

  function getName(data: NoticeData) {
    return data.deviceName ?? describeUserAgent(data.userAgent) ?? t("unknownDevice")
  }

  async function answer(logOut: boolean) {
    const answered = notice.value
    if (!answered || answering.value) return

    answering.value = true
    try {
      if (logOut) {
        await accountApi.noticeLogOut(answered.id)
        loggedOut.value = getName(answered)
      } else {
        await accountApi.noticeSeen(answered.id)
      }
    } catch(error) {
      if (!(error instanceof ApiError) || error.code !== "NotFound") return

      // Answered on another device meanwhile, maybe the other way
      if (logOut) {
        addAlert({ type: "warning", message: t("alreadyAnswered") })
      }
    } finally {
      answering.value = false
    }

    sessionStore.hideNotice(answered)
  }
</script>

<style scoped>
  /* Its own height above the page, which takes the rest */
  .notice-banner {
    flex: none;
  }

  .notice-banner:not(.v-banner--stacked) :deep(.v-banner-text),
  .notice-banner:not(.v-banner--stacked) :deep(.v-banner-actions) {
    align-self: center;
  }

  /* Vuetify's margins are for buttons under the text */
  .notice-banner:not(.v-banner--stacked) :deep(.v-banner-actions) {
    margin-block: 0;
  }
</style>

<i18n lang="json" locale="en">
{
  "newLogin": "New login: {device}. Was this you?",
  "itWasMe": "It was me",
  "logOut": "Log it out",
  "loggedOut": "{name} was logged out. If it wasn't you, someone knows your password, so change it now.",
  "changePassword": "Change password",
  "later": "Later",
  "erased": "{name} was erased: the notes on it were deleted ({date}).",
  "ok": "OK",
  "unknownDevice": "Unknown device",
  "alreadyAnswered": "This login was already answered on another device. Check your sessions in Settings."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "newLogin": "Új bejelentkezés: {device}. Ön volt az?",
  "itWasMe": "Én voltam",
  "logOut": "Kijelentkeztetés",
  "loggedOut": "{name} kijelentkeztetve. Ha nem Ön volt az, valaki tudja a jelszavát, ezért módosítsa most.",
  "changePassword": "Jelszó módosítása",
  "later": "Később",
  "erased": "{name} törölve: a rajta tárolt jegyzetek törlődtek ({date}).",
  "ok": "OK",
  "unknownDevice": "Ismeretlen eszköz",
  "alreadyAnswered": "Erre a bejelentkezésre egy másik eszközön már válaszoltak. Ellenőrizze a munkameneteit a Beállításokban."
}
</i18n>
