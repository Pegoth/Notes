<template>
  <!-- The cards of one section of the Settings page -->
  <div class="d-flex flex-column ga-4">
    <SettingsGroups v-if="section === 'groups'" />
    <SettingsDashboards v-else-if="section === 'dashboards'" />

    <SettingsSharing v-else-if="section === 'sharing'" />

    <template v-else-if="section === 'device'">
      <SettingsDevice />
      <SettingsAndroid v-if="isNativeApp" />
    </template>

    <template v-else-if="section === 'account'">
      <SettingsAccount @sessions-changed="sessionsKey++" @two-factor-changed="passkeysKey++" />
      <!-- Two-factor authentication has a setting here -->
      <SettingsPasskeys :key="passkeysKey" />
      <!-- A password change, or two-factor authentication turned on, logs out other sessions, so the list is loaded again. A device being erased loses its passkeys. -->
      <SettingsSessions :key="sessionsKey" @passkeys-changed="passkeysKey++" />
    </template>

    <SettingsConnections v-else-if="section === 'connections'" />
    <SettingsSync v-else-if="section === 'sync'" />
    <SettingsAbout v-else />
  </div>
</template>

<script setup lang="ts">
  import type { SettingsSectionId } from "@/utils/settingsSections.ts"
  import { isNativeApp } from "@/services/native.ts"

  defineProps<{
    section: SettingsSectionId
  }>()

  const sessionsKey = ref(0)
  const passkeysKey = ref(0)
</script>
