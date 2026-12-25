<template>
  <!-- The invisible scrim takes the click that closes the menu, so it doesn't open a note as well -->
  <v-menu v-model="visible" :close-on-content-click="false" location="bottom end" scrim="transparent">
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
              <template v-for="(action, index) in notice.view.actions" :key="action">
                <ConfirmDialog v-if="isConfirmed(action)" v-bind="confirmProps(notice, action)" @confirm="act(notice, action)">
                  <template #activator="{ props }">
                    <v-btn v-bind="mergeProps(actionProps(notice, action, index), props)" />
                  </template>

                  {{ confirmText(notice, action) }}
                </ConfirmDialog>

                <v-btn v-else v-bind="actionProps(notice, action, index)" @click="act(notice, action)" />
              </template>
            </div>
          </div>

          <div class="notification__buttons">
            <!-- An invitation that is dismissed is declined, so that asks first too -->
            <ConfirmDialog v-if="notice.kind === 'ShareInvited'" v-bind="confirmProps(notice, 'decline')" @confirm="act(notice, 'decline')">
              <template #activator="{ props: dialogProps }">
                <Tooltip location="left" :text="t('dismiss')">
                  <template #activator="{ props }">
                    <v-btn v-bind="mergeProps(dismissProps(notice), dialogProps, props ?? {})" />
                  </template>
                </Tooltip>
              </template>

              {{ confirmText(notice, "decline") }}
            </ConfirmDialog>

            <Tooltip v-else location="left" :text="t('dismiss')">
              <template #activator="{ props }">
                <v-btn v-bind="mergeProps(dismissProps(notice), props ?? {})" @click="dismiss(notice)" />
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

  <!-- Whoever used the device that was just logged out, or connected the app, knows the password or can use a passkey -->
  <v-dialog v-model="warningVisible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-lock-alert-outline" :title="t(`${warning.kind}Title`)">
      <v-card-text>{{ t(appStore.passkeysEnabled ? `${warning.kind}Passkeys` : warning.kind, { name: warning.name }) }}</v-card-text>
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
  import { mergeProps } from "vue"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { useSyncStore } from "@/stores/sync.ts"
  import { confirmations, type ConfirmedAction, getNoticeView, isConfirmed, type NoticeAction } from "@/utils/notices.ts"
  import { describeUserAgent } from "@/utils/userAgent.ts"

  const { t, d } = useI18n()
  const { accountApi, sharesApi } = useApi()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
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
  // What the user said wasn't them: the device or the app
  const warning = ref<{ kind: "loggedOut" | "disconnected", name: string }>({ kind: "loggedOut", name: "" })
  const answers = { accept: "Accept", decline: "Decline", ignore: "Ignore" } as const

  const notices = computed(() => syncStore.openNotices.map(notice => ({
    ...notice,
    view: getNoticeView(notice.kind),
    title: t(`${notice.kind}.title`),
    text: getText(notice),
    date: d(new Date(notice.at), "shortDateTime")
  })))

  function getText(notice: NoticeData) {
    const texts = [t(`${notice.kind}.${notice.endReason ?? "text"}`, {
      device: [getDeviceName(notice), notice.ipAddress].filter(Boolean).join(", "),
      ...namesOf(notice)
    })]

    if (notice.kind === "ShareInvited") {
      texts.push(notice.canEdit ? t("ShareInvited.edit") : t("ShareInvited.read"))
      if (notice.expiresAt) {
        texts.push(t("ShareInvited.until", { date: d(new Date(notice.expiresAt), "shortDateTime") }))
      }
    }

    return texts.join(" ")
  }

  // The other user and the note of a notification about sharing, and the connected app. The texts quote the title and the app
  function namesOf(notice: NoticeData) {
    return { name: notice.userName ?? "", note: notice.noteTitle?.trim() || t("untitled"), app: notice.connectionName ?? "" }
  }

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

  // #region Buttons
  function actionProps(notice: NoticeData & { view: { actions: NoticeAction[] } }, action: NoticeAction, index: number) {
    return {
      color: index === notice.view.actions.length - 1 ? "primary" : undefined,
      disabled: !online.value || (busyId.value === notice.id && busyAction.value !== action),
      loading: busyId.value === notice.id && busyAction.value === action,
      size: "small",
      text: t(`actions.${action}`),
      variant: "tonal" as const
    }
  }

  function dismissProps(notice: NoticeData) {
    return {
      "aria-label": t("dismiss"),
      "density": "comfortable" as const,
      "disabled": !online.value || busyId.value === notice.id,
      "icon": "mdi-close",
      "size": "small",
      "variant": "text" as const
    }
  }

  function confirmProps(notice: NoticeData, action: ConfirmedAction) {
    return {
      title: t(`confirm.${action}.title`, namesOf(notice)),
      confirmColor: confirmations[action].color,
      confirmIcon: confirmations[action].icon,
      confirmText: t(`actions.${action}`)
    }
  }

  function confirmText(notice: NoticeData, action: ConfirmedAction) {
    const text = t(`confirm.${action}.text`, { ...namesOf(notice), device: getDeviceName(notice) })
    return action === "accept" ? `${text} ${notice.canEdit ? t("confirm.accept.edit", namesOf(notice)) : t("confirm.accept.read", namesOf(notice))}` : text
  }
  // #endregion

  async function dismiss(notice: NoticeData, action?: NoticeAction) {
    if (busyId.value !== undefined) return

    busyId.value = notice.id
    busyAction.value = action
    try {
      switch (action) {
        case "logOut": {
          await accountApi.noticeLogOut(notice.id)
          warn("loggedOut", getDeviceName(notice))
          break
        }
        case "disconnect": {
          await accountApi.noticeDisconnect(notice.id)
          warn("disconnected", notice.connectionName ?? "")
          break
        }
        default: {
          await accountApi.noticeSeen(notice.id)
        }
      }
    } catch(error) {
      if (!(error instanceof ApiError) || error.code !== "NotFound") return

      // Answered on another device meanwhile, maybe the other way
      if (action) {
        addAlert({ type: "warning", message: t(notice.kind === "ConnectionAdded" ? "alreadyAnsweredApp" : "alreadyAnswered") })
      }
    } finally {
      busyId.value = undefined
      busyAction.value = undefined
    }

    sessionStore.hideNotice(notice)
  }

  function warn(kind: typeof warning.value.kind, name: string) {
    warning.value = { kind, name }
    visible.value = false
    warningVisible.value = true
  }

  async function act(notice: NoticeData, action: NoticeAction) {
    switch (action) {
      case "showPasskeys": {
        visible.value = false
        await router.push("/settings/account")
        break
      }
      case "itWasMe":
      case "logOut":
      case "disconnect": {
        await dismiss(notice, action)
        break
      }
      default: {
        await answer(notice, action)
      }
    }
  }

  // The buttons of the notifications about shared notes
  async function answer(notice: NoticeData, action: Exclude<ConfirmedAction, "logOut" | "disconnect">) {
    if (busyId.value !== undefined) return

    busyId.value = notice.id
    busyAction.value = action
    try {
      switch (action) {
        case "delete": {
          await notesStore.deleteNote(notice.noteId!)
          break
        }
        case "adopt": {
          await notesStore.adoptNote(notice.noteId!)
          break
        }
        default: {
          await sharesApi.answer(notice.shareId!, answers[action])
        }
      }
    } catch(error) {
      // It was withdrawn, or answered on another device: the error says so, and the notification goes
      if (!(error instanceof ApiError) || (error.code !== "ShareEnded" && error.code !== "NotFound")) return
      sessionStore.hideNotice(notice)
      return
    } finally {
      busyId.value = undefined
      busyAction.value = undefined
    }

    sessionStore.hideNotice(notice)
    if (action === "accept") {
      addAlert({ type: "success", message: t("accepted", namesOf(notice)) })
      await syncStore.syncNow()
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
  "ConnectionAdded": {
    "title": "New connected app",
    "text": "“{app}” was connected to your notes on {device}. Was this you?"
  },
  "DeviceErased": {
    "title": "Device erased",
    "text": "{device}. The notes on it were deleted."
  },
  "ShareInvited": {
    "title": "Shared note",
    "text": "{name} wants to share “{note}” with you.",
    "edit": "You could both change it.",
    "read": "You could read it, but not change it.",
    "until": "You can accept it until {date}."
  },
  "ShareAccepted": {
    "title": "Note accepted",
    "text": "{name} accepted “{note}”."
  },
  "ShareDeclined": {
    "title": "Invitation declined",
    "text": "{name} declined “{note}”."
  },
  "ShareLeft": {
    "title": "Shared note deleted",
    "text": "{name} deleted their copy of “{note}” and no longer gets your changes. Yours stays."
  },
  "ShareEnded": {
    "title": "No longer shared",
    "text": "{name} no longer shares “{note}”. Do you want to keep it as your own note?",
    "Stopped": "{name} stopped sharing “{note}”. Do you want to keep it as your own note?",
    "Deleted": "{name} deleted “{note}”. Do you want to keep it as your own note?",
    "AccountDeleted": "The account of {name}, who shared “{note}”, was deleted. Do you want to keep it as your own note?"
  },
  "LinkOpened": {
    "title": "Link opened",
    "text": "Your single-use link to “{note}” was opened, and no longer works."
  },
  "untitled": "Untitled note",
  "actions": {
    "itWasMe": "It was me",
    "logOut": "Log it out",
    "disconnect": "Disconnect",
    "showPasskeys": "Show passkeys",
    "ignore": "Ignore",
    "decline": "Decline",
    "accept": "Accept",
    "delete": "Delete",
    "adopt": "Adopt"
  },
  "confirm": {
    "logOut": {
      "title": "Log out the device",
      "text": "{device} is logged out, the passkeys it added are deleted, the AI apps it connected are disconnected, and what it shared is no longer shared. This can't be undone."
    },
    "disconnect": {
      "title": "Disconnect the app",
      "text": "“{app}” loses access to your notes at once. What it changed stays, and the device that connected it isn't logged out. This can't be undone."
    },
    "accept": {
      "title": "Accept the note",
      "text": "“{note}” appears at the top of your notes, in a colour of its own. {name} is told that you accepted.",
      "edit": "What either of you changes in its title and text shows for both. The group, the pin and the order are your own.",
      "read": "What {name} changes in it shows for you too. You can't change its title and text, only its group, pin and order."
    },
    "decline": {
      "title": "Decline the note",
      "text": "“{note}” isn't added to your notes. {name} is told that you declined, and can invite you again."
    },
    "ignore": {
      "title": "Ignore {name}",
      "text": "This invitation disappears, and you get no more from {name}. They aren't told: for them it looks as if you hadn't answered yet. You can undo it in Settings, Sharing."
    },
    "adopt": {
      "title": "Adopt the note",
      "text": "“{note}” becomes a normal note of your own, which you can edit and share like any other. {name} doesn't see what you change in it."
    },
    "delete": {
      "title": "Delete the note",
      "text": "“{note}” is deleted from your notes."
    }
  },
  "accepted": "“{note}” was added to your notes.",
  "loggedOutTitle": "The device was logged out",
  "loggedOut": "{name} was logged out. If it wasn't you, someone knows your password, so change it now.",
  "loggedOutPasskeys": "{name} was logged out. If it wasn't you, someone knows your password or can use one of your passkeys. Change the password now, and check your passkeys in Settings, Account.",
  "disconnectedTitle": "The app was disconnected",
  "disconnected": "“{name}” was disconnected. If you didn't connect it, someone knows your password, so change it now. That also logs out all your other devices.",
  "disconnectedPasskeys": "“{name}” was disconnected. If you didn't connect it, someone knows your password or can use one of your passkeys. Change the password now, which also logs out all your other devices, and check your passkeys in Settings, Account.",
  "changePassword": "Change password",
  "later": "Later",
  "unknownDevice": "Unknown device",
  "alreadyAnswered": "This login was already answered on another device. Check your sessions in Settings.",
  "alreadyAnsweredApp": "This was already answered on another device. Check the connected apps in Settings."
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
  "ConnectionAdded": {
    "title": "Új csatlakoztatott alkalmazás",
    "text": "„{app}” hozzáférést kapott a jegyzeteihez ezen az eszközön: {device}. Ön volt az?"
  },
  "DeviceErased": {
    "title": "Eszköz törölve",
    "text": "{device}. A rajta tárolt jegyzetek törlődtek."
  },
  "ShareInvited": {
    "title": "Megosztott jegyzet",
    "text": "{name} meg szeretne osztani Önnel egy jegyzetet: „{note}”.",
    "edit": "Mindketten módosíthatnák.",
    "read": "Elolvashatná, de nem módosíthatná.",
    "until": "Eddig fogadhatja el: {date}."
  },
  "ShareAccepted": {
    "title": "Jegyzet elfogadva",
    "text": "{name} elfogadta ezt a jegyzetet: „{note}”."
  },
  "ShareDeclined": {
    "title": "Meghívás elutasítva",
    "text": "{name} elutasította ezt a jegyzetet: „{note}”."
  },
  "ShareLeft": {
    "title": "Megosztott jegyzet törölve",
    "text": "{name} törölte a saját példányát ebből a jegyzetből: „{note}”. Az Ön módosításai már nem jutnak el hozzá, az Ön jegyzete megmarad."
  },
  "ShareEnded": {
    "title": "Már nincs megosztva",
    "text": "{name} már nem osztja meg Önnel ezt a jegyzetet: „{note}”. Megtartja saját jegyzetként?",
    "Stopped": "{name} megszüntette ennek a jegyzetnek a megosztását: „{note}”. Megtartja saját jegyzetként?",
    "Deleted": "{name} törölte ezt a jegyzetet: „{note}”. Megtartja saját jegyzetként?",
    "AccountDeleted": "Törölték {name} fiókját, aki ezt a jegyzetet osztotta meg Önnel: „{note}”. Megtartja saját jegyzetként?"
  },
  "LinkOpened": {
    "title": "Link megnyitva",
    "text": "Megnyitották az egyszer használható linkjét ehhez a jegyzethez: „{note}”. A link már nem működik."
  },
  "untitled": "Cím nélküli jegyzet",
  "actions": {
    "itWasMe": "Én voltam",
    "logOut": "Kijelentkeztetés",
    "disconnect": "Kapcsolat bontása",
    "showPasskeys": "Azonosítókulcsok",
    "ignore": "Mellőzés",
    "decline": "Elutasítás",
    "accept": "Elfogadás",
    "delete": "Törlés",
    "adopt": "Megtartás"
  },
  "confirm": {
    "logOut": {
      "title": "Az eszköz kijelentkeztetése",
      "text": "{device} kijelentkezik, az általa hozzáadott azonosítókulcsok törlődnek, az általa csatlakoztatott AI alkalmazások kapcsolata megszűnik, és amit megosztott, az már nem lesz megosztva. Ez nem vonható vissza."
    },
    "disconnect": {
      "title": "Kapcsolat bontása",
      "text": "„{app}” azonnal elveszíti a hozzáférését a jegyzeteihez. Amit módosított, az megmarad, és az eszköz, amely csatlakoztatta, nem jelentkezik ki. Ez nem vonható vissza."
    },
    "accept": {
      "title": "A jegyzet elfogadása",
      "text": "„{note}” megjelenik a jegyzetei tetején, saját színnel. {name} értesítést kap arról, hogy elfogadta.",
      "edit": "Amit bármelyikük módosít a címén vagy a szövegén, az mindkettejüknél látszik. A csoport, a kitűzés és a sorrend az Öné.",
      "read": "Amit {name} módosít benne, az Önnél is látszik. A címét és a szövegét nem módosíthatja, csak a csoportját, a kitűzését és a sorrendjét."
    },
    "decline": {
      "title": "A jegyzet elutasítása",
      "text": "„{note}” nem kerül a jegyzetei közé. {name} értesítést kap az elutasításról, és újra meghívhatja."
    },
    "ignore": {
      "title": "Mellőzés: {name}",
      "text": "Ez a meghívás eltűnik, és {name} további meghívásai sem jutnak el Önhöz. Erről nem kap értesítést: nála úgy látszik, mintha Ön még nem válaszolt volna. A Beállítások Megosztás részében visszavonhatja."
    },
    "adopt": {
      "title": "A jegyzet megtartása",
      "text": "„{note}” az Ön saját, szokásos jegyzete lesz, amelyet ugyanúgy szerkeszthet és megoszthat, mint a többit. {name} nem látja, amit módosít benne."
    },
    "delete": {
      "title": "A jegyzet törlése",
      "text": "„{note}” törlődik a jegyzetei közül."
    }
  },
  "accepted": "A jegyzet bekerült a jegyzetei közé: „{note}”.",
  "loggedOutTitle": "Az eszköz kijelentkeztetve",
  "loggedOut": "{name} kijelentkeztetve. Ha nem Ön volt az, valaki tudja a jelszavát, ezért módosítsa most.",
  "loggedOutPasskeys": "{name} kijelentkeztetve. Ha nem Ön volt az, valaki tudja a jelszavát, vagy használni tudja az egyik azonosítókulcsát. Módosítsa most a jelszavát, és ellenőrizze az azonosítókulcsait a Beállítások Fiók részében.",
  "disconnectedTitle": "Az alkalmazás kapcsolata bontva",
  "disconnected": "A kapcsolat bontva: „{name}”. Ha nem Ön csatlakoztatta, valaki tudja a jelszavát, ezért módosítsa most. Ez az összes többi eszközét is kijelentkezteti.",
  "disconnectedPasskeys": "A kapcsolat bontva: „{name}”. Ha nem Ön csatlakoztatta, valaki tudja a jelszavát, vagy használni tudja az egyik azonosítókulcsát. Módosítsa most a jelszavát, ami az összes többi eszközét is kijelentkezteti, és ellenőrizze az azonosítókulcsait a Beállítások Fiók részében.",
  "changePassword": "Jelszó módosítása",
  "later": "Később",
  "unknownDevice": "Ismeretlen eszköz",
  "alreadyAnswered": "Erre a bejelentkezésre egy másik eszközön már válaszoltak. Ellenőrizze a munkameneteit a Beállításokban.",
  "alreadyAnsweredApp": "Erre egy másik eszközön már válaszoltak. Ellenőrizze a csatlakoztatott alkalmazásait a Beállításokban."
}
</i18n>
