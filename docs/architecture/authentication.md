# Sessions and authentication

## Sessions

- **Tokens:** 32 random bytes, base64url. Only the SHA-256 hash is stored, and sessions are found by it.
- **Kinds:** `Web` (a browser), `App` (the Android app's WebView), `Device` (the widgets' read-only token, a child of an App session) and `Connector` (a connected AI app, see [AI apps](ai-apps.md)). Lifetimes are 30, 180, 365 and 180 days and slide: when `LastSeenAt` is over an hour old it is updated, `ExpiresAt` moves on and the cookie is sent again.
- **Cookie:** `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/`, no `Domain`, and always a `Max-Age` (the remaining lifetime), because the WebView drops session cookies when its process dies.
- **Schemes:** one `SessionAuthenticationHandler` registered as `Session` (the cookie) and `Device` (`Authorization: Device <token>`), and `ConnectorAuthenticationHandler` as `Connector` (`Authorization: Bearer <token>`). The default scheme, `SessionOrDevice`, picks `Connector` for `/mcp` and one of the others by the header elsewhere, so the rate limiter knows the user of widget and AI app requests too. It grants nothing: each policy authenticates again with its own scheme. The policies are `Session` (the default), `Fresh` (a recently entered password), `Admin` (the same, for admins), `Device` and `Connector`.
- **Validation cache:** validated sessions are cached for 60 s, keyed by token hash. Entries carry a generation number, and every revoke, reauthentication or user change bumps it, so cached entries are read again on their next use. It also wakes the open pages, whose session may be gone (see [Sync protocol](sync.md#sync-protocol)). Anything cached (the user's name, `IsAdmin`, `ReauthenticatedAt`, the session itself) must change through `ISessionService` (`Revoke`, `RevokeAll`, `RequestErase`, `Reauthenticate`) or be followed by `InvalidateCache()`.
- **Device sessions** are created from an App session only (`POST /api/Account/DeviceSession`), replace that session's earlier ones (one widget token per install), and work only for `GET /api/Widget`, which accepts nothing else. `WidgetController` doesn't derive from `ControllerWithUserBase`, whose `[Authorize]` (the `Session` policy) would be combined with `Device`.

## Login

- **Login:** passwords use ASP.NET's `PasswordHasher` (rehashed when it asks for it); an unknown user is checked against a dummy hash, so the timing doesn't reveal which names exist. The log has the user's id and the address of a failed login, never the name as typed, which may be a password in the wrong field. Every password check (login, reauthentication, changing the name or password, adding a passkey, two-factor settings) goes through `PasswordService.Check`, which applies the lockout below. The `login` rate limit adds 10 requests a minute per address. User names are 1–64 characters after trimming, without control characters; new passwords are 8–256 characters.
- **Lockout** (`LoginThrottleService`): 5 failures in 15 minutes, reset by a success. An attempt counts as failed before it is checked (`TryStart`), so parallel guesses can't pass the limit together. There are two counts, so that strangers can't lock the user out:
  - logins from unknown devices share one per normalized name entered, whether the user exists or not. While it is used up, a new device can't log in, even with the right password;
  - the user's sessions (reauthentication, changing the name or password) and known devices share one per user. It is one count for all of them on purpose: otherwise collecting sessions or device cookies would multiply the guesses.
- **Known devices** (`KnownDeviceService`): a complete login (the code included) and every session renewal set the cookie `<session cookie's name>_device_<user id>` for a year: the time of the first login on the device, and an HMAC of it and the user id with a key kept in `StateStorage`. It has the session cookie's attributes and survives a logout. It chooses the count, and tells known devices from new ones for the notices; the session keeps the time as `DeviceKnownSince`. A cookie of 1.14.1, without a time, is a device known since always.

## Login notices

A login without the cookie of a known device leaves a `NewLogin` notice (`NoticeService`; `SessionService.CreateLogin` writes them). Its `CreatedAt` is the new device's `DeviceKnownSince`, which is what ties the two together. An account's first login (no session, note, group or dashboard yet) leaves none. A new passkey (`PasskeyAdded`) and a new AI app or access token (`ConnectionAdded`) leave one under the same rules, with the time of the device that added it as `CreatedAt`. The sync pull brings the open notices, so there is no other request for them. They have no revision of their own: writing, reading and dismissing one raises the user's `SyncRevision` and wakes the open pages, which then pull (`RaiseSyncRevision`, `ISyncNotifier.Notify`). Someone who got in with the password must not be able to hide theirs, so:
- notices about shared notes are the same on every device. The newest 100 of each sort are sent (AI apps, the others about the account, shared notes), so neither invitations nor access tokens, which a stranger could make by the hundred, can push out the notice of a login;
- a device never gets its own notice, also after logging in again;
- only devices known before the notice close it, or mark it as read, for everyone. From a newer one an answer is accepted and changes nothing, and the client hides the notice (or shows it as read) on that device alone (`hiddenNotices` and `readNotices` in the session store). A thief who clears the cookies between two logins therefore can't close the first notice with the second;
- "Log it out" ends every session with that `DeviceKnownSince`, which includes the AI apps that the device connected, deletes the passkeys that it added and the notices about both, ends everything that it shared, and sets `RejectedAt`, which hides the notice. The next login with the device's cookie finds the notice and shows it again, until someone answers "It was me", which deletes the row;
- "Disconnect" on the notice of an AI app (`…/Disconnect`) ends the connection whichever device asks, because each of them could do it in Settings too. Whether it also closes the notice for everyone follows the rule above.

## Erasing a lost device

`DELETE /api/Account/Sessions/{id}?erase=true` sets `EraseRequestedAt` on a Web or App session and keeps it and its widget session for a year.
- It deletes the passkeys that the device added and disconnects the AI apps that it connected, with the notices about both, in the same transaction.
- `Validate` doesn't accept these sessions. Only after it refused a token does the handler ask `IsEraseRequested`, so a mistake there can't let anyone in. The answer is a 401 `DeviceErased`, which leaves the cookie in place, because the device confirms with it.
- `POST /api/Auth/Erased` (the cookie or the widgets' token) deletes the sessions, leaves a `DeviceErased` notice and clears both cookies. It answers 204 also when nothing was waiting.
- Everything that logs out many sessions uses `RevokeAll`, which leaves the waiting ones; without its session a device could never learn it. Revoking one by itself ends the wait.
- A page from before this gets a 426 first, which is checked before the authentication, so it updates itself and is then erased by the new one.

## Two-factor authentication

TOTP with the values every authenticator app supports (SHA-1, 6 digits, 30 seconds), per user and off by default (`TwoFactorService`, `Utils/Totp.cs`).
- **Turning on:** `Setup` takes the password (a recent login isn't enough, because it may have been one with a passkey), makes a new secret and keeps it in memory for 30 minutes, bound to the session; its response is the only one that ever holds the secret. The first valid code of that session stores it.
- **Login:** the password is checked first, and only a right one without a code is answered with 403 `TwoFactorRequired`, so nobody else learns who uses it. The login page then sends the same request again with the code; the server keeps nothing in between.
- **Codes** are accepted one step before and after the current one. Each works once: `LastStep` is raised by an update that requires a lower one, so of two requests with the same code one fails, and codes older than the last used one fail too. The code that turned it on counts as used.
- **Recovery codes:** ten of 80 random bits in base32, stored as SHA-256 hashes (enough for random values of this length). Using one deletes its row. They work wherever a code does.
- **Lockout:** wrong codes have their own two counts, split like those of the passwords, under keys in lower case, which can't equal a normalized user name. A right password must not reset them, or someone who knows the password could guess codes without end.
- **Turning off** and replacing the recovery codes need the password and a code in the same request, because with two-factor authentication a recent confirmation may have been only a code.
- **The secret** is stored as it is, because checking a code needs it, and a key kept next to it in the same database would add nothing: `DATABASE_KEY` is what protects it.

## Passkeys

.NET's `PasskeyHandler<UserDbo>` does the cryptography (`PasskeyService`, `Utils/PasskeySetup.cs`). It needs `AddIdentityCore` and a store (`PasskeyStore`, which only reads), and nothing else of ASP.NET Identity is used.
- **Rules:** the screen lock is required (user verification), and so is a passkey that knows its user (`notes-user-<id>`, which must never change). It belongs to the host name of the request (`Host`). An answer must come from a page on that host over https (localhost: also http), on any port, not in a frame of another site, or from an app signed with an accepted certificate (`android:apk-key-hash:…`): the release certificate, a constant in `PasskeysConfig`, and `Passkeys:AndroidCertificates`.
- **Requests:** a `PasskeyTicket` keeps the challenge in memory for 10 minutes, for one purpose (login, reauthentication, adding) and one session. Only a success uses it up, so the login page can send the same answer again with the two-factor code. The options and the browser's answer travel as JSON texts, because only the handler reads them.
- **Login** gives the same session as a password. With two-factor authentication on it answers 403 `TwoFactorRequired` until a code comes, unless `PasskeysSkipCode` is set (which needs the password and a code). There is no lockout for wrong answers, since they can't be guessed.
- **Adding** needs the password, and a code with two-factor authentication on. It leaves a `PasskeyAdded` notice, under the rules of login notices.
- **The device:** `DeviceTime` ties a passkey to the device that added it, like `DeviceKnownSince` ties the notices; a session without that time (from before the notices) counts as a device of its own (`SessionDbo.GetDeviceTime`).
- **Deleting** (`DeletePasskeys`) comes after the sessions are revoked, and `Add` checks its session inside an immediate transaction, so a device that is being logged out can't add another one.
- **`UnknownPasskey`** means that nobody on the server has the passkey, and the browser then tells the password manager to forget it. In doubt the answer is `InvalidPasskey`. The log has the reason of every refusal.
- **Off** (`DISABLE_PASSKEYS`, read once at startup): `PasskeysOnlyAttribute` answers 404, the asset links file isn't mapped, `GET /api/Info` says so, and the rows stay.

## Reauthentication and admins

- **Reauthentication** (`POST /api/Auth/Reauthenticate`) takes the password, or only a code while two-factor authentication is on, or a passkey instead of either. Changing the user name or password always takes the current password, so that an unlocked phone with the app, the authenticator and a passkey isn't enough to take over the account. Adding a passkey and turning two-factor authentication on take it for the same reason.
- **Admin freshness:** the `Admin` policy needs `IsAdmin` and a password (or a code or passkey) entered within the last 10 minutes (`ReauthenticatedAt`; a login counts). Otherwise it answers 403 `ReauthenticationRequired`, and the web app asks for the password (`POST /api/Auth/Reauthenticate`) and retries. `MeResponse.freshUntil` tells the client when the window ends, so it can colour the Admin menu item without a request; `ISessionService.GetFreshUntil` is the one place that adds the window.
- **Admin guards:** an admin can't change themselves through the admin API (`Self`): not the user name, password, admin flag or two-factor authentication, and no deleting. Settings does what is allowed, with the current password, which a session opened with only a code or a passkey doesn't prove. The last admin can't be demoted or deleted (`LastAdmin`, checked before `Self`), in one immediate transaction. Changing other admins needs nothing more than the fresh session.

## Revocation

| Action | Sessions revoked |
|---|---|
| Logout, or logging out one session in Settings | that session and its device sessions; what the device connected or added stays |
| Disconnecting an AI app, in Settings or on its notice | that connection's session |
| Password change | every session except the current one and its device sessions, AI apps included |
| "Log it out" on a login notice | the sessions of that device, the AI apps and access tokens it connected, and the passkeys it added |
| Erasing a lost device | that session and its device sessions, which wait for the device, and the AI apps, access tokens and passkeys as above |
| Password reset by an admin or with `RESET_PASSWORD` | all of the user's sessions, and all passkeys |
| Turning on two-factor authentication | as for a password change, only when the user asks for it; turning it off revokes none |
| User deleted | everything, by cascade |

## Rate limits

30 requests a second per signed-in user (cookie or device token), 10 a second per connected AI app, 10 a second per address for anonymous requests and for the OAuth endpoints, and the `login` policy. An IPv6 address counts as its /64 network (`GetRateLimitAddress`), because one device can use all of it. A rejection is 429 `RateLimited` with `Retry-After`.
