<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-account-edit-outline" :title="t('title')">
      <v-form v-if="share" :key="formKey" @submit.prevent="save">
        <v-card-text>
          <p class="mb-4">{{ t(share.accepted ? "accepted" : "waiting", { name: share.userName }) }}</p>

          <ShareOptionFields
            v-model:can-edit="canEdit"
            v-model:end="end"
            :expires-at="share.expiresAt"
            :without-end="share.accepted"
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
  import type { ShareData } from "@/models/api.ts"
  import type { SubmitEventPromise } from "vuetify"
  import { useApi } from "@/services/api.ts"
  import { getExpiresAt, newShareEnd } from "@/utils/shareEnd.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    share?: ShareData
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

  // Start from what is set every time
  watch(visible, isVisible => {
    if (isVisible && props.share) {
      canEdit.value = props.share.canEdit
      end.value = newShareEnd(props.share.expiresAt)
      formKey.value++
    }
  })

  async function save(event: SubmitEventPromise) {
    if (!(await event).valid || !props.share) return

    saving.value = true
    try {
      await sharesApi.update(props.share.id, { canEdit: canEdit.value, expiresAt: getExpiresAt(end.value, props.share.expiresAt) })
      visible.value = false
    } finally {
      saving.value = false
      // Also after an error: they may have left meanwhile
      emit("changed")
    }
  }
</script>

<i18n lang="json" locale="en">
{
  "title": "Change sharing",
  "accepted": "{name} has this note. A new permission applies at once.",
  "waiting": "{name} hasn't answered yet."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Megosztás módosítása",
  "accepted": "{name} megkapta ezt a jegyzetet. Az új jogosultság azonnal érvényes.",
  "waiting": "{name} még nem válaszolt."
}
</i18n>
