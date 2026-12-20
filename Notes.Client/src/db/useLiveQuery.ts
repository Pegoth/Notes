import { liveQuery, type Subscription } from "dexie"
import { onScopeDispose, type ShallowRef, shallowRef, watch } from "vue"

/**
 * A Dexie query as a ref. It runs again whenever the data it read changes, also from another tab, until the component or scope is disposed.
 */
export function useLiveQuery<T>(querier: () => T | Promise<T>, initial: T): Readonly<ShallowRef<T>> {
  return useLiveQueryFor(() => undefined, querier, initial)
}

/**
 * A live query that depends on a key: it starts again when the key changes. The last result stays until the new one arrives.
 */
export function useLiveQueryFor<K extends string | number | undefined, T>(key: () => K, querier: (key: K) => T | Promise<T>, initial: T): Readonly<ShallowRef<T>> {
  const value = shallowRef(initial)
  let subscription: Subscription | undefined
  watch(key, current => {
    subscription?.unsubscribe()
    subscription = liveQuery(() => querier(current)).subscribe({
      next: result => {
        value.value = result
      },
      error: error => console.error(error)
    })
  }, { immediate: true })

  onScopeDispose(() => subscription?.unsubscribe())
  return value
}
