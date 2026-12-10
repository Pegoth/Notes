<template>
  <PageTitle :title="t('pages./')" />
  <NotesView />
</template>

<script setup lang="ts">
  const { t } = useI18n()
</script>
