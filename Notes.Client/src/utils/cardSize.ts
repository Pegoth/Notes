// The size of the cards in the card view, set per device in Settings, in CSS pixels
export const cardWidth = { min: 200, max: 600, default: 260, step: 10 }
export const cardHeight = { min: 120, max: 1000, default: 360, step: 10 }

// A stored value taken back into its range; anything that isn't a number gives the default
export function clampCardSize(value: unknown, limits: typeof cardWidth) {
  return typeof value === "number" && Number.isFinite(value) ? Math.min(limits.max, Math.max(limits.min, Math.round(value))) : limits.default
}

// The custom properties a card grid sets for its cards: every card is exactly this high, and the columns are at least this wide
export function cardSizeStyle(width: unknown, height: unknown) {
  return {
    "--card-width": `${clampCardSize(width, cardWidth)}px`,
    "--card-height": `${clampCardSize(height, cardHeight)}px`
  }
}
