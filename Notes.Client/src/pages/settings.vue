<template>
  <PageTitle :title="t('pages./settings')" />

  <div class="page">
    <div class="overflow-y-auto">
      <div class="settings d-flex flex-column ga-4 mx-auto pa-4">
        <SettingsGroups />
        <SettingsDevice />
        <SettingsAccount @sessions-changed="sessionsKey++" />
        <!-- A password change, or two-factor authentication turned on, logs out other sessions and the connected apps, so both lists are loaded again -->
        <SettingsSessions :key="`sessions-${sessionsKey}`" />
        <SettingsConnections :key="`connections-${sessionsKey}`" />
        <SettingsSync />
        <SettingsAndroid v-if="isNativeApp" />
        <SettingsAbout />
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
  import { isNativeApp } from "@/services/native.ts"

  const { t } = useI18n()
  const sessionsKey = ref(0)
</script>

<style scoped>
  .settings {
    max-width: 960px;
  }
</style>
