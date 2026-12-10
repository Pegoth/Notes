/**
 * A failed API request. It was already reported (alert, password prompt or login redirect), so callers only need to stop.
 * `status` is undefined when the server wasn't reached.
 */
export class ApiError extends Error {
  readonly status?: number
  readonly code?: string

  constructor(message: string, status?: number, code?: string, options?: ErrorOptions) {
    super(message, options)
    this.name = "ApiError"
    this.status = status
    this.code = code
  }
}
