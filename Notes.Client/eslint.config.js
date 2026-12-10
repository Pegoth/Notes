import vueI18n from "@intlify/eslint-plugin-vue-i18n"
import vuetify from "eslint-config-vuetify"
import vue from "eslint-plugin-vue"

export default vuetify({
  ts: true
}, {
  plugins: {
    vue, // It is already included in the vuetify config, but we need to explicitly add it here for vue/block-order to work
    vueI18n
  },
  rules: {
    "@stylistic/quotes": ["error", "double", { avoidEscape: true }],
    "@stylistic/comma-dangle": ["error", "never"],
    "@stylistic/space-before-function-paren": ["error", "never"],
    "@stylistic/spaced-comment": ["error", "always", { markers: ["/", "#region", "#endregion"] }],
    "@stylistic/operator-linebreak": ["error", "after", { overrides: { "?": "before", ":": "before" } }],
    "vue/block-order": ["error", { order: ["template", "script:not([setup])", "script[setup]", "style:not([scoped])", "style[scoped]", "i18n[locale='en']", "i18n[locale='hu']"] }]
  }
})
