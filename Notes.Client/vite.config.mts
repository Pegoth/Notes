/// <reference types="vitest/config" />
import { readFileSync } from "node:fs"
import { fileURLToPath, URL } from "node:url"
import VueI18nPlugin from "@intlify/unplugin-vue-i18n/vite"
import Vue from "@vitejs/plugin-vue"
import AutoImport from "unplugin-auto-import/vite"
import Fonts from "unplugin-fonts/vite"
import Components from "unplugin-vue-components/vite"
import { defineConfig } from "vite"
import Vuetify, { transformAssetUrls } from "vite-plugin-vuetify"
import { VueRouterAutoImports } from "vue-router/unplugin"
import VueRouter from "vue-router/vite"

const appVersion = (JSON.parse(readFileSync(new URL("package.json", import.meta.url), "utf8")) as { version: string }).version

// https://vitejs.dev/config/
export default defineConfig({
  plugins: [
    VueRouter({ dts: "src/typed-router.d.ts", caseSensitive: false }),
    Vue({
      template: { transformAssetUrls }
    }),
    // https://github.com/vuetifyjs/vuetify-loader/tree/master/packages/vite-plugin#readme
    Vuetify({
      autoImport: true,
      styles: {
        configFile: "src/styles/settings.scss"
      }
    }),
    Fonts({
      fontsource: {
        families: [
          {
            name: "Roboto",
            weights: [400, 500, 700],
            styles: ["normal"]
          }
        ]
      }
    }),
    AutoImport({
      imports: [
        "vue",
        "vue-i18n",
        VueRouterAutoImports,
        {
          pinia: ["defineStore", "storeToRefs"]
        }
      ],
      dts: "src/auto-imports.d.ts",
      eslintrc: {
        enabled: true
      },
      vueTemplate: true
    }),
    Components({
      dts: "src/components.d.ts"
    }),
    VueI18nPlugin()
  ],
  build: {
    // The main chunk (Vue, Vuetify, vue-i18n, axios and the shell) is over 500 kB, but every page needs it, so splitting it wouldn't speed up the first load
    chunkSizeWarningLimit: 1000
  },
  define: {
    "process.env": {},
    // Shown in Settings > About
    "import.meta.env.VITE_APP_VERSION": JSON.stringify(appVersion),
    "import.meta.env.VITE_BUILD_TIME": JSON.stringify(new Date().toISOString())
  },
  resolve: {
    alias: {
      "@": fileURLToPath(new URL("src", import.meta.url))
    },
    extensions: [
      ".js",
      ".json",
      ".jsx",
      ".mjs",
      ".ts",
      ".tsx",
      ".vue"
    ]
  },
  server: {
    host: "0.0.0.0",
    port: 9853,
    strictPort: true,
    proxy: {
      "/api": {
        target: "https://localhost:9852",
        changeOrigin: true,
        secure: false,
        ws: true
      }
    }
  },
  test: {
    environment: "node",
    include: ["src/**/*.test.ts"],
    // An in-memory IndexedDB for the local database
    setupFiles: ["fake-indexeddb/auto"]
  }
})
