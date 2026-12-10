import type { App } from "vue"
import i18n from "@/plugins/i18n"
import pinia from "@/plugins/pinia"
import vuetify from "@/plugins/vuetify"
import router from "@/router"

export function registerPlugins(app: App) {
  app.use(vuetify)
  // The router guard reads the session store, so Pinia comes first
  app.use(pinia)
  app.use(i18n)
  app.use(router)
}
