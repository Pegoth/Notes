import { clampNumber } from "@/utils/numberSetting.ts"

// The size of the cards in the card view, set per device in Settings, in CSS pixels
export const cardWidth = { min: 200, max: 600, default: 260, step: 10 }
export const cardHeight = { min: 120, max: 1000, default: 360, step: 10 }

// The custom properties a card grid sets for its cards: every card is exactly this high, and the columns are at least this wide
export function cardSizeStyle(width: unknown, height: unknown) {
  return {
    "--card-width": `${clampNumber(width, cardWidth)}px`,
    "--card-height": `${clampNumber(height, cardHeight)}px`
  }
}
