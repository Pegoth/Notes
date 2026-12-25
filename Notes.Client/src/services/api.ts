import type {
  AccessTokenCreateRequest,
  AccessTokenCreateResponse,
  AdminPasswordResetRequest,
  AdminUserCreateRequest,
  AdminUserData,
  AdminUserUpdateRequest,
  ChangePasswordRequest,
  ChangeUserNameRequest,
  ConnectionApproveRequest,
  ConnectionApproveResponse,
  ConnectionData,
  ConnectionRequestResponse,
  ConnectionsResponse,
  ConnectionUpdateRequest,
  DeviceSessionCreateRequest,
  DeviceSessionCreateResponse,
  ErrorResponse,
  HistoryPullResponse,
  InfoResponse,
  LoginRequest,
  MeResponse,
  PasskeyAddRequest,
  PasskeyAskForCodeRequest,
  PasskeyData,
  PasskeyLoginRequest,
  PasskeyOptionsRequest,
  PasskeyOptionsResponse,
  PasskeysResponse,
  PublicNoteRequest,
  PublicNoteResponse,
  ReauthenticateRequest,
  ReauthenticateResponse,
  RecoveryCodesResponse,
  SessionData,
  ShareAcceptResponse,
  ShareCreateRequest,
  ShareData,
  ShareLinkCreateRequest,
  ShareLinkData,
  ShareLinkOfferResponse,
  ShareLinkRequest,
  SharesResponse,
  ShareUpdateRequest,
  SyncPullResponse,
  SyncPushRequest,
  SyncPushResponse,
  TwoFactorConfirmRequest,
  TwoFactorEnableRequest,
  TwoFactorResponse,
  TwoFactorSetupRequest,
  TwoFactorSetupResponse
} from "@/models/api.ts"
import type { HistoryQuery } from "@/sync/history.ts"
import axios, { type AxiosResponse } from "axios"
import i18n from "@/plugins/i18n.ts"
import router from "@/router"
import { addAlert } from "@/services/alert.ts"
import { ApiError } from "@/services/apiError.ts"
import { eraseDevice } from "@/services/erase.ts"
import { updateOutdatedClient } from "@/services/pwa.ts"
import { requestReauthentication } from "@/services/reauth.ts"
import { useSessionStore } from "@/stores/session.ts"
import { getLoginRoute } from "@/utils/loginRedirect.ts"

// The protocol version sent in X-Notes-Client (ClientProtocol.Current on the server)
export const PROTOCOL_VERSION = 8

export { ApiError } from "@/services/apiError.ts"

declare module "axios" {
  interface AxiosRequestConfig {
    // Network errors, 5xx and 429 raise no alert (startup and background requests)
    background?: boolean
    // An error code that raises no alert, because the caller handles it
    expectedCode?: string
    // Set on the retry after a password prompt, so it is retried only once
    reauthenticated?: boolean
  }
}

const client = axios.create({
  baseURL: "/api",
  headers: {
    "X-Notes-Client": String(PROTOCOL_VERSION)
  }
})

client.interceptors.response.use(undefined, handleError)

// #region Error handling
async function handleError(error: unknown): Promise<AxiosResponse> {
  if (!axios.isAxiosError(error)) {
    throw error
  }

  const { config, response } = error

  // Offline or the server is down
  if (!response) {
    if (!axios.isCancel(error) && !config?.background) {
      addAlert({ type: "error", message: i18n.global.t("errors.network") })
    }

    throw new ApiError(error.message, undefined, undefined, { cause: error })
  }

  const data = response.data as Partial<ErrorResponse> | undefined
  const code = typeof data?.code === "string" ? data.code : undefined
  const apiError = new ApiError(data?.message ?? error.message, response.status, code, { cause: error })

  switch (response.status) {
    case 401: {
      // Not awaited: the erase waits for the running sync, which may be waiting for this request
      if (code === "DeviceErased") {
        void eraseDevice()
        throw apiError
      }

      // Only a wrong login means something else than an ended session
      if (code !== "InvalidCredentials") {
        await onUnauthorized()
        throw apiError
      }
      break
    }
    case 403: {
      // Never log out on a 403
      if (code === "ReauthenticationRequired" && config && !config.reauthenticated) {
        if (await requestReauthentication()) {
          return client.request({ ...config, reauthenticated: true })
        }

        throw apiError
      }

      // The caller asks for the code, which is no error
      if (code === "TwoFactorRequired") {
        throw apiError
      }
      break
    }
    case 426: {
      await onClientOutdated()
      throw apiError
    }
  }

  // Background requests retry on their own and show their state elsewhere (the sync status)
  if (config?.background && (response.status >= 500 || response.status === 429)) {
    throw apiError
  }

  if (code === undefined || code !== config?.expectedCode) {
    showError(code, response)
  }

  throw apiError
}

function showError(code: string | undefined, response?: AxiosResponse) {
  const key = `errors.${code}`
  const retryAfter = Number(response?.headers["retry-after"])
  const minutes = Number.isFinite(retryAfter) && retryAfter > 0 ? Math.ceil(retryAfter / 60) : 1

  addAlert({
    type: "error",
    message: code && i18n.global.te(key) ? i18n.global.t(key, { minutes }) : i18n.global.t("errors.unknown")
  })
}

// The session is gone: forget it and log in again, but keep the local data
async function onUnauthorized() {
  const session = useSessionStore()
  const route = router.currentRoute.value

  // Already handled by a concurrent request
  if (!session.isLoggedIn) {
    return
  }

  session.clear()
  addAlert({ type: "warning", message: i18n.global.t("errors.Unauthorized") })

  // A page that opens without a session stays, and asks for the login itself
  if (!route.meta.public) {
    await router.replace(getLoginRoute(route.fullPath))
  }
}

const outdatedReloadKey = "notes-outdated-reload"
let isOutdatedShown = false

// The server no longer supports this build: fetch the new one
async function onClientOutdated() {
  // The service worker installs the new version and reloads into it
  if (await updateOutdatedClient()) {
    return
  }

  // Without a service worker a reload fetches the new build. At most once a minute, in case it isn't deployed yet.
  const isControlled = "serviceWorker" in navigator && navigator.serviceWorker.controller !== null
  const lastReload = Number(sessionStorage.getItem(outdatedReloadKey))
  if (!isControlled && Date.now() - lastReload >= 60_000) {
    sessionStorage.setItem(outdatedReloadKey, String(Date.now()))
    location.reload()
    return
  }

  // Background requests keep failing until then, so say it once
  if (!isOutdatedShown) {
    isOutdatedShown = true
    showError("ClientOutdated")
  }
}
// #endregion

// #region Endpoints
const authApi = {
  async login(request: LoginRequest) {
    const resp = await client.post<MeResponse>("Auth/Login", request)
    return resp.data
  },
  async startPasskeyLogin() {
    const resp = await client.post<PasskeyOptionsResponse>("Auth/Passkey/Options")
    return resp.data
  },
  async loginWithPasskey(request: PasskeyLoginRequest) {
    const resp = await client.post<MeResponse>("Auth/Passkey", request)
    return resp.data
  },
  async logout() {
    await client.post("Auth/Logout")
  },
  // By the cookie of the session that is waiting to be erased
  async erased() {
    await client.post("Auth/Erased", undefined, { background: true })
  },
  async me() {
    const resp = await client.get<MeResponse>("Auth/Me", { background: true })
    return resp.data
  },
  async startPasskeyReauthentication() {
    const resp = await client.post<PasskeyOptionsResponse>("Auth/Reauthenticate/Options")
    return resp.data
  },
  async reauthenticate(request: ReauthenticateRequest) {
    const resp = await client.post<ReauthenticateResponse>("Auth/Reauthenticate", request)
    return resp.data
  }
}

const accountApi = {
  async changeUserName(request: ChangeUserNameRequest) {
    await client.put("Account/UserName", request)
  },
  async changePassword(request: ChangePasswordRequest) {
    await client.put("Account/Password", request)
  },
  async sessions() {
    const resp = await client.get<SessionData[]>("Account/Sessions")
    return resp.data
  },
  // erase: also deletes the notes stored on the device, the next time it is online
  async revokeSession(id: number, erase = false) {
    await client.delete(`Account/Sessions/${id}`, { params: erase ? { erase } : undefined })
  },
  async noticesRead(ids: number[]) {
    await client.post("Account/Notices/Read", { ids })
  },
  // NotFound: it was answered on another device meanwhile
  async noticeSeen(id: number) {
    await client.post(`Account/Notices/${id}/Seen`, undefined, { expectedCode: "NotFound" })
  },
  async noticeLogOut(id: number) {
    await client.post(`Account/Notices/${id}/LogOut`, undefined, { expectedCode: "NotFound" })
  },
  async noticeDisconnect(id: number) {
    await client.post(`Account/Notices/${id}/Disconnect`, undefined, { expectedCode: "NotFound" })
  },
  async logoutEverywhere() {
    await client.post("Account/LogoutEverywhere")
  },
  async twoFactor() {
    const resp = await client.get<TwoFactorResponse>("Account/TwoFactor", { background: true })
    return resp.data
  },
  async setupTwoFactor(request: TwoFactorSetupRequest) {
    const resp = await client.post<TwoFactorSetupResponse>("Account/TwoFactor/Setup", request)
    return resp.data
  },
  async enableTwoFactor(request: TwoFactorEnableRequest) {
    const resp = await client.post<RecoveryCodesResponse>("Account/TwoFactor", request)
    return resp.data.recoveryCodes
  },
  async disableTwoFactor(request: TwoFactorConfirmRequest) {
    await client.post("Account/TwoFactor/Disable", request)
  },
  async replaceRecoveryCodes(request: TwoFactorConfirmRequest) {
    const resp = await client.post<RecoveryCodesResponse>("Account/TwoFactor/RecoveryCodes", request)
    return resp.data.recoveryCodes
  },
  // The cards that show them report a failure themselves, or do without
  async passkeys() {
    const resp = await client.get<PasskeysResponse>("Account/Passkeys", { background: true })
    return resp.data
  },
  async startPasskey(request: PasskeyOptionsRequest) {
    const resp = await client.post<PasskeyOptionsResponse>("Account/Passkeys/Options", request)
    return resp.data
  },
  async addPasskey(request: PasskeyAddRequest) {
    const resp = await client.post<PasskeyData>("Account/Passkeys", request)
    return resp.data
  },
  async deletePasskey(id: number) {
    await client.delete(`Account/Passkeys/${id}`)
  },
  async setAskAfterPasskey(request: PasskeyAskForCodeRequest) {
    await client.put("Account/Passkeys/AskForCode", request)
  },
  // The Android app mints its widgets' token by itself, so network errors raise no alert
  async createDeviceSession(request: DeviceSessionCreateRequest) {
    const resp = await client.post<DeviceSessionCreateResponse>("Account/DeviceSession", request, { background: true })
    return resp.data
  }
}

// The connected AI apps. All but list and disconnect need a recent password.
const connectionsApi = {
  // Settings shows a failure itself
  async list() {
    const resp = await client.get<ConnectionsResponse>("Connections", { background: true })
    return resp.data
  },
  async request(clientId: string) {
    const resp = await client.get<ConnectionRequestResponse>("Connections/Request", { params: { clientId } })
    return resp.data
  },
  async approve(request: ConnectionApproveRequest) {
    const resp = await client.post<ConnectionApproveResponse>("Connections/Approve", request)
    return resp.data
  },
  async createToken(request: AccessTokenCreateRequest) {
    const resp = await client.post<AccessTokenCreateResponse>("Connections/Token", request)
    return resp.data
  },
  async update(id: number, request: ConnectionUpdateRequest) {
    const resp = await client.put<ConnectionData>(`Connections/${id}`, request)
    return resp.data
  },
  async disconnect(id: number) {
    await client.delete(`Connections/${id}`)
  }
}

// Sharing notes with other users
const sharesApi = {
  // Who shows it reports a failure itself
  async list() {
    const resp = await client.get<SharesResponse>("Shares", { background: true })
    return resp.data
  },
  async invite(request: ShareCreateRequest) {
    const resp = await client.post<ShareData>("Shares/People", request)
    return resp.data
  },
  async update(id: number, request: ShareUpdateRequest) {
    const resp = await client.put<ShareData>(`Shares/People/${id}`, request)
    return resp.data
  },
  async stop(id: number) {
    await client.delete(`Shares/People/${id}`)
  },
  // The answers to an invitation. ShareEnded: it was withdrawn or answered meanwhile
  async answer(id: number, answer: "Accept" | "Decline" | "Ignore") {
    await client.post(`Shares/Invitations/${id}/${answer}`)
  },
  async stopIgnoring(id: number) {
    await client.delete(`Shares/Ignored/${id}`)
  },
  // A received note that is no longer shared becomes the user's own
  async adopt(noteId: string) {
    await client.post(`Shares/Received/${noteId}/Adopt`)
  },
  async createLink(request: ShareLinkCreateRequest) {
    const resp = await client.post<ShareLinkData>("Shares/Links", request)
    return resp.data
  },
  async updateLink(id: number, request: ShareUpdateRequest) {
    const resp = await client.put<ShareLinkData>(`Shares/Links/${id}`, request)
    return resp.data
  },
  async revokeLink(id: number) {
    await client.delete(`Shares/Links/${id}`)
  },
  // The page of the link says it when it doesn't work (ShareEnded)
  async linkOffer(token: string) {
    const resp = await client.post<ShareLinkOfferResponse>("Shares/Link", { token } satisfies ShareLinkRequest, { background: true, expectedCode: "ShareEnded" })
    return resp.data
  },
  async acceptLink(token: string) {
    const resp = await client.post<ShareAcceptResponse>("Shares/Link/Accept", { token } satisfies ShareLinkRequest, { expectedCode: "ShareEnded" })
    return resp.data
  }
}

// What visitors without an account may ask for. The page reports the failures itself.
const publicApi = {
  async note(request: PublicNoteRequest) {
    const resp = await client.post<PublicNoteResponse>("Public/Note", request, { background: true, expectedCode: "ShareEnded" })
    return resp.data
  }
}

const adminApi = {
  async users() {
    const resp = await client.get<AdminUserData[]>("Admin/Users")
    return resp.data
  },
  async createUser(request: AdminUserCreateRequest) {
    const resp = await client.post<AdminUserData>("Admin/Users", request)
    return resp.data
  },
  async updateUser(id: number, request: AdminUserUpdateRequest) {
    await client.patch(`Admin/Users/${id}`, request)
  },
  async resetPassword(id: number, request: AdminPasswordResetRequest) {
    await client.put(`Admin/Users/${id}/Password`, request)
  },
  async turnOffTwoFactor(id: number) {
    await client.delete(`Admin/Users/${id}/TwoFactor`)
  },
  async deleteUser(id: number) {
    await client.delete(`Admin/Users/${id}`)
  }
}

// Sync requests are always background requests: the sync status shows failures, and the engine retries
const syncApi = {
  async pull(since: number) {
    const resp = await client.get<SyncPullResponse>("Sync", { params: { since }, background: true })
    return resp.data
  },
  async push(request: SyncPushRequest) {
    const resp = await client.post<SyncPushResponse>("Sync", request, { background: true })
    return resp.data
  },
  async history(query: HistoryQuery) {
    const resp = await client.get<HistoryPullResponse>("History", { params: query, background: true })
    return resp.data
  }
}

const infoApi = {
  async get() {
    const resp = await client.get<InfoResponse>("Info", { background: true })
    return resp.data
  }
}

export function useApi() {
  return { authApi, accountApi, connectionsApi, sharesApi, publicApi, syncApi, adminApi, infoApi }
}
// #endregion

// #region Session helpers
/**
 * Refreshes the cached identity. Offline, the cached one stays in use.
 */
export async function refreshSession() {
  const session = useSessionStore()
  if (!session.isLoggedIn || !navigator.onLine) {
    return
  }

  try {
    session.set(await authApi.me())
  } catch {
    // Already handled: offline, or redirected to the login page
  }
}

/**
 * Forgets the cached identity and opens the login page.
 */
export async function endSession() {
  useSessionStore().clear()
  await router.replace("/login")
}
// #endregion
