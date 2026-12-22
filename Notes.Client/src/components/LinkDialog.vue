<template>
  <v-dialog v-model="visible" max-width="100%" width="500px">
    <v-card prepend-icon="mdi-link-variant" :title="existing ? t('titleEdit') : t('title')">
      <template #append>
        <Tooltip location="bottom" :text="t('close')">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :aria-label="t('close')"
              density="comfortable"
              icon="mdi-close"
              variant="text"
              v-bind="tooltipProps"
              @click="visible = false"
            />
          </template>
        </Tooltip>
      </template>

      <v-form :key="formKey" @submit.prevent="save">
        <v-card-text>
          <v-text-field
            v-model="address"
            autocapitalize="off"
            autofocus
            :error-messages="addressError"
            inputmode="url"
            :label="t('address')"
            placeholder="https://"
          />

          <!-- A link's text may run over several lines -->
          <v-textarea
            v-model="text"
            auto-grow
            class="mt-2"
            :error-messages="textError"
            :hint="t('textHint')"
            :label="t('text')"
            persistent-hint
            rows="1"
          />

          <div class="text-title-small mt-2">{{ t("preview") }}</div>

          <template v-if="tag">
            <code class="link-dialog__tag d-block my-2">{{ tag }}</code>
            <div class="link-dialog__preview"><FormattedText :text="tag" /></div>
          </template>

          <div v-else class="text-medium-emphasis font-italic mt-2">{{ address.trim() ? t("invalid") : t("empty") }}</div>
        </v-card-text>

        <v-divider />

        <v-card-actions>
          <!-- A plain address has no tags to take away -->
          <v-btn
            v-if="existing && initialText !== undefined"
            color="error"
            :text="t('remove')"
            variant="plain"
            @click="remove"
          />

          <v-spacer />
          <v-btn :text="t('cancel')" variant="plain" @click="visible = false" />

          <v-btn
            color="primary"
            :disabled="!tag"
            :text="existing ? t('save') : t('insert')"
            type="submit"
            variant="tonal"
          />
        </v-card-actions>
      </v-form>
    </v-card>
  </v-dialog>
</template>

<script setup lang="ts">
  import { insertLink } from "@/utils/formatEdit.ts"
  import { toAddress } from "@/utils/linkHost.ts"
  import { parseFormatted } from "@/utils/textFormat.ts"

  const visible = defineModel<boolean>({ required: true })

  const props = defineProps<{
    // Changes a link of the note rather than making a new one
    existing: boolean
    initialAddress: string
    // The text it starts with, which may hold format tags; undefined for a plain address
    initialText?: string
  }>()

  const emit = defineEmits<{
    // The text is blank for a link that shows its address
    save: [address: string, text: string]
    // Takes the link away and leaves its text
    remove: []
  }>()

  const { t } = useI18n()
  const formKey = ref(0)
  const address = ref("")
  const text = ref("")

  watch(visible, isVisible => {
    if (isVisible) {
      address.value = props.initialAddress
      text.value = props.initialText ?? ""
      formKey.value++
    }
  })

  const target = computed(() => toAddress(address.value))
  const addressError = computed(() => address.value.trim() !== "" && target.value === undefined ? t("addressFormat") : undefined)

  // The link by itself; the parser has the last word on whether it is one. The text is checked with some address before there is a good one.
  const link = computed(() => insertLink("", 0, 0, target.value ?? "https://example.com", text.value.trim())?.insert)
  const mismatch = computed(() => link.value !== undefined && target.value !== undefined && parseFormatted(link.value).some(run => run.mismatch))
  const textError = computed(() => link.value === undefined ? t("textFormat") : (mismatch.value ? t("textSite") : undefined))
  const tag = computed(() => target.value !== undefined && !mismatch.value ? link.value : undefined)

  function save() {
    if (tag.value === undefined || target.value === undefined) {
      return
    }

    emit("save", target.value, text.value.trim())
    visible.value = false
  }

  function remove() {
    emit("remove")
    visible.value = false
  }
</script>

<style scoped>
  .link-dialog__tag {
    font-family: ui-monospace, "Cascadia Mono", Consolas, monospace;
    font-size: 0.875em;
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }

  .link-dialog__preview {
    overflow-wrap: anywhere;
    white-space: pre-wrap;
  }
</style>

<i18n lang="json" locale="en">
{
  "title": "New link",
  "titleEdit": "Link",
  "address": "Address",
  "addressFormat": "Only http:// and https:// addresses can be links, without a user name.",
  "text": "Text",
  "textHint": "Shown instead of the address. It may hold formats.",
  "textFormat": "The text can't hold another link, a slider, a calculation or a code box.",
  "textSite": "The text names another site than the address.",
  "preview": "Preview",
  "empty": "Fill in the address to see the link.",
  "invalid": "Fix the fields above to see the link.",
  "insert": "Insert",
  "save": "Save",
  "remove": "Remove link"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "title": "Új link",
  "titleEdit": "Link",
  "address": "Cím",
  "addressFormat": "Csak http:// és https:// kezdetű, felhasználónév nélküli cím lehet link.",
  "text": "Szöveg",
  "textHint": "A cím helyett jelenik meg. Formázást is tartalmazhat.",
  "textFormat": "A szövegben nem lehet másik link, csúszka, számítás vagy keretes kód.",
  "textSite": "A szöveg más oldalt nevez meg, mint a cím.",
  "preview": "Előnézet",
  "empty": "Töltsd ki a címet a link megjelenítéséhez.",
  "invalid": "Javítsd a fenti mezőket a link megjelenítéséhez.",
  "insert": "Beszúrás",
  "save": "Mentés",
  "remove": "Link eltávolítása"
}
</i18n>
