<template>
  <PageTitle :title="t('pages./share')" />

  <div class="page overflow-y-auto">
    <div class="share-page mx-auto pa-4 w-100">
      <v-empty-state v-if="gone" icon="mdi-link-off" :text="t('goneText')" :title="t('goneTitle')">
        <template #actions>
          <v-btn prepend-icon="mdi-note-multiple-outline" :text="t('toNotes')" to="/" variant="tonal" />
        </template>
      </v-empty-state>

      <!-- Whose note it is shows only after the login -->
      <v-card v-else-if="!sessionStore.isLoggedIn" prepend-icon="mdi-share-variant-outline" :title="t('title')">
        <v-card-text>
          <p>{{ t("logInText") }}</p>
          <OpenInAppButton v-if="token" class="mt-4" :token="token" />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />

          <v-btn
            color="primary"
            prepend-icon="mdi-login"
            :text="t('logIn')"
            :to="getLoginRoute(route.fullPath)"
            variant="tonal"
          />
        </v-card-actions>
      </v-card>

      <v-empty-state v-else-if="failed" icon="mdi-cloud-off-outline" :text="t('failed')">
        <template #actions>
          <v-btn prepend-icon="mdi-refresh" :text="t('retry')" variant="tonal" @click="load" />
        </template>
      </v-empty-state>

      <v-card v-else-if="offer" prepend-icon="mdi-share-variant-outline" :subtitle="t('loggedInAs', { name: sessionStore.userName })" :title="t(offer.isOwn ? 'ownTitle' : 'title')">
        <v-card-text>
          <p class="mb-4">{{ t(text, { name: offer.userName }) }}</p>
          <div class="share-page__note" :class="{ 'text-medium-emphasis font-italic': !offer.noteTitle.trim() }">{{ offer.noteTitle.trim() || t("untitled") }}</div>

          <template v-if="!offer.noteId">
            <p class="mt-4">{{ t(offer.canEdit ? "canEdit" : "readOnly") }}</p>
            <p v-if="offer.expiresAt" class="mt-2">{{ t("until", { date: d(new Date(offer.expiresAt), "shortDateTime") }) }}</p>
            <p v-if="offer.singleUse" class="mt-2">{{ t("once") }}</p>
            <OpenInAppButton v-if="token" class="mt-4" :token="token" />
          </template>
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :disabled="accepting" :text="t(offer.noteId ? 'toNotes' : 'notNow')" to="/" variant="plain" />

          <v-btn
            v-if="offer.noteId"
            color="primary"
            prepend-icon="mdi-note-outline"
            :text="t('open')"
            variant="tonal"
            @click="open(offer.noteId)"
          />

          <v-btn
            v-else
            color="primary"
            :loading="accepting"
            prepend-icon="mdi-check"
            :text="t('accept')"
            variant="tonal"
            @click="accept"
          />
        </v-card-actions>
      </v-card>

      <v-progress-linear v-else indeterminate />
    </div>
  </div>
</template>

<script setup lang="ts">
  import type { ShareLinkOfferResponse } from "@/models/api.ts"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { useSessionStore } from "@/stores/session.ts"
  import { useSyncStore } from "@/stores/sync.ts"
  import { getLoginRoute } from "@/utils/loginRedirect.ts"
  import { getLinkToken } from "@/utils/shareLink.ts"

  // Where a link for users of the server leads. It opens without a login, which it then asks for.
  definePage({
    meta: { public: true }
  })

  const { t, d } = useI18n()
  const { sharesApi } = useApi()
  const sessionStore = useSessionStore()
  const syncStore = useSyncStore()
  const route = useRoute()
  const router = useRouter()
  const offer = shallowRef<ShareLinkOfferResponse>()
  const failed = ref(false)
  // The link doesn't work
  const gone = ref(false)
  const accepting = ref(false)

  const token = computed(() => getLinkToken(route.hash))

  const text = computed(() => {
    if (offer.value?.isOwn) return "own"
    return offer.value?.noteId ? "accepted" : "offer"
  })

  function onError(error: unknown) {
    if (error instanceof ApiError && error.code === "ShareEnded") {
      gone.value = true
      return true
    }

    return false
  }

  async function load() {
    offer.value = undefined
    failed.value = false
    gone.value = !token.value
    if (!token.value || !sessionStore.isLoggedIn) {
      return
    }

    try {
      offer.value = await sharesApi.linkOffer(token.value)
    } catch(error) {
      failed.value = !onError(error)
    }
  }

  async function open(noteId: string) {
    await router.replace({ path: "/", query: { note: noteId } })
  }

  async function accept() {
    if (!token.value || accepting.value) return

    accepting.value = true
    try {
      const { noteId } = await sharesApi.acceptLink(token.value)
      addAlert({ type: "success", message: t("added") })
      // Brings the note; the editor looks for it again when this fails
      await syncStore.syncNow()
      await open(noteId)
    } catch(error) {
      if (!(error instanceof ApiError)) throw error
      // Everything else was already reported
      onError(error)
    } finally {
      accepting.value = false
    }
  }

  // The session can end on the way, and another link in the same tab changes only the part after the #
  watch([token, () => sessionStore.userId], load, { immediate: true })
</script>

<style scoped>
  .share-page {
    max-width: 560px;
  }

  .share-page__note {
    border-inline-start: 4px solid rgb(var(--v-theme-secondary));
    font-size: 1.05rem;
    font-weight: 500;
    overflow-wrap: anywhere;
    padding: 8px 12px;
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "A note was shared with you",
  "ownTitle": "Your own note",
  "goneTitle": "This link doesn't work",
  "goneText": "It may have ended, been used already or been taken back, or a part of it is missing.",
  "logInText": "Log in to see whose note it is and to accept it.",
  "logIn": "Log in",
  "loggedInAs": "Logged in as {name}",
  "failed": "The link couldn't be checked.",
  "offer": "{name} shares this note with you:",
  "accepted": "{name} shares this note with you, and you have it already:",
  "own": "This link leads to a note of your own. Send it to those who should get the note:",
  "untitled": "Untitled note",
  "canEdit": "If you accept it, it appears among your notes. You can both edit it, and each of you sees what the other changes.",
  "readOnly": "If you accept it, it appears among your notes, where you can read it. You see it change when it is edited.",
  "until": "It can be accepted until {date}.",
  "once": "The link works only once: nobody else can use it after you.",
  "toNotes": "To my notes",
  "notNow": "Not now",
  "open": "Open note",
  "accept": "Accept",
  "added": "The note was added to yours."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Megosztottak Önnel egy jegyzetet",
  "ownTitle": "Az Ön jegyzete",
  "goneTitle": "Ez a hivatkozás nem működik",
  "goneText": "Lehet, hogy lejárt, már felhasználták vagy visszavonták, vagy hiányzik belőle egy rész.",
  "logInText": "Jelentkezzen be, hogy lássa, kié a jegyzet, és elfogadhassa.",
  "logIn": "Bejelentkezés",
  "loggedInAs": "Bejelentkezve mint {name}",
  "failed": "Nem sikerült ellenőrizni a hivatkozást.",
  "offer": "{name} ezt a jegyzetet osztja meg Önnel:",
  "accepted": "{name} ezt a jegyzetet osztja meg Önnel, és már megvan Önnek:",
  "own": "Ez a hivatkozás az Ön saját jegyzetéhez vezet. Annak küldje el, akinek a jegyzetet szánja:",
  "untitled": "Cím nélküli jegyzet",
  "canEdit": "Ha elfogadja, megjelenik a jegyzetei között. Mindketten szerkeszthetik, és látják egymás módosításait.",
  "readOnly": "Ha elfogadja, megjelenik a jegyzetei között, ahol elolvashatja, és látja, ha módosul.",
  "until": "Eddig fogadható el: {date}.",
  "once": "A hivatkozás csak egyszer működik: Ön után más már nem használhatja.",
  "toNotes": "A jegyzeteimhez",
  "notNow": "Most nem",
  "open": "Jegyzet megnyitása",
  "accept": "Elfogadás",
  "added": "A jegyzet bekerült az Ön jegyzetei közé."
}
</i18n>
