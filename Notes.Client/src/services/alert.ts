import i18n from "@/plugins/i18n.ts"

type AlertType = "error" | "success" | "warning" | "info"

type Alert = {
  id: string
  title?: string
  message: string
  type?: AlertType
  timeout?: number
}

export const alerts = ref<Alert[]>([])

let counter = 0

export function addAlert(alertOrError: Omit<Alert, "id"> | Error) {
  if (alertOrError instanceof Error) {
    alertOrError = {
      title: i18n.global.t("error"),
      message: alertOrError.message,
      type: "error"
    } as Alert
  }

  const alert = alertOrError as Alert
  alert.id = `alert-${counter++}`
  alerts.value.push(alert)

  // Set default timeout for success alert to 5 seconds
  if (!alert.timeout && alert.type == "success") {
    alert.timeout = 5000
  }

  if (alert.timeout && alert.timeout > 0) {
    setTimeout(() => removeAlert(alert.id), alert.timeout)
  }
}

export function removeAlert(id: string) {
  const i = alerts.value.findIndex(alert => alert.id === id)
  if (i !== -1) {
    alerts.value.splice(i, 1)
  }
}
