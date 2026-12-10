<template>
  <PageTitle :title="group?.name ?? t('pages./groups')" />
  <NotesView v-if="group" :key="group.id" :group-id="group.id" />
</template>

<script setup lang="ts">
  import { useNotesStore } from "@/stores/notes.ts"

  const { t } = useI18n()
  const route = useRoute("/groups/[id]")
  const router = useRouter()
  const notesStore = useNotesStore()

  const group = computed(() => notesStore.liveGroups.find(g => g.id === route.params.id))

  // An unknown or deleted group goes to the home page, once the local data has been read
  watchEffect(() => {
    if (notesStore.loaded && !group.value) {
      void router.replace("/")
    }
  })
</script>
