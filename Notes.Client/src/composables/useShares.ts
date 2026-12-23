import type { SharesResponse } from "@/models/api.ts"
import { useApi } from "@/services/api.ts"
import { useSyncStore } from "@/stores/sync.ts"

/**
 * What the user shares, for as long as `isActive`. The answers of others arrive as notices, so it is loaded again with those.
 */
export function useShares(isActive: () => boolean = () => true) {
  const { sharesApi } = useApi()
  const syncStore = useSyncStore()
  const shares = ref<SharesResponse>()
  const failed = ref(false)

  async function load() {
    try {
      shares.value = await sharesApi.list()
      failed.value = false
    } catch {
      failed.value = true
    }
  }

  watch([isActive, () => syncStore.notices], ([active]) => {
    if (active) {
      void load()
    }
  }, { immediate: true })

  return { shares, failed, load }
}
