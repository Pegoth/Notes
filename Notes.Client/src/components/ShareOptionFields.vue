<template>
  <!-- What someone may do with a shared note, and how long the invitation or the link is open -->
  <div class="share-options">
    <v-select
      v-if="!withoutRight"
      v-model="canEdit"
      density="comfortable"
      hide-details
      :items="rights"
      :label="t('right')"
      :prepend-inner-icon="canEdit ? 'mdi-pencil-outline' : 'mdi-eye-outline'"
      variant="outlined"
    />

    <template v-if="!withoutEnd">
      <v-select
        v-model="end.choice"
        density="comfortable"
        hide-details
        :items="choices"
        :label="t(link ? 'linkEnd' : 'end')"
        prepend-inner-icon="mdi-clock-outline"
        variant="outlined"
      />

      <div v-if="end.choice === 'custom'" class="share-options__custom">
        <v-number-input
          v-model="end.amount"
          control-variant="stacked"
          density="comfortable"
          :label="t('amount')"
          :max="MAX_SHARE_END_AMOUNT"
          :min="1"
          :rules="[isAmount]"
          variant="outlined"
        />

        <v-select
          v-model="end.unit"
          density="comfortable"
          hide-details
          :items="units"
          :label="t('unit')"
          variant="outlined"
        />
      </div>
    </template>
  </div>
</template>

<script setup lang="ts">
  import { isValidShareEnd, MAX_SHARE_END_AMOUNT, type ShareEnd, type ShareEndChoice } from "@/utils/shareEnd.ts"

  const canEdit = defineModel<boolean>("canEdit", { required: true })
  // Changed in place
  const end = defineModel<ShareEnd>("end", { required: true })

  const props = defineProps<{
    // The end that is set already; choosing another one replaces it
    expiresAt?: string | null
    // Someone who accepted keeps the note until the sharing is stopped
    withoutEnd?: boolean
    // It is a link rather than an invitation
    link?: boolean
    // A public link is always read only
    withoutRight?: boolean
  }>()

  const { t, d } = useI18n()
  const rights = computed(() => [
    { title: t("edit"), value: true },
    { title: t("read"), value: false }
  ])

  const choices = computed(() => [
    ...props.expiresAt ? [{ title: t("until", { date: d(new Date(props.expiresAt), "shortDateTime") }), value: "keep" }] : [],
    { title: t("never"), value: "never" },
    ...[1, 7, 30].map(days => ({ title: t("inDays", days), value: String(days) })),
    { title: t("custom"), value: "custom" }
  ] as { title: string, value: ShareEndChoice }[])

  const units = computed(() => [
    { title: t("hours"), value: "hours" },
    { title: t("days"), value: "days" }
  ])

  function isAmount(value: number | null) {
    return isValidShareEnd({ ...end.value, amount: value ?? 0 }) || t("invalidAmount", { max: MAX_SHARE_END_AMOUNT })
  }
</script>

<style scoped>
  .share-options,
  .share-options__custom {
    display: grid;
    gap: 12px;
    grid-template-columns: repeat(auto-fit, minmax(min(190px, 100%), 1fr));
  }

  .share-options__custom {
    align-items: start;
    grid-column: 1 / -1;
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
</style>

<i18n lang="json" locale="en">
{
  "right": "Permission",
  "edit": "Can edit",
  "read": "Read only",
  "end": "Invitation ends",
  "linkEnd": "Link ends",
  "until": "On {date}",
  "never": "Never",
  "inDays": "In 1 day | In {n} days",
  "custom": "Custom…",
  "amount": "After",
  "unit": "Unit",
  "hours": "Hours",
  "days": "Days",
  "invalidAmount": "A whole number from 1 to {max}."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "right": "Jogosultság",
  "edit": "Szerkesztheti",
  "read": "Csak olvashatja",
  "end": "A meghívás lejár",
  "linkEnd": "A hivatkozás lejár",
  "until": "Ekkor: {date}",
  "never": "Soha",
  "inDays": "1 nap múlva | {n} nap múlva",
  "custom": "Egyéni…",
  "amount": "Ennyi idő múlva",
  "unit": "Egység",
  "hours": "Óra",
  "days": "Nap",
  "invalidAmount": "Egész szám 1 és {max} között."
}
</i18n>
