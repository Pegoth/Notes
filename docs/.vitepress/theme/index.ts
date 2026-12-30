import type { Theme } from "vitepress"
import DefaultTheme from "vitepress/theme"
import { addImagePopup } from "./imagePopup"
import "photoswipe/style.css"
import "./style.css"

export default {
  extends: DefaultTheme,
  enhanceApp({ router }) {
    if (!import.meta.env.SSR)
      addImagePopup(router)
  }
} satisfies Theme
