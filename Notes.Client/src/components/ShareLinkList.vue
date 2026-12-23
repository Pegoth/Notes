<template>
  <!-- The links to a note, the newest first -->
  <ul class="share-links" v-bind="$attrs">
    <li v-for="link in newestFirst" :key="link.id" class="share-links__link">
      <div class="d-flex align-center ga-3">
        <v-icon class="text-medium-emphasis" :icon="link.isPublic ? 'mdi-earth' : 'mdi-account-key-outline'" />

        <div class="share-links__text">
          <div>{{ t(link.isPublic ? "public" : "users") }}</div>
          <div class="text-body-medium text-medium-emphasis">{{ describe(link) }}</div>
          <div v-if="link.isPublic && !publicLinks" class="text-body-medium text-error">{{ t("turnedOff") }}</div>
        </div>

        <v-spacer />

        <div class="d-flex flex-shrink-0">
          <Tooltip location="left" :text="t('edit')">
            <template #activator="{ props: tooltipProps }">
              <v-btn
                :aria-label="t('edit')"
                :disabled="disabled"
                icon="mdi-pencil-outline"
                variant="text"
                v-bind="tooltipProps"
                @click="edit(link)"
              />
            </template>
          </Tooltip>

          <ConfirmDialog confirm-icon="mdi-link-off" :confirm-text="t('revoke')" :title="t('revoke')" @confirm="revoke(link)">
            <template #activator="{ props: confirmProps }">
              <Tooltip location="left" :text="t('revoke')">
                <template #activator="{ props: tooltipProps }">
                  <v-btn
                    :aria-label="t('revoke')"
                    color="error"
                    :disabled="disabled"
                    icon="mdi-link-off"
                    :loading="revokingId === link.id"
                    variant="text"
                    v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                  />
                </template>
              </Tooltip>
            </template>

            {{ t(link.isPublic ? "revokePublic" : "revokeUsers") }}
          </ConfirmDialog>
        </div>
      </div>

      <CopyField class="mt-1" :label="t('link')" :value="getShareLinkAddress(link)" />
    </li>
  </ul>

  <ShareOptionsDialog v-model="editVisible" :link="editing" @changed="emit('changed')" />
</template>

<script setup lang="ts">
  import type { ShareLinkData } from "@/models/api.ts"
  import { mergeProps } from "vue"
  import { useApi } from "@/services/api.ts"
  import { getShareLinkAddress } from "@/utils/shareLink.ts"

  defineOptions({ inheritAttrs: false })

  const props = defineProps<{
    links: ShareLinkData[]
    // Whether the server has public links; otherwise those that exist don't work
    publicLinks: boolean
    disabled?: boolean
  }>()

  const emit = defineEmits<{
    // Load them again
    changed: []
  }>()

  const { t, d } = useI18n()
  const { sharesApi } = useApi()
  const editVisible = ref(false)
  const editing = ref<ShareLinkData>()
  const revokingId = ref<number>()

  const newestFirst = computed(() => props.links.toSorted((a, b) => b.id - a.id))

  function describe(link: ShareLinkData) {
    const date = (value: string) => d(new Date(value), "shortDateTime")
    const parts = [
      link.isPublic ? undefined : t(link.canEdit ? "canEdit" : "readOnly"),
      link.singleUse ? t("once") : undefined,
      link.expiresAt ? t("until", { date: date(link.expiresAt) }) : t("noEnd"),
      // One that works once is gone when it was opened, and the bell says so
      link.isPublic && !link.singleUse ? t("opened", link.openCount) : undefined,
      link.lastOpenedAt ? t("lastOpened", { date: date(link.lastOpenedAt) }) : undefined
    ]

    return parts.filter(Boolean).join(" · ")
  }

  function edit(link: ShareLinkData) {
    editing.value = link
    editVisible.value = true
  }

  async function revoke(link: ShareLinkData) {
    revokingId.value = link.id
    try {
      await sharesApi.revokeLink(link.id)
    } finally {
      revokingId.value = undefined
      emit("changed")
    }
  }
</script>

<style scoped>
  .share-links {
    list-style: none;
    padding: 0 16px;
  }

  .share-links__link {
    padding: 12px 0;
  }

  .share-links__text {
    min-width: 0;
    overflow-wrap: anywhere;
  }
</style>

<i18n lang="json" locale="en">
{
  "public": "Public link",
  "users": "Link for users of this server",
  "canEdit": "Can edit",
  "readOnly": "Read only",
  "once": "works once",
  "until": "until {date}",
  "noEnd": "no end",
  "opened": "never opened | opened once | opened {n} times",
  "lastOpened": "last on {date}",
  "turnedOff": "It doesn't work now: public links are turned off on this server.",
  "link": "Link",
  "edit": "Change link",
  "revoke": "Revoke link",
  "revokeUsers": "Revoke this link? Nobody else can accept the note with it. Those who accepted it already keep it, and you can stop sharing with each of them under People.",
  "revokePublic": "Revoke this link? It stops working at once, and nobody can read the note with it any more."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "public": "Nyilvános hivatkozás",
  "users": "Hivatkozás a szerver felhasználóinak",
  "canEdit": "Szerkeszthető",
  "readOnly": "Csak olvasható",
  "once": "egyszer működik",
  "until": "eddig: {date}",
  "noEnd": "nem jár le",
  "opened": "még nem nyitották meg | egyszer nyitották meg | {n} alkalommal nyitották meg",
  "lastOpened": "utoljára: {date}",
  "turnedOff": "Most nem működik: ezen a szerveren ki vannak kapcsolva a nyilvános hivatkozások.",
  "link": "Hivatkozás",
  "edit": "Hivatkozás módosítása",
  "revoke": "Hivatkozás visszavonása",
  "revokeUsers": "Visszavonja ezt a hivatkozást? Más már nem fogadhatja el vele a jegyzetet. Akik már elfogadták, azoknál megmarad, és az Emberek alatt egyenként szüntetheti meg a megosztást.",
  "revokePublic": "Visszavonja ezt a hivatkozást? Azonnal megszűnik működni, és többé senki sem olvashatja vele a jegyzetet."
}
</i18n>
