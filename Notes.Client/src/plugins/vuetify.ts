import { createVuetify } from "vuetify"
import { en, hu } from "vuetify/locale"
import "@mdi/font/css/materialdesignicons.css"
import "vuetify/styles"

// https://vuetifyjs.com/en/introduction/why-vuetify/#feature-guides
export default createVuetify({
  locale: {
    locale: "en",
    fallback: "en",
    messages: { en, hu }
  },
  theme: {
    defaultTheme: "system"
  }
})
