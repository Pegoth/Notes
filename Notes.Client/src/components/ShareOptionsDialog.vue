<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card :prepend-icon="link ? 'mdi-link-edit' : 'mdi-account-edit-outline'" :title="t(link ? 'linkTitle' : 'title')">
      <v-form v-if="target" :key="formKey" @submit.prevent="save">
        <v-card-text>
          <p v-if="share" class="mb-4">{{ t(share.accepted ? "accepted" : "waiting", { name: share.userName }) }}</p>
          <p v-else-if="!link?.isPublic" class="mb-4">{{ t("link") }}</p>

          <ShareOptionFields
            v-model:can-edit="canEdit"
            v-model:end="end"
            :expires-at="target.expiresAt"
            :link="!!link"
            :without-end="share?.accepted"
            :without-right="link?.isPublic"
          />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            color="primary"
            :loading="saving"
            :text="t('save')"
            type="submit"
            variant="tonal"
          />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { ShareData, ShareLinkData } from "@/models/api.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { useApi } from "@/services/api.ts"
  import { getExpiresAt, newShareEnd } from "@/utils/shareEnd.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    // One of the two
    share?: ShareData
    link?: ShareLinkData
  }>()

  const emit = defineEmits<{
    changed: []
  }>()

  const { t } = useI18n()
  const { sharesApi } = useApi()
  const formKey = ref(0)
  const canEdit = ref(true)
  const end = ref(newShareEnd())
  const saving = ref(false)
  const target = computed(() => props.share ?? props.link)

  // Start from what is set every time
  watch(visible, isVisible => {
    if (isVisible && target.value) {
      canEdit.value = target.value.canEdit
      end.value = newShareEnd(target.value.expiresAt)
      formKey.value++
    }
  })

  async function save(event: SubmitEventPromise) {
    if (!(await event).valid || !target.value) return

    saving.value = true
    try {
      const request = { canEdit: canEdit.value, expiresAt: getExpiresAt(end.value, target.value.expiresAt) }
      await (props.share ? sharesApi.update(target.value.id, request) : sharesApi.updateLink(target.value.id, request))
      visible.value = false
    } finally {
      saving.value = false
      // Also after an error: they may have left, or the link may have ended meanwhile
      emit("changed")
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Change sharing",
  "accepted": "{name} has this note. A new permission applies at once.",
  "waiting": "{name} hasn't answered yet.",
  "linkTitle": "Change link",
  "link": "This applies to those who open it from now on. Those who accepted it already keep what they have."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Megosztás módosítása",
  "accepted": "{name} megkapta ezt a jegyzetet. Az új jogosultság azonnal érvényes.",
  "waiting": "{name} még nem válaszolt.",
  "linkTitle": "Hivatkozás módosítása",
  "link": "Ez azokra érvényes, akik ezután nyitják meg. Akik már elfogadták, azoknál nem változik semmi."
}
</i18n>
