<template>
  <PageTitle :title="note?.title.trim() || t('pages./public')" />

  <!-- What a public link shows to anyone: only the note, on the whole screen. Nothing of it is saved. -->
  <div class="public-note">
    <v-toolbar class="public-note__bar" color="transparent" density="compact" tag="header">
      <template #append>
        <LanguageMenu />
        <DarkModeToggle />
      </template>
    </v-toolbar>

    <v-empty-state v-if="gone" icon="mdi-link-off" :text="t('goneText')" :title="t('goneTitle')" />

    <v-empty-state v-else-if="failed" icon="mdi-cloud-off-outline" :text="t('failed')">
      <template #actions>
        <v-btn prepend-icon="mdi-refresh" :text="t('retry')" variant="tonal" @click="load(asked)" />
      </template>
    </v-empty-state>

    <div v-else-if="note" class="public-note__page">
      <v-card class="public-note__card" tag="main" variant="outlined">
        <v-alert
          v-if="usedUp"
          class="mb-4"
          density="compact"
          icon="mdi-numeric-1-circle-outline"
          :text="t('usedUp')"
          type="info"
          variant="tonal"
        />

        <h1 v-if="note.title.trim()" class="public-note__title note-text">{{ note.title }}</h1>
        <div v-if="note.type === 'Text'" class="public-note__text"><FormattedText :text="note.text ?? ''" /></div>
        <ChecklistPreview v-else v-model:items="items" readonly />
        <div v-if="isEmpty" class="text-medium-emphasis font-italic">{{ t("empty") }}</div>
      </v-card>
    </div>

    <!-- Asked first, so nothing that only looks at the link uses it up -->
    <v-empty-state v-else-if="asked" icon="mdi-numeric-1-circle-outline" :text="t('onceText')" :title="t('onceTitle')">
      <template #actions>
        <v-btn
          color="primary"
          :loading="loading"
          prepend-icon="mdi-eye-outline"
          :text="t('show')"
          variant="tonal"
          @click="load(true)"
        />
      </template>
    </v-empty-state>

    <v-progress-linear v-else indeterminate />
  </div>
</template>

<script setup lang="ts">
  import type { ChecklistItemData, PublicNoteData } from "@/models/api.ts"
  import { provideSliders } from "@/composables/useSliders.ts"
  import { useApi } from "@/services/api.ts"
  import { ApiError } from "@/services/apiError.ts"
  import { contentTexts, isNoteEmpty } from "@/utils/noteContent.ts"
  import { toChecklistItems } from "@/utils/publicNote.ts"
  import { getLinkToken } from "@/utils/shareLink.ts"

  definePage({
    meta: { public: true, standalone: true }
  })

  const { t } = useI18n()
  const { publicApi } = useApi()
  const route = useRoute()
  const note = shallowRef<PublicNoteData>()
  // Those of the note, with what the visitor collapsed
  const items = shallowRef<ChecklistItemData[]>([])
  const loading = ref(false)
  const failed = ref(false)
  // The link doesn't work
  const gone = ref(false)
  // The link works only once, which the visitor must want
  const asked = ref(false)
  const usedUp = ref(false)

  const content = computed(() => ({ type: note.value?.type ?? "Text", title: "", text: note.value?.text ?? null, items: items.value }))
  const isEmpty = computed(() => isNoteEmpty(content.value))
  provideSliders(undefined, () => contentTexts(content.value))

  async function load(useUp = false) {
    const token = getLinkToken(route.hash)
    if (!token) {
      gone.value = true
      return
    }

    loading.value = true
    failed.value = false
    try {
      const response = await publicApi.note({ token, useUp })
      asked.value = response.singleUse
      if (response.note) {
        items.value = toChecklistItems(response.note.items ?? [])
        note.value = response.note
        usedUp.value = response.singleUse
      }
    } catch(error) {
      gone.value = error instanceof ApiError && error.code === "ShareEnded"
      failed.value = !gone.value
    } finally {
      loading.value = false
    }
  }

  // Another link in the same tab changes only the part after the #
  watch(() => route.hash, () => {
    note.value = undefined
    gone.value = false
    asked.value = false
    usedUp.value = false
    void load()
  }, { immediate: true })
</script>

<style scoped>
  .public-note {
    display: flex;
    flex: 1 1 0;
    flex-direction: column;
    min-height: 0;
  }

  .public-note__bar {
    --language-menu-behind: rgb(var(--v-theme-background));

    flex: none;
  }

  /* Scrolls below the switches, so the border always goes around the whole note */
  .public-note__page {
    flex: 1 1 0;
    min-height: 0;
    overflow-y: auto;
    padding: 0 8px 8px;
  }

  /* Lines that go across a wide screen are hard to read */
  .public-note__card {
    margin: 0 auto;
    max-width: 960px;
    padding: 16px 16px 48px;
  }

  .public-note__title {
    font-size: 1.5rem;
    font-weight: 500;
    line-height: 1.3;
    margin: 0 0 16px;
    overflow-wrap: anywhere;
  }

  .public-note__text {
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }
</style>

<i18n lang="json" locale="en">
{
  "goneTitle": "This link doesn't work",
  "goneText": "It may have ended, been used already or been taken back, or a part of it is missing.",
  "failed": "The note couldn't be loaded.",
  "onceTitle": "This note can be opened only once",
  "onceText": "After that, the link no longer works for anyone. The note stays in this tab until you close or reload it.",
  "show": "Show the note",
  "usedUp": "The link no longer works. The note stays here until you close or reload this tab.",
  "empty": "Empty note"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "goneTitle": "Ez a hivatkozás nem működik",
  "goneText": "Lehet, hogy lejárt, már felhasználták vagy visszavonták, vagy hiányzik belőle egy rész.",
  "failed": "Nem sikerült betölteni a jegyzetet.",
  "onceTitle": "Ez a jegyzet csak egyszer nyitható meg",
  "onceText": "Utána a hivatkozás senkinek sem működik. A jegyzet ezen a lapon marad, amíg be nem zárja vagy újra nem tölti.",
  "show": "A jegyzet megnyitása",
  "usedUp": "A hivatkozás már nem működik. A jegyzet itt marad, amíg be nem zárja vagy újra nem tölti ezt a lapot.",
  "empty": "Üres jegyzet"
}
</i18n>
