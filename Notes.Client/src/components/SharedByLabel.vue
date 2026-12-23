<template>
  <!-- Who a received note is from. The tint around it is .shared-note (site.css) -->
  <div class="shared-by">
    <v-icon class="shared-by__icon" :icon="sharedBy.ended ? 'mdi-account-off-outline' : 'mdi-account-arrow-left-outline'" size="small" />
    <span>{{ sharedBy.ended ? t("ended", { name: sharedBy.userName }) : t("from", { name: sharedBy.userName }) }}<template v-if="!sharedBy.canEdit"> · {{ t("readOnly") }}</template></span>
  </div>
</template>

<script setup lang="ts">
  import type { SharedByData } from "@/models/api.ts"

  defineProps<{
    sharedBy: SharedByData
  }>()

  const { t } = useI18n()
</script>

<style scoped>
  .shared-by {
    display: flex;
    gap: 6px;
    line-height: 1.4;
    min-width: 0;
    overflow-wrap: anywhere;
  }

  .shared-by > span {
    min-width: 0;
  }

  .shared-by__icon {
    color: rgb(var(--shared-note-color));
    flex: none;
    height: 1.4em;
  }
</style>

<i18n lang="json" locale="en">
{
  "from": "From {name}",
  "ended": "No longer shared by {name}",
  "readOnly": "read only"
}
</i18n>

<i18n lang="json" locale="hu">
{
  "from": "Megosztotta: {name}",
  "ended": "{name} már nem osztja meg",
  "readOnly": "csak olvasható"
}
</i18n>
