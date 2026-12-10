import { liveQuery } from "dexie"
import { onScopeDispose, type ShallowRef, shallowRef } from "vue"

/**
 * A Dexie query as a ref. It runs again whenever the data it read changes, also from another tab, until the component or scope is disposed.
 */
export function useLiveQuery<T>(querier: () => T | Promise<T>, initial: T): Readonly<ShallowRef<T>> {
  const value = shallowRef(initial)
  const subscription = liveQuery(querier).subscribe({
    next: result => {
      value.value = result
    },
    error: error => console.error(error)
  })

  onScopeDispose(() => subscription.unsubscribe())
  return value
}
