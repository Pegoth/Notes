/**
 * The sections of the Settings page in their order. The id is also the section's address: /settings/<id>.
 */
export const settingsSections = [
  { id: "groups", icon: "mdi-folder-multiple-outline" },
  { id: "dashboards", icon: "mdi-view-dashboard-outline" },
  { id: "sharing", icon: "mdi-share-variant-outline" },
  { id: "device", icon: "mdi-monitor-cellphone" },
  { id: "account", icon: "mdi-account-outline" },
  { id: "connections", icon: "mdi-connection" },
  { id: "sync", icon: "mdi-cloud-sync-outline" },
  { id: "about", icon: "mdi-information-outline" }
] as const

export type SettingsSectionId = typeof settingsSections[number]["id"]

export function isSettingsSection(value: unknown): value is SettingsSectionId {
  return settingsSections.some(s => s.id === value)
}
