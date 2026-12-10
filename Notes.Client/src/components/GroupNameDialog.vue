<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card :prepend-icon="name === undefined ? 'mdi-folder-plus-outline' : 'mdi-folder-edit-outline'" :title="name === undefined ? t('addTitle') : t('renameTitle')">
      <v-form :key="formKey" @submit.prevent="save">
        <v-card-text>
          <v-text-field
            v-model="model"
            autofocus
            :counter="MAX_GROUP_NAME_LENGTH"
            :label="t('name')"
            prepend-inner-icon="mdi-folder-outline"
            :rules="rules"
          />
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <v-spacer />
          <v-btn :text="t('cancel')" variant="plain" @click="visible = false" />
          <v-btn color="primary" :text="t('save')" type="submit" variant="tonal" />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import type { SubmitEventPromise } from "vuetify"
  import { MAX_GROUP_NAME_LENGTH } from "@/utils/noteContent.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    // The current name when renaming; undefined adds a group
    name?: string
  }>()

  const emits = defineEmits<{
    (e: "save", name: string): void
  }>()

  const { t } = useI18n()
  const formKey = ref(0)
  const model = ref("")

  // The server's rules: 1 to 100 characters, not blank, without control characters
  const rules = [
    (value: string) => !!value.trim() || t("required", { field: t("name") }),
    (value: string) => (value.trim().length <= MAX_GROUP_NAME_LENGTH && !/\p{Cc}/u.test(value)) || t("format", { max: MAX_GROUP_NAME_LENGTH })
  ]

  // Start from the current name every time
  watch(visible, isVisible => {
    if (isVisible) {
      model.value = props.name ?? ""
      formKey.value++
    }
  })

  async function save(event: SubmitEventPromise) {
    if (!(await event).valid) return

    emits("save", model.value.trim())
    visible.value = false
  }
</script>

<i18n lang="json" locale="en">
{
  "addTitle": "New group",
  "renameTitle": "Rename group",
  "name": "Name",
  "format": "The name can be at most {max} characters long and can't contain control characters."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "addTitle": "Új csoport",
  "renameTitle": "Csoport átnevezése",
  "name": "Név",
  "format": "A név legfeljebb {max} karakter hosszú lehet, és nem tartalmazhat vezérlőkaraktereket."
}
</i18n>
