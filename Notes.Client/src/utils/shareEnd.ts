/**
 * How long an invitation or a link lasts, as chosen in the Share dialog. "keep" is the end that it has already.
 */
export type ShareEndChoice = "keep" | "never" | "1" | "7" | "30" | "custom"

export interface ShareEnd {
  choice: ShareEndChoice
  // Of the custom choice
  amount: number
  unit: "hours" | "days"
}

// About 27 years in days; enough, and far from the end of what a date can hold
export const MAX_SHARE_END_AMOUNT = 9999

const HOUR = 60 * 60 * 1000

/**
 * What the dialog starts with: the end that is set, or never.
 */
export function newShareEnd(expiresAt?: string | null): ShareEnd {
  return { choice: expiresAt ? "keep" : "never", amount: 12, unit: "hours" }
}

export function isValidShareEnd({ choice, amount }: ShareEnd): boolean {
  return choice !== "custom" || (Number.isInteger(amount) && amount >= 1 && amount <= MAX_SHARE_END_AMOUNT)
}

/**
 * When it ends; null: never.
 * @param expiresAt The end that it has already, for "keep".
 */
export function getExpiresAt(end: ShareEnd, expiresAt?: string | null, now = Date.now()): string | null {
  switch (end.choice) {
    case "keep": {
      return expiresAt ?? null
    }
    case "never": {
      return null
    }
    case "custom": {
      return new Date(now + end.amount * (end.unit === "hours" ? HOUR : 24 * HOUR)).toISOString()
    }
    default: {
      return new Date(now + Number(end.choice) * 24 * HOUR).toISOString()
    }
  }
}
