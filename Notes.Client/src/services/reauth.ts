type ReauthRequest = {
  promise: Promise<boolean>
  resolve: (confirmed: boolean) => void
}

// The pending password prompt, shown by ReauthDialog
export const reauthRequest = shallowRef<ReauthRequest>()

/**
 * Asks for the password through ReauthDialog. Concurrent callers share one prompt.
 * @returns true once the session was reauthenticated, false if the user cancelled.
 */
export function requestReauthentication() {
  if (reauthRequest.value) {
    return reauthRequest.value.promise
  }

  let resolve!: (confirmed: boolean) => void
  const promise = new Promise<boolean>(r => (resolve = r))
  reauthRequest.value = {
    promise,
    resolve: confirmed => {
      reauthRequest.value = undefined
      resolve(confirmed)
    }
  }

  return promise
}
