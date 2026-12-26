// A number the user sets in Settings
export interface NumberLimits {
  min: number
  max: number
  default: number
  step: number
}

/**
 * A stored value as a whole number within its limits; anything that isn't a number gives the default.
 */
export function clampNumber(value: unknown, limits: NumberLimits): number {
  return typeof value === "number" && Number.isFinite(value) ? Math.min(limits.max, Math.max(limits.min, Math.round(value))) : limits.default
}
