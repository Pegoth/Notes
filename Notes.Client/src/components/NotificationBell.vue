<template>
  <v-menu v-model="visible" :close-on-content-click="false" location="bottom end">
    <template #activator="{ props }">
      <v-btn :aria-label="t('open', unread.length)" icon v-bind="props">
        <v-badge color="error" :content="unread.length" max="99" :model-value="unread.length > 0">
          <v-icon icon="mdi-bell-outline" />
        </v-badge>
      </v-btn>
    </template>

    <v-card class="notification-bell" max-width="100%" width="440px">
      <div class="notification-bell__header">
        <span class="text-title-medium">{{ t("title") }}</span>
        <v-spacer />

        <v-btn
          v-if="unread.length > 0"
          :disabled="!online"
          :loading="readingAll"
          prepend-icon="mdi-check-all"
          size="small"
          :text="t('readAll')"
          variant="text"
          @click="readAll"
        />
      </div>

      <v-divider />
      <p v-if="notices.length === 0" class="notification-bell__empty">{{ t("empty") }}</p>
      <p v-else-if="!online" class="notification-bell__offline">{{ t("offline") }}</p>

      <ul class="notification-bell__list">
        <li
          v-for="notice in notices"
          :key="notice.id"
          class="notification"
          :class="{ 'notification--unread': !notice.read }"
        >
          <v-icon class="notification__icon" :color="notice.view.color" :icon="notice.view.icon" />

          <div class="notification__content">
            <div class="notification__title">
              {{ notice.title }}
              <span v-if="!notice.read" class="d-sr-only">({{ t("unread") }})</span>
            </div>

            <div>{{ notice.text }}</div>
            <div class="text-medium-emphasis text-body-small">{{ notice.date }}</div>

            <div v-if="notice.view.actions.length > 0" class="notification__actions">
              <v-btn
                v-for="(action, index) in notice.view.actions"
                :key="action"
                :color="index === notice.view.actions.length - 1 ? 'primary' : undefined"
                :disabled="!online || (busyId === notice.id && busyAction !== action)"
                :loading="busyId === notice.id && busyAction === action"
                size="small"
                :text="t(`actions.${action}`)"
                variant="tonal"
                @click="act(notice, action)"
              />
            </div>
          </div>

          <div class="notification__buttons">
            <Tooltip location="left" :text="t('dismiss')">
              <template #activator="{ props }">
                <v-btn
                  :aria-label="t('dismiss')"
                  density="comfortable"
                  :disabled="!online || busyId === notice.id"
                  icon="mdi-close"
                  size="small"
                  v-bind="props"
                  variant="text"
                  @click="dismiss(notice)"
                />
              </template>
            </Tooltip>

            <Tooltip v-if="!notice.read" location="left" :text="t('read')">
              <template #activator="{ props }">
                <v-btn
                  :aria-label="t('read')"
                  density="comfortable"
                  :disabled="!online"
                  icon="mdi-check"
                  size="small"
                  v-bind="props"
                  variant="text"
                  @click="read([notice])"
                />
              </template>
            </Tooltip>
          </div>
        </li>
      </ul>
    </v-card>
  </v-menu>

  <!-- Whoever used the device that was just logged out knows the password, or can use a passkey -->
  <v-dialog v-model="warningVisible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-lock-alert-outline" :title="t('loggedOutTitle')">
      <v-card-text>{{ t(appStore.passkeysEnabled ? "loggedOutPasskeys" : "loggedOut", { name: loggedOutDevice }) }}</v-card-text>
      <v-divider />

      <v-card-actions>
        <v-spacer />
        <v-btn :text="t('later')" variant="plain" @click="warningVisible = false" />
        <v-btn color="primary" :text="t('changePassword')" variant="tonal" @click="warningVisible = false; passwordVisible = true" />
      </v-card-actions>
    </v-card>
  </v-dialog>

  <ChangePasswordDialog v-model="passwordVisible" />
</template>

<script setup lang="ts">
  import type { NoticeData } from "@/models/api.ts"
  import { useOnline } from "@vueuse/core"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { useSyncStore } from "@/stores/sync.ts"
  import { getNoticeView, type NoticeAction } from "@/utils/notices.ts"
  import { describeUserAgent } from "@/utils/userAgent.ts"

  const { t, d } = useI18n()
  const { accountApi } = useApi()
  const appStore = useAppStore()
  const sessionStore = useSessionStore()
  const syncStore = useSyncStore()
  const router = useRouter()
  const online = useOnline()
  const visible = ref(false)
  const readingAll = ref(false)
  // The notification that is being answered, and how
  const busyId = ref<number>()
  const busyAction = ref<NoticeAction>()
  const warningVisible = ref(false)
  const passwordVisible = ref(false)
  const loggedOutDevice = ref("")

  const notices = computed(() => syncStore.openNotices.map(notice => ({
    ...notice,
    view: getNoticeView(notice.kind),
    title: t(`${notice.kind}.title`),
    text: t(`${notice.kind}.text`, { device: [getDeviceName(notice), notice.ipAddress].filter(Boolean).join(", ") }),
    date: d(new Date(notice.at), "shortDateTime")
  })))

  const unread = computed(() => syncStore.openNotices.filter(notice => !notice.read))

  function getDeviceName(notice: NoticeData) {
    return notice.deviceName ?? describeUserAgent(notice.userAgent) ?? t("unknownDevice")
  }

  async function read(list: NoticeData[]) {
    await accountApi.noticesRead(list.map(notice => notice.id))
    // At once, and also where the server keeps them unread for the other devices
    sessionStore.markNoticesRead(list)
  }

  async function readAll() {
    readingAll.value = true
    try {
      await read(unread.value)
    } finally {
      readingAll.value = false
    }
  }

  async function dismiss(notice: NoticeData, action?: NoticeAction) {
    if (busyId.value !== undefined) return

    busyId.value = notice.id
    busyAction.value = action
    try {
      if (action === "logOut") {
        await accountApi.noticeLogOut(notice.id)
        loggedOutDevice.value = getDeviceName(notice)
        visible.value = false
        warningVisible.value = true
      } else {
        await accountApi.noticeSeen(notice.id)
      }
    } catch(error) {
      if (!(error instanceof ApiError) || error.code !== "NotFound") return

      // Answered on another device meanwhile, maybe the other way
      if (action) {
        addAlert({ type: "warning", message: t("alreadyAnswered") })
      }
    } finally {
      busyId.value = undefined
      busyAction.value = undefined
    }

    sessionStore.hideNotice(notice)
  }

  async function act(notice: NoticeData, action: NoticeAction) {
    if (action === "showPasskeys") {
      visible.value = false
      await router.push("/settings/account")
    } else {
      await dismiss(notice, action)
    }
  }
</script>

<style scoped>
  .notification-bell {
    display: flex;
    flex-direction: column;
    /* The menu ends above the bottom of the screen */
    max-height: min(640px, calc(100dvh - 88px));
  }

  .notification-bell__header {
    align-items: center;
    display: flex;
    flex: none;
    min-height: 48px;
    padding: 4px 8px 4px 16px;
  }

  .notification-bell__empty {
    color: rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
    margin: 0;
    padding: 24px 16px;
    text-align: center;
  }

  .notification-bell__offline {
    color: rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
    flex: none;
    margin: 0;
    padding: 8px 16px;
  }

  .notification-bell__list {
    list-style: none;
    margin: 0;
    overflow-y: auto;
    padding: 0;
  }

  .notification {
    border-inline-start: 4px solid transparent;
    display: flex;
    gap: 12px;
    overflow-wrap: anywhere;
    padding: 12px 4px 12px 12px;
  }

  .notification + .notification {
    border-top: thin solid rgba(var(--v-border-color), var(--v-border-opacity));
  }

  .notification--unread {
    background-color: rgba(var(--v-theme-primary), 0.08);
    border-inline-start-color: rgb(var(--v-theme-primary));
  }

  .notification__icon {
    flex: none;
  }

  .notification__content {
    flex: 1 1 0;
    min-width: 0;
  }

  .notification--unread .notification__title {
    font-weight: 700;
  }

  .notification__actions {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
    margin-top: 8px;
  }

  .notification__buttons {
    display: flex;
    flex: none;
    flex-direction: column;
  }
</style>

<i18n lang="json" locale="en">
{
  "open": "Notifications | Notifications, 1 unread | Notifications, {n} unread",
  "title": "Notifications",
  "empty": "No notifications",
  "offline": "You are offline. The buttons work again once there is a connection.",
  "unread": "unread",
  "read": "Mark as read",
  "readAll": "Mark all as read",
  "dismiss": "Dismiss",
  "NewLogin": {
    "title": "New login",
    "text": "{device}. Was this you?"
  },
  "PasskeyAdded": {
    "title": "New passkey",
    "text": "{device}. If you didn't add it, delete it and change your password."
  },
  "DeviceErased": {
    "title": "Device erased",
    "text": "{device}. The notes on it were deleted."
  },
  "actions": {
    "itWasMe": "It was me",
    "logOut": "Log it out",
    "showPasskeys": "Show passkeys"
  },
  "loggedOutTitle": "The device was logged out",
  "loggedOut": "{name} was logged out. If it wasn't you, someone knows your password, so change it now.",
  "loggedOutPasskeys": "{name} was logged out. If it wasn't you, someone knows your password or can use one of your passkeys. Change the password now, and check your passkeys in Settings, Account.",
  "changePassword": "Change password",
  "later": "Later",
  "unknownDevice": "Unknown device",
  "alreadyAnswered": "This login was already answered on another device. Check your sessions in Settings."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "open": "Értesítések | Értesítések, {n} olvasatlan | Értesítések, {n} olvasatlan",
  "title": "Értesítések",
  "empty": "Nincsenek értesítések",
  "offline": "Nincs kapcsolat. A gombok újra működnek, amint lesz.",
  "unread": "olvasatlan",
  "read": "Megjelölés olvasottként",
  "readAll": "Mind olvasott",
  "dismiss": "Elvetés",
  "NewLogin": {
    "title": "Új bejelentkezés",
    "text": "{device}. Ön volt az?"
  },
  "PasskeyAdded": {
    "title": "Új azonosítókulcs",
    "text": "{device}. Ha nem Ön adta hozzá, törölje, és módosítsa a jelszavát."
  },
  "DeviceErased": {
    "title": "Eszköz törölve",
    "text": "{device}. A rajta tárolt jegyzetek törlődtek."
  },
  "actions": {
    "itWasMe": "Én voltam",
    "logOut": "Kijelentkeztetés",
    "showPasskeys": "Azonosítókulcsok"
  },
  "loggedOutTitle": "Az eszköz kijelentkeztetve",
  "loggedOut": "{name} kijelentkeztetve. Ha nem Ön volt az, valaki tudja a jelszavát, ezért módosítsa most.",
  "loggedOutPasskeys": "{name} kijelentkeztetve. Ha nem Ön volt az, valaki tudja a jelszavát, vagy használni tudja az egyik azonosítókulcsát. Módosítsa most a jelszavát, és ellenőrizze az azonosítókulcsait a Beállítások Fiók részében.",
  "changePassword": "Jelszó módosítása",
  "later": "Később",
  "unknownDevice": "Ismeretlen eszköz",
  "alreadyAnswered": "Erre a bejelentkezésre egy másik eszközön már válaszoltak. Ellenőrizze a munkameneteit a Beállításokban."
}
</i18n>
