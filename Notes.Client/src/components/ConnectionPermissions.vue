<template>
  <div>
    <v-radio-group
      color="primary"
      hide-details
      :label="t('level')"
      :model-value="level"
      @update:model-value="pickLevel($event as AccessLevel)"
    >
      <v-radio v-for="value in ACCESS_LEVELS" :key="value" :value="value">
        <template #label>
          <div class="py-1">
            <div>{{ t(`levels.${value}`) }}</div>
            <div class="text-body-small text-medium-emphasis">{{ t(`levelHints.${value}`) }}</div>
          </div>
        </template>
      </v-radio>
    </v-radio-group>

    <v-expansion-panels
      v-model="opened"
      class="mt-4"
      elevation="0"
      multiple
      static
    >
      <v-expansion-panel class="permissions__panel" value="actions">
        <v-expansion-panel-title>
          <v-icon class="me-4" icon="mdi-tune-variant" />
          {{ t("actions") }}
        </v-expansion-panel-title>

        <v-expansion-panel-text>
          <p class="text-body-small text-medium-emphasis mb-2">{{ t("actionsHint") }}</p>

          <v-switch
            v-for="action in CONNECTION_ACTIONS"
            :key="action"
            class="permissions__action"
            color="primary"
            density="compact"
            :disabled="isIncluded(model.actions, action)"
            hide-details
            :label="t(`actionNames.${action}`)"
            :model-value="isAllowed(model.actions, action)"
            @update:model-value="changeAction(action, $event === true)"
          />
        </v-expansion-panel-text>
      </v-expansion-panel>

      <v-expansion-panel class="permissions__panel" value="groups">
        <v-expansion-panel-title>
          <v-icon class="me-4" icon="mdi-folder-multiple-outline" />
          {{ t("groups") }}
          <v-chip v-if="hasGroupLimits(model)" class="ms-2" size="x-small" :text="t('limited')" />
        </v-expansion-panel-title>

        <v-expansion-panel-text>
          <p class="text-body-small text-medium-emphasis mb-2">{{ t("groupsHint") }}</p>

          <div v-for="row in rows" :key="row.key" class="d-flex align-center ga-2 py-1">
            <v-icon class="flex-shrink-0 d-none d-sm-inline-flex" :icon="row.icon" />
            <span class="permissions__name" :class="{ 'font-italic': row.isSpecial }">{{ row.name }}</span>

            <v-select
              :aria-label="t('accessOf', { name: row.name })"
              class="permissions__access"
              density="compact"
              hide-details
              :items="accesses"
              :model-value="row.access"
              variant="outlined"
              @update:model-value="row.set($event as GroupAccess)"
            />
          </div>
        </v-expansion-panel-text>
      </v-expansion-panel>
    </v-expansion-panels>
  </div>
</template>

<script setup lang="ts">
  import type { ConnectionAction, ConnectionGroupOptionData, ConnectionPermissionsData, GroupAccess } from "@/models/api.ts"
  import {
    ACCESS_LEVELS,
    type AccessLevel,
    actionsOf,
    CONNECTION_ACTIONS,
    GROUP_ACCESSES,
    groupAccessOf,
    hasGroupLimits,
    isAllowed,
    isIncluded,
    levelOf,
    setAction,
    setGroupAccess
  } from "@/utils/connectionPermissions.ts"

  const model = defineModel<ConnectionPermissionsData>({ required: true })

  const props = defineProps<{
    // The user's groups in their order
    groups: ConnectionGroupOptionData[]
  }>()

  const { t } = useI18n()

  // A choice of its own rather than computed: a changed switch makes it Custom, even when the switches then match another level
  const level = ref(levelOf(model.value.actions))
  const opened = ref<string[]>(level.value === "custom" ? ["actions"] : [])

  const accesses = computed(() => GROUP_ACCESSES.map(access => ({ title: t(`accesses.${access}`), value: access })))

  const rows = computed(() => [
    {
      key: "ungrouped",
      name: t("ungrouped"),
      icon: "mdi-note-outline",
      isSpecial: true,
      access: model.value.ungrouped,
      set: (access: GroupAccess) => update({ ungrouped: access })
    },
    {
      key: "other",
      name: t("otherGroups"),
      icon: "mdi-folder-plus-outline",
      isSpecial: true,
      access: model.value.otherGroups,
      set: (access: GroupAccess) => update({ otherGroups: access })
    },
    ...props.groups.map(group => ({
      key: group.id,
      name: group.name,
      icon: "mdi-folder-outline",
      isSpecial: false,
      access: groupAccessOf(model.value, group.id),
      set: (access: GroupAccess) => update(setGroupAccess(model.value, group.id, access))
    }))
  ])

  function update(changes: Partial<ConnectionPermissionsData>) {
    model.value = { ...model.value, ...changes }
  }

  function pickLevel(value: AccessLevel) {
    level.value = value
    update({ actions: actionsOf(value, model.value.actions) })

    if (value === "custom" && !opened.value.includes("actions")) {
      opened.value = [...opened.value, "actions"]
    }
  }

  function changeAction(action: ConnectionAction, allowed: boolean) {
    level.value = "custom"
    update({ actions: setAction(model.value.actions, action, allowed) })
  }
</script>

<style scoped>
  .permissions__panel {
    border: thin solid rgba(var(--v-border-color), var(--v-border-opacity));
  }

  /* Labels that wrap on a phone stay apart from the next one */
  .permissions__action :deep(.v-label) {
    line-height: 1.3;
    padding-block: 6px;
  }

  .permissions__name {
    flex: 1 1 0;
    min-width: 0;
    overflow-wrap: anywhere;
  }

  /* Narrow, so the names have room on a phone */
  .permissions__access {
    flex: 0 0 168px;
  }

  .permissions__access :deep(.v-field) {
    --v-field-padding-end: 4px;
    --v-field-padding-start: 10px;
    font-size: 0.875rem;
  }

  .permissions__panel :deep(.v-expansion-panel-text__wrapper) {
    padding-inline: 16px;
  }
</style>

<i18n lang="json" locale="en">
{
  "level": "What it may do",
  "levels": {
    "read": "Read only",
    "edit": "Read and edit",
    "full": "Full",
    "custom": "Custom"
  },
  "levelHints": {
    "read": "Search and read notes",
    "edit": "Also create, edit, tick, move, pin and reorder notes",
    "full": "Also delete notes, use the history, and manage and delete groups",
    "custom": "Choose the actions below"
  },
  "actions": "Actions",
  "actionsHint": "Reading is always allowed, within the groups below.",
  "actionNames": {
    "CreateNotes": "Create notes",
    "EditNotes": "Edit notes",
    "TickEntries": "Tick checklist entries",
    "OrganizeNotes": "Move, pin and reorder notes",
    "DeleteNotes": "Delete notes",
    "ViewHistory": "See the history, deleted notes included",
    "RestoreVersions": "Restore earlier versions and deleted notes",
    "ManageGroups": "Create, rename, hide and reorder groups",
    "DeleteGroups": "Delete groups (their notes are kept)"
  },
  "groups": "Groups",
  "groupsHint": "Notes without access are invisible to the app, as if they didn't exist. A group you don't set follows \"Other and new groups\".",
  "limited": "Limited",
  "ungrouped": "Notes without a group",
  "otherGroups": "Other and new groups",
  "accessOf": "Access: {name}",
  "accesses": {
    "None": "No access",
    "Read": "Read only",
    "Full": "As above"
  }
}
</i18n>

<i18n lang="json" locale="hu">
{
  "level": "Mit tehet",
  "levels": {
    "read": "Csak olvasás",
    "edit": "Olvasás és szerkesztés",
    "full": "Teljes",
    "custom": "Egyéni"
  },
  "levelHints": {
    "read": "Jegyzetek keresése és olvasása",
    "edit": "Jegyzetek létrehozása, szerkesztése, kipipálása, áthelyezése, kitűzése és átrendezése is",
    "full": "Jegyzetek törlése, az előzmények használata, csoportok kezelése és törlése is",
    "custom": "Válassza ki lent a műveleteket"
  },
  "actions": "Műveletek",
  "actionsHint": "Az olvasás mindig engedélyezett a lenti csoportokon belül.",
  "actionNames": {
    "CreateNotes": "Jegyzetek létrehozása",
    "EditNotes": "Jegyzetek szerkesztése",
    "TickEntries": "Teendők kipipálása",
    "OrganizeNotes": "Jegyzetek áthelyezése, kitűzése és átrendezése",
    "DeleteNotes": "Jegyzetek törlése",
    "ViewHistory": "Az előzmények megtekintése, a törölt jegyzetekkel együtt",
    "RestoreVersions": "Korábbi változatok és törölt jegyzetek visszaállítása",
    "ManageGroups": "Csoportok létrehozása, átnevezése, elrejtése és átrendezése",
    "DeleteGroups": "Csoportok törlése (a jegyzeteik megmaradnak)"
  },
  "groups": "Csoportok",
  "groupsHint": "Amihez nincs hozzáférése, azt az alkalmazás nem látja, mintha nem is létezne. A be nem állított csoportokra az „Egyéb és új csoportok” érvényes.",
  "limited": "Korlátozott",
  "ungrouped": "Csoport nélküli jegyzetek",
  "otherGroups": "Egyéb és új csoportok",
  "accessOf": "Hozzáférés: {name}",
  "accesses": {
    "None": "Nincs hozzáférés",
    "Read": "Csak olvasás",
    "Full": "Mint fent"
  }
}
</i18n>
