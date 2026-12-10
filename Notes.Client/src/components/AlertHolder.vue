<template>
  <div class="alerts">
    <v-alert
      v-for="alert in alerts"
      :key="alert.id"
      :text="alert.message"
      :title="alert.title"
      :type="alert.type"
      @click="removeAlert(alert.id)"
    />
  </div>
</template>

<script setup lang="ts">
  import { alerts, removeAlert } from "@/services/alert.ts"
</script>

<style scoped>
  .alerts {
    position: fixed;
    bottom: 1em;
    left: 1em;
    right: 1em;
    z-index: 99999;
    display: flex;
    flex-direction: column;
    gap: 0.5em;
    align-items: center;
    pointer-events: none;
  }

  .alerts .v-alert {
    width: fit-content;
    pointer-events: auto;
    cursor: pointer;
    max-width: 100%;
  }
</style>
