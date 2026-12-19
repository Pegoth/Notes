<template>
  <PageTitle :title="t('pages./admin')" />

  <div class="page">
    <div class="d-flex align-center pa-2">
      <Tooltip v-if="mobile" :text="t('addUser')">
        <template #activator="{ props }">
          <v-btn
            :aria-label="t('addUser')"
            :disabled="failed"
            icon="mdi-account-plus-outline"
            variant="text"
            v-bind="props"
            @click="adding = true"
          />
        </template>
      </Tooltip>

      <v-btn
        v-else
        :disabled="failed"
        prepend-icon="mdi-account-plus-outline"
        :text="t('addUser')"
        variant="text"
        @click="adding = true"
      />
    </div>

    <v-divider />

    <v-empty-state v-if="failed" icon="mdi-shield-lock-outline" :text="t('loadFailed')">
      <template #actions>
        <v-btn prepend-icon="mdi-refresh" :text="t('retry')" variant="tonal" @click="load" />
      </template>
    </v-empty-state>

    <v-data-table-virtual
      v-else
      class="users"
      fixed-header
      :headers="headers"
      height="100%"
      item-value="id"
      :items="users"
    >
      <template #item.userName="{ item }">
        <span>{{ item.userName }}</span>
        <v-chip v-if="item.id === sessionStore.userId" class="ms-2" size="x-small" :text="t('you')" />
      </template>

      <template #item.isAdmin="{ item }">
        <v-icon v-if="item.isAdmin" :aria-label="t('columns.isAdmin')" color="primary" icon="mdi-check" />
      </template>

      <template #item.createdAt="{ item }">
        {{ d(new Date(item.createdAt), "shortDateTime") }}
      </template>

      <template #item.lastSeenAt="{ item }">
        {{ item.lastSeenAt ? d(new Date(item.lastSeenAt), "shortDateTime") : "–" }}
      </template>

      <template #item.actions="{ item }">
        <div class="d-flex justify-end flex-nowrap">
          <!-- Admins manage their own account in Settings -->
          <ConfirmDialog
            v-if="item.twoFactorEnabled"
            confirm-icon="mdi-shield-off-outline"
            :confirm-text="t('turnOff')"
            :title="t('turnOffTwoFactor')"
            @confirm="turnOffTwoFactor(item)"
          >
            <template #activator="{ props: confirmProps }">
              <Tooltip location="left" :text="t('turnOffTwoFactor')">
                <template #activator="{ props: tooltipProps }">
                  <v-btn
                    :aria-label="t('turnOffTwoFactor')"
                    :disabled="isSelf(item) || busyId === item.id"
                    icon="mdi-shield-key-outline"
                    variant="text"
                    v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                  />
                </template>
              </Tooltip>
            </template>

            {{ t("turnOffMessage", { name: item.userName }) }}
          </ConfirmDialog>

          <Tooltip location="left" :text="item.isAdmin ? t('demote') : t('promote')">
            <template #activator="{ props }">
              <v-btn
                :aria-label="item.isAdmin ? t('demote') : t('promote')"
                :disabled="isSelf(item) || busyId === item.id"
                :icon="item.isAdmin ? 'mdi-shield-remove-outline' : 'mdi-shield-plus-outline'"
                variant="text"
                v-bind="props"
                @click="toggleAdmin(item)"
              />
            </template>
          </Tooltip>

          <Tooltip location="left" :text="t('resetPassword')">
            <template #activator="{ props }">
              <v-btn
                :aria-label="t('resetPassword')"
                :disabled="isSelf(item)"
                icon="mdi-lock-reset"
                variant="text"
                v-bind="props"
                @click="resetUser = item; resetting = true"
              />
            </template>
          </Tooltip>

          <ConfirmDialog :title="t('deleteTitle')" @confirm="deleteUser(item)">
            <template #activator="{ props: confirmProps }">
              <Tooltip location="left" :text="t('delete')">
                <template #activator="{ props: tooltipProps }">
                  <v-btn
                    :aria-label="t('delete')"
                    color="error"
                    :disabled="isSelf(item) || busyId === item.id"
                    icon="mdi-delete-outline"
                    variant="text"
                    v-bind="mergeProps(confirmProps, tooltipProps ?? {})"
                  />
                </template>
              </Tooltip>
            </template>

            {{ t("deleteMessage", { name: item.userName }) }}
          </ConfirmDialog>
        </div>
      </template>
    </v-data-table-virtual>
  </div>

  <AddUserDialog v-model="adding" @added="users.push($event)" />
  <ResetPasswordDialog v-model="resetting" :user="resetUser" />
</template>

<script setup lang="ts">
  import type { AdminUserData } from "@/models/api.ts"
  import { mergeProps } from "vue"
  import { useDisplay } from "vuetify/framework"
  import { addAlert } from "@/services/alert.ts"
  import { useApi } from "@/services/api.ts"
  import { useSessionStore } from "@/stores/session.ts"

  definePage({
    meta: { admin: true }
  })

  const { t, d } = useI18n()
  const { adminApi } = useApi()
  const { mobile, smAndDown } = useDisplay()
  const sessionStore = useSessionStore()
  const users = ref<AdminUserData[]>([])
  const failed = ref(false)
  const busyId = ref<number>()
  const adding = ref(false)
  const resetting = ref(false)
  const resetUser = ref<AdminUserData>()

  const headers = computed(() => [
    { title: t("columns.userName"), key: "userName" },
    { title: t("columns.isAdmin"), key: "isAdmin", align: "center" as const },
    ...(smAndDown.value ? [] : [{ title: t("columns.createdAt"), key: "createdAt" }]),
    { title: t("columns.lastSeenAt"), key: "lastSeenAt" },
    { title: t("columns.noteCount"), key: "noteCount", align: "end" as const },
    { title: "", key: "actions", sortable: false, align: "end" as const }
  ])

  function isSelf(user: AdminUserData) {
    return user.id === sessionStore.userId
  }

  // A cancelled password prompt or an offline start leaves the page with a retry button
  async function load() {
    try {
      users.value = await adminApi.users()
      failed.value = false
    } catch {
      failed.value = true
    }
  }

  async function toggleAdmin(user: AdminUserData) {
    busyId.value = user.id
    try {
      await adminApi.updateUser(user.id, { isAdmin: !user.isAdmin })
      user.isAdmin = !user.isAdmin
      addAlert({ type: "success", message: t(user.isAdmin ? "promoted" : "demoted", { name: user.userName }) })
    } finally {
      busyId.value = undefined
    }
  }

  async function turnOffTwoFactor(user: AdminUserData) {
    busyId.value = user.id
    try {
      await adminApi.turnOffTwoFactor(user.id)
      user.twoFactorEnabled = false
      addAlert({ type: "success", message: t("turnedOff", { name: user.userName }) })
    } finally {
      busyId.value = undefined
    }
  }

  async function deleteUser(user: AdminUserData) {
    busyId.value = user.id
    try {
      await adminApi.deleteUser(user.id)
      users.value = users.value.filter(u => u.id !== user.id)
      addAlert({ type: "success", message: t("deleted", { name: user.userName }) })
    } finally {
      busyId.value = undefined
    }
  }

  await load()
</script>

<style scoped>
  .users {
    flex: 1 1 0;
    min-height: 0;
  }
</style>

<i18n lang="json" locale="en">
{
  "addUser": "Add user",
  "loadFailed": "The users couldn't be loaded.",
  "you": "you",
  "columns": {
    "userName": "Name",
    "isAdmin": "Admin",
    "createdAt": "Created",
    "lastSeenAt": "Last seen",
    "noteCount": "Notes"
  },
  "promote": "Make admin",
  "demote": "Remove admin rights",
  "promoted": "{name} is now an admin.",
  "demoted": "{name} is no longer an admin.",
  "turnOffTwoFactor": "Turn off two-factor authentication",
  "turnOff": "Turn off",
  "turnOffMessage": "Turn off the two-factor authentication of {name}? Only do this if they lost their authenticator app and recovery codes. They can then log in with just their password, and turn it on again in Settings.",
  "turnedOff": "{name} no longer has two-factor authentication.",
  "resetPassword": "Reset password",
  "deleteTitle": "Delete user",
  "deleteMessage": "Delete {name} with all of their notes and groups? This can't be undone.",
  "deleted": "{name} was deleted."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "addUser": "Felhasználó hozzáadása",
  "loadFailed": "Nem sikerült betölteni a felhasználókat.",
  "you": "Ön",
  "columns": {
    "userName": "Név",
    "isAdmin": "Adminisztrátor",
    "createdAt": "Létrehozva",
    "lastSeenAt": "Utoljára aktív",
    "noteCount": "Jegyzetek"
  },
  "promote": "Adminisztrátorrá tétel",
  "demote": "Adminisztrátori jog elvétele",
  "promoted": "{name} mostantól adminisztrátor.",
  "demoted": "{name} már nem adminisztrátor.",
  "turnOffTwoFactor": "Kétlépcsős azonosítás kikapcsolása",
  "turnOff": "Kikapcsolás",
  "turnOffMessage": "Kikapcsolja {name} kétlépcsős azonosítását? Csak akkor tegye meg, ha elvesztette a hitelesítő alkalmazását és a helyreállítási kódjait. Ezután a jelszavával is be tud jelentkezni, és a Beállításokban újra bekapcsolhatja.",
  "turnedOff": "{name} kétlépcsős azonosítása ki van kapcsolva.",
  "resetPassword": "Jelszó visszaállítása",
  "deleteTitle": "Felhasználó törlése",
  "deleteMessage": "Törli {name} felhasználót az összes jegyzetével és csoportjával együtt? Ez nem vonható vissza.",
  "deleted": "{name} törölve."
}
</i18n>
