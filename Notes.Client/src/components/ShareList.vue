<template>
  <!-- The people a note is shared with -->
  <v-list class="note-people py-0" lines="two" v-bind="$attrs">
    <v-list-item v-for="share in people" :key="share.id" :prepend-icon="share.accepted ? 'mdi-account-check-outline' : 'mdi-account-clock-outline'">
      <v-list-item-title>{{ share.userName }}</v-list-item-title>
      <v-list-item-subtitle>{{ describe(share) }}</v-list-item-subtitle>

      <template #append>
        <Tooltip location="left" :text="t('edit')">
          <template #activator="{ props: tooltipProps }">
            <v-btn
              :aria-label="t('editOf', { name: share.userName })"
              :disabled="disabled"
              icon="mdi-pencil-outline"
              variant="text"
              v-bind="tooltipProps"
              @click="edit(share)"
            />
          </template>
        </Tooltip>

        <ConfirmDialog
          confirm-icon="mdi-account-remove-outline"
          :confirm-text="share.accepted ? t('stop') : t('withdraw')"
          :title="share.accepted ? t('stop') : t('withdraw')"
          @confirm="stop(share)"
        >
          <template #activator="{ props: confirmProps }">
            <Tooltip location="left" :text="share.accepted ? t('stop') : t('withdraw')">
              <template #activator="{ props: tooltipProps }">
                <v-btn
                  :aria-label="t(share.accepted ? 'stopOf' : 'withdrawOf', { name: share.userName })"
                  color="error"
                  :disabled="disabled"
                  icon="mdi-account-remove-outline"
                  :loading="stoppingId === share.id"
                  variant="text"
                  v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                />
              </template>
            </Tooltip>
          </template>

          {{ t(share.accepted ? "stopMessage" : "withdrawMessage", { name: share.userName }) }}
        </ConfirmDialog>
      </template>
    </v-list-item>
  </v-list>

  <ShareOptionsDialog v-model="editVisible" :share="editing" @changed="emit('changed')" />
</template>

<script setup lang="ts">
  import type { ShareData } from "@/models/api.ts"
  import { mergeProps } from "vue"
  import { useApi } from "@/services/api.ts"

  defineOptions({ inheritAttrs: false })

  defineProps<{
    people: ShareData[]
    disabled?: boolean
  }>()

  const emit = defineEmits<{
    // Load them again
    changed: []
  }>()

  const { t, d } = useI18n()
  const { sharesApi } = useApi()
  const editVisible = ref(false)
  const editing = ref<ShareData>()
  const stoppingId = ref<number>()

  function describe(share: ShareData) {
    const right = share.canEdit ? t("canEdit") : t("readOnly")
    if (share.accepted) {
      return `${right} · ${t("since", { date: d(new Date(share.acceptedAt ?? share.createdAt), "shortDateTime") })}`
    }

    return `${right} · ${share.expiresAt ? t("waitingUntil", { date: d(new Date(share.expiresAt), "shortDateTime") }) : t("waiting")}`
  }

  function edit(share: ShareData) {
    editing.value = share
    editVisible.value = true
  }

  async function stop(share: ShareData) {
    stoppingId.value = share.id
    try {
      await sharesApi.stop(share.id)
    } finally {
      stoppingId.value = undefined
      emit("changed")
    }
  }
</script>

<style scoped>
  .note-people :deep(.v-list-item-title),
  .note-people :deep(.v-list-item-subtitle) {
    -webkit-line-clamp: unset;
    overflow-wrap: anywhere;
    white-space: normal;
  }
</style>

<i18n lang="json" locale="en">
{
  "canEdit": "Can edit",
  "readOnly": "Read only",
  "since": "since {date}",
  "waiting": "waiting for an answer",
  "waitingUntil": "waiting for an answer until {date}",
  "edit": "Change",
  "editOf": "Change the sharing with {name}",
  "stop": "Stop sharing",
  "stopOf": "Stop sharing with {name}",
  "stopMessage": "Stop sharing this note with {name}? They keep it as it is now, and are asked whether to adopt or delete it. What you change from now on doesn't reach them.",
  "withdraw": "Withdraw invitation",
  "withdrawOf": "Withdraw the invitation of {name}",
  "withdrawMessage": "Withdraw the invitation? It disappears for {name}, who can't accept it any more."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "canEdit": "Szerkesztheti",
  "readOnly": "Csak olvashatja",
  "since": "{date} óta",
  "waiting": "válaszra vár",
  "waitingUntil": "válaszra vár eddig: {date}",
  "edit": "Módosítás",
  "editOf": "Megosztás módosítása: {name}",
  "stop": "Megosztás megszüntetése",
  "stopOf": "Megosztás megszüntetése: {name}",
  "stopMessage": "Megszünteti a jegyzet megosztását ezzel a felhasználóval: {name}? Nála a jegyzet a mostani állapotában marad, és eldöntheti, hogy megtartja vagy törli. Amit ezután módosít, az már nem jut el hozzá.",
  "withdraw": "Meghívás visszavonása",
  "withdrawOf": "Meghívás visszavonása: {name}",
  "withdrawMessage": "Visszavonja a meghívást? {name} többé nem látja, és nem fogadhatja el."
}
</i18n>
