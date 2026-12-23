<template>
  <v-form :key="formKey" :disabled="disabled" @submit.prevent="create">
    <v-radio-group v-model="isPublic" class="share-link-form__kind" hide-details :label="t('who')">
      <v-radio :value="false">
        <template #label>
          <div>
            <div>{{ t("users") }}</div>
            <div class="text-body-small text-medium-emphasis">{{ t("usersText") }}</div>
          </div>
        </template>
      </v-radio>

      <v-radio :disabled="!publicLinks" :value="true">
        <template #label>
          <div>
            <div>{{ t("public") }}</div>
            <div class="text-body-small text-medium-emphasis">{{ t(publicLinks ? "publicText" : "turnedOff") }}</div>
          </div>
        </template>
      </v-radio>
    </v-radio-group>

    <ShareOptionFields
      v-model:can-edit="canEdit"
      v-model:end="end"
      class="mt-4"
      link
      :without-right="isPublic"
    />

    <v-checkbox
      v-model="singleUse"
      class="share-link-form__once mt-2"
      density="comfortable"
      :hint="t(isPublic ? 'oncePublic' : 'onceUsers')"
      :label="t('once')"
      persistent-hint
    />

    <v-alert
      v-if="isPublic"
      class="mt-4"
      density="compact"
      icon="mdi-shield-alert-outline"
      :text="t('warning')"
      type="warning"
      variant="tonal"
    />

    <div class="d-flex justify-end mt-3">
      <v-btn
        color="primary"
        :disabled="disabled"
        :loading="creating"
        prepend-icon="mdi-link-plus"
        :text="t('create')"
        type="submit"
        variant="tonal"
      />
    </div>
  </v-form>
</template>

<script setup lang="ts">
  import type { SubmitEventPromise } from "vuetify"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { getExpiresAt, newShareEnd } from "@/utils/shareEnd.ts"

  const props = defineProps<{
    noteId: string
    // Whether the server has public links
    publicLinks: boolean
    disabled?: boolean
    // Makes sure that the server has the note; false: it doesn't, which was said already
    prepare: () => Promise<boolean>
  }>()

  const emit = defineEmits<{
    created: []
  }>()

  const { t } = useI18n()
  const { sharesApi } = useApi()
  const formKey = ref(0)
  const isPublic = ref(false)
  const canEdit = ref(true)
  const end = ref(newShareEnd())
  const singleUse = ref(false)
  const creating = ref(false)

  async function create(event: SubmitEventPromise) {
    if (!(await event).valid || creating.value) return

    creating.value = true
    try {
      if (!await props.prepare()) return

      await sharesApi.createLink({
        noteId: props.noteId,
        isPublic: isPublic.value,
        canEdit: canEdit.value && !isPublic.value,
        singleUse: singleUse.value,
        expiresAt: getExpiresAt(end.value)
      })

      addAlert({ type: "success", message: t("created") })
      emit("created")
    } finally {
      creating.value = false
    }
  }
</script>

<style scoped>
  /* The labels have two lines, so the circles stand at the first */
  .share-link-form__kind :deep(.v-selection-control) {
    align-items: flex-start;
  }

  .share-link-form__kind :deep(.v-label) {
    opacity: 1;
    padding-top: 8px;
    white-space: normal;
  }

  /* The hint under the label */
  .share-link-form__once :deep(.v-input__details) {
    padding-inline-start: 36px;
  }
</style>

<i18n lang="json" locale="en">
{
  "who": "Who can open it",
  "users": "Users of this server",
  "usersText": "They log in and accept the note, which then stays the same as yours, like with an invitation.",
  "public": "Anyone with the link",
  "publicText": "It shows only the note, without a login. Nobody can change it there.",
  "turnedOff": "Public links are turned off on this server.",
  "once": "Works only once",
  "onceUsers": "The first person who accepts the note uses it up.",
  "oncePublic": "The first person who opens the note uses it up, and you get a notification.",
  "warning": "Anyone who has the link can read this note, as it is at that moment, and can pass the link on. It works until it ends or you revoke it.",
  "create": "Create link",
  "created": "The link is ready to be copied."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "who": "Ki nyithatja meg",
  "users": "A szerver felhasználói",
  "usersText": "Bejelentkeznek és elfogadják a jegyzetet, amely ezután mindig egyezik az Önével, mint a meghívásnál.",
  "public": "Bárki, akinek megvan a hivatkozás",
  "publicText": "Csak a jegyzetet mutatja, bejelentkezés nélkül. Ott senki sem módosíthatja.",
  "turnedOff": "Ezen a szerveren ki vannak kapcsolva a nyilvános hivatkozások.",
  "once": "Csak egyszer működik",
  "onceUsers": "Az használja fel, aki elsőként fogadja el a jegyzetet.",
  "oncePublic": "Az használja fel, aki elsőként nyitja meg a jegyzetet, és erről Ön értesítést kap.",
  "warning": "Akinek megvan a hivatkozás, elolvashatja a jegyzet éppen aktuális állapotát, és tovább is adhatja a hivatkozást. Addig működik, amíg le nem jár vagy vissza nem vonja.",
  "create": "Hivatkozás létrehozása",
  "created": "A hivatkozás elkészült, másolható."
}
</i18n>
