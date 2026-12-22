import vuetify from "eslint-config-vuetify"
import jsonc from "eslint-plugin-jsonc"
import vue from "eslint-plugin-vue"

export default vuetify({
  ts: true
}, {
  plugins: {
    vue // It is already included in the vuetify config, but we need to explicitly add it here for vue/block-order to work
  },
  rules: {
    "@stylistic/quotes": ["error", "double", { avoidEscape: true }],
    "@stylistic/comma-dangle": ["error", "never"],
    "@stylistic/space-before-function-paren": ["error", "never"],
    "@stylistic/spaced-comment": ["error", "always", { markers: ["/", "#region", "#endregion"] }],
    "@stylistic/operator-linebreak": ["error", "after", { overrides: { "?": "before", ":": "before" } }],
    "vue/block-order": ["error", { order: ["template", "script:not([setup])", "script[setup]", "style:not([scoped])", "style[scoped]", "i18n[locale='en']", "i18n[locale='hu']"] }]
  }
}, {
  // The JSON in the <i18n> blocks
  files: ["**/*.vue"],
  plugins: { jsonc },
  rules: {
    "jsonc/comma-dangle": ["error", "never"],
    "jsonc/comma-style": "error",
    "jsonc/indent": ["error", 2],
    "jsonc/key-spacing": "error",
    "jsonc/no-dupe-keys": "error",
    "jsonc/object-curly-newline": ["error", { multiline: true, minProperties: 1 }],
    "jsonc/object-property-newline": "error",
    "jsonc/quote-props": ["error", "always"],
    "jsonc/quotes": ["error", "double"]
  }
})
