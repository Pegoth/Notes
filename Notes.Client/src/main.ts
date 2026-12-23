import { createApp } from "vue"
import { registerPlugins } from "@/plugins"
import router from "@/router"
import { ApiError } from "@/services/api.ts"
import { startNative } from "@/services/native.ts"
import { startServiceWorker } from "@/services/pwa.ts"
import App from "./App.vue"
import "unfonts.css"
import "@/styles/site.css"

const app = createApp(App)
registerPlugins(app)

// Failed API requests were already reported to the user, so callers can let them propagate
app.config.errorHandler = error => {
  if (!(error instanceof ApiError)) {
    console.error(error)
  }
}

window.addEventListener("unhandledrejection", event => {
  if (event.reason instanceof ApiError) {
    event.preventDefault()
  }
})

app.mount("#app")

// Inside the Android app: connects to its bridge (needs Pinia for the theme and the language)
startNative()

// Caches the app for offline use and looks for new versions (ReloadPrompt). Not for those who only visit a public page: it would store the app in their browser, and
// a new version could reload a note that can be opened only once.
if (!router.resolve(location.pathname).meta.standalone) {
  startServiceWorker()
}
