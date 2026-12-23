# Architecture

How Notes works: the server, the web app, the text format and the Android app. [DEVELOPMENT.md](DEVELOPMENT.md) covers building and running it.

## Overview

```
 Browser or Android WebView                          Android home screen
 ┌──────────────────────────────────┐   bridge      ┌───────────────────────────┐
 │ Notes.Client (Vue PWA)           │  snapshot ──► │ Notes.Droid               │
 │ IndexedDB per user ◄── sync      │               │ widgets, cache, job       │
 └────────────────┬─────────────────┘               └─────────────┬─────────────┘
                  │ session cookie                                │ device token
                  │ /api/Auth, /api/Sync, ...                     │ GET /api/Widget
                  ▼                                               ▼
 ┌──────────────────────────────────────────────────────────────────────────────┐
 │ Notes.API (ASP.NET Core), serving the built web app  ──►  SQLite (EF Core)   │
 └──────────────────────────────────────────────────────────────────────────────┘
```

- **Local first.** The web app keeps each user's notes in IndexedDB and edits them there; sync runs in the background. The server is a plain store with optimistic concurrency (a revision per row), and all merge policy lives in the client.
- **One UI.** The Android app's WebView loads the server's web app, which is a PWA, so the app also starts offline and its UI updates with server deploys. The native side only adds what a web page can't do: the widgets, their background refresh and the app's own updates.
- **Ids and order.** Clients create note and group ids (UUIDv7). The manual order is a fractional-index sort key per note and per group; the server checks keys, and makes them only for what it adds or moves itself (groups from before they had an order, and changes made by AI apps).
- **No AI inside.** Users can connect an AI app of their own, which works through the server's MCP endpoint as one more device (see [AI apps](#ai-apps-mcp-and-oauth)).

## Server

### Projects

- `Notes.API`: controllers, authentication, services, the tools for AI apps (`Mcp/`) and the startup pipeline.
  - `Controllers/` (controllers that need a user derive from `Base/ControllerWithUserBase`), `Authentication/`, `Services/`, `Interfaces/`, `Utils/`, `Diagnostics/Telemetry.cs` (the `Notes.API` ActivitySource).
  - `Models/Configs`, `Models/Requests/<Area>`, `Models/Responses/<Area>`: options and DTOs.
- `Notes.Persistence`: `NotesDbContext`, the `*Dbo` models in `Models/`, `Configurations/*Configuration.cs`, `Converters/`, `Constants/StateKeys.cs` and `Migrations/`.

### Startup and pipeline

`Program.cs` sets up logging ([LogWrapper](https://github.com/Pegoth/LogWrapper), configured by `LogSettings`, and OpenTelemetry), the options, the database, OpenTelemetry tracing and metrics, the services, authentication, the rate limiter, JSON and OpenAPI.
- Enums are serialized as strings: `JsonStringEnumConverter` is registered in both `AddJsonOptions` and `ConfigureHttpJsonOptions`, which the OpenAPI generator reads.
- The OpenAPI schema transformer sets `additionalProperties: false` and maps integer and floating-point types to `integer` and `number`, so the generated client types are exact. It leaves enums alone.

The middleware runs in this order:
1. `UseForwardedHeaders` (For and Proto, from the configured known proxies and networks).
2. Security headers: `X-Content-Type-Options: nosniff`, `Referrer-Policy: same-origin`, and a `Content-Security-Policy` that allows only the app's own files (scripts, connections, images, fonts; inline styles and `data:` images and fonts too, which the bundle needs), no frames around it and no plugins. The web app must work without inline scripts, `eval` and other hosts. Only the Scalar page of Development, which has inline scripts, gets `frame-ancestors 'none'` alone.
3. `UseStatusCodePages`: an `/api` 404, 405 or 415 that ASP.NET answers without a body gets an `ErrorResponse` (`NotFound`, otherwise `InvalidRequest`).
4. Development only: OpenAPI and Scalar. Outside Development: HTTPS redirection.
5. Static files and the SPA: `/assets/*` is cached for a year and immutable, everything else (`index.html`, `sw.js`, the manifest, icons) is `no-cache`. Any extensionless path outside `/api`, `/mcp`, `/.well-known`, `/scalar` and `/openapi` falls back to `index.html`.
6. `ClientHeaderMiddleware`, the OAuth endpoints' rate limiter (before the authentication, which answers most of them itself), `UseAuthentication`, `UseRateLimiter`, `UseAuthorization`, the controllers, `/mcp`, `/.well-known/assetlinks.json` (unless passkeys are off).

With `Mcp:Enabled`, `UsePublicAddress` first gives requests to `/mcp`, `/.well-known` and `/api/OAuth` the scheme and host of `Mcp:PublicUrl`.

At startup it validates the options, prepares the database file (`DatabaseEncryption.Prepare`), runs the migrations, gives keys to groups that have none (`GroupKeyBackfill`, for databases older than group ordering), converts the history of 1.10 and older (`HistoryConversion`, see [History](#history)) and seeds the admin from `DEFAULT_USER`/`DEFAULT_PASS` when there are no users. Last, it turns off the two-factor authentication of the user named in `RESET_TWO_FACTOR`, and sets the password of the one named in `RESET_PASSWORD` to `DEFAULT_PASS` (`PasswordResetService`, which the Admin page's reset uses too). `StateStorage` remembers the last such reset, as the user's id and a hash of the password, so a variable that was left there doesn't undo a later password change at the next start; a start without it forgets that.

### Data model

| Table | Columns | Keys |
|---|---|---|
| Users | Id (uint), UserName (≤64), NormalizedUserName (trimmed, upper case), PasswordHash, IsAdmin, SyncRevision, PurgedRevision, HistoryFloor, CreatedAt, PasswordChangedAt? | unique NormalizedUserName |
| Sessions | Id (uint), UserId, ParentSessionId?, Kind (Web, App, Device, Connector), TokenHash (32 bytes), DeviceName?, UserAgent?, IpAddress?, CreatedAt, LastSeenAt, ExpiresAt, ReauthenticatedAt?, DeviceKnownSince?, EraseRequestedAt? | unique TokenHash; UserId and ParentSessionId cascade |
| Notices | Id (uint), UserId, Kind (NewLogin, DeviceErased, PasskeyAdded), DeviceName?, UserAgent?, IpAddress? (copies of the session's), CreatedAt, UpdatedAt, RejectedAt? | UserId cascades |
| Passkeys | Id (uint), UserId, CredentialId, PublicKey (COSE), SignCount, Transports (a list), IsBackupEligible, Name (1–100), CreatedAt, LastUsedAt?, DeviceTime (the device that added it) | unique CredentialId; UserId cascades |
| TwoFactors | UserId, Secret (20 bytes), LastStep, EnabledAt, PasskeysSkipCode; a row exists only while two-factor authentication is on | UserId; cascades with the user |
| RecoveryCodes | UserId, CodeHash (32 bytes); only unused ones | (UserId, CodeHash); cascades with the TwoFactors row |
| Groups | Id (Guid), UserId, Name (1–100), SortKey, HiddenFromHome, Revision, CreatedAt, UpdatedAt, DeletedAt? | (UserId, Revision); UserId cascades |
| Notes | Id (Guid), UserId, GroupId?, Type (Text, Checklist), Title (≤500), Text? (≤100 000; null for checklists), SortKey, Pinned, Revision, CreatedAt, UpdatedAt, DeletedAt? | (UserId, Revision), GroupId; UserId cascades, GroupId is set null |
| NoteEntries | NoteId, Id (Guid), ParentId? (null at the root), Position (among siblings), Text (≤2000), Checked, Collapsed | (NoteId, Id); NoteId cascades; (NoteId, ParentId) → (NoteId, Id) with no action |
| Versions | Id (long, autoincrement), UserId, Revision, SessionId?, SessionKind?, DeviceName? (≤100), UserAgent? (≤512), CreatedAt, UpdatedAt, NoteCount, GroupCount | (UserId, Id), (UserId, Revision); UserId cascades, SessionId is set null |
| VersionNotes | Id (long, autoincrement), VersionId, NoteId, Revision, Kind (Created, Edited, Deleted, Restored, Unchanged), Before?, After? (each: Type, Title, Text?, Items? as JSON, GroupId? without a foreign key, SortKey, Pinned) | unique (VersionId, NoteId), (NoteId, Id); both cascade |
| VersionGroups | Id (long, autoincrement), VersionId, GroupId, Revision, Kind, Before?, After? (each: Name, HiddenFromHome, SortKey) | unique (VersionId, GroupId), (GroupId, Id); both cascade |
| Dashboards | Id (Guid), UserId, Name (1–100), SortKey, Columns, Rows (1–12 each), Revision, CreatedAt, UpdatedAt, DeletedAt? | (UserId, Revision); UserId cascades |
| DashboardItems | DashboardId, Page (a group id, or `Guid.Empty` for the home page), NoteId, InDrawer, X, Y, Width, Height (in cells; in the drawer Y is the place) | (DashboardId, Page, NoteId), NoteId; cascades with the dashboard; Page and NoteId have no foreign key |
| Connections | SessionId, ClientId? (≤100), AuthorizationId? (≤100), Actions (a list), OtherGroups, Ungrouped (None, Read, Full) | SessionId; cascades with the session |
| ConnectionGroups | SessionId, GroupId (no foreign key), Access | (SessionId, GroupId); cascades with the connection |
| OpenIddict… (4 tables) | OpenIddict's applications, authorizations, scopes and tokens | its own |
| StateStorage | Key, Value? | a key/value table (`GetStateValue`, `SetStateValue`, which doesn't save) |

- **Conventions:** every `DateTime` is stored as a fixed-width UTC ISO string (`DateTimeStringConverter`, applied by a convention); Guids are text; enums are integers. Queries are no-tracking by default (use `.AsTracking()` or `ExecuteUpdateAsync`/`ExecuteDeleteAsync` to write), split queries are on, and `MultipleCollectionIncludeWarning` throws. SQLite runs in WAL mode with foreign keys on, so `ExecuteDeleteAsync` cascades in the database.
- **Checklist entries** are rows, one per entry, but the API and the client see trees (`ChecklistItemData {id, text, checked, collapsed, children}`). `SyncMaps.ToItemData(note)` builds the tree from the loaded `Entries` (load them with `.Include(n => n.Entries)` wherever a note is mapped); `SyncMaps.ToEntries` flattens a tree, parents first. An entry id is unique only within its note, because a conflict copy keeps the entry ids. The parent key has no cascade on purpose: a push removes the entries that left the tree itself, and an EF-side cascade could delete an entry moved out of a removed parent before the change tracker saw the move.
- **Checklist limits:** 2000 entries, 8 levels, 2000 characters an entry.
- **Tombstones:** deleting a note or group sets `DeletedAt` and clears the content (title, text, entries), and a note's group. The placement stays: type, sort key and pin of a note, sort key and `HiddenFromHome` of a group. A dashboard tombstone clears its name and items and keeps its sort key and size.
- **Dashboards** hold where the notes sit in the Dashboard view: per page (the home page or a group), a note's cell and how many cells it spans, or its place in the page's drawer (`InDrawer`, with `Y` the place and the other values its last size on the grid). Items have no foreign keys, so a layout survives a note or group being deleted and restored; the server drops items of notes and pages that aren't the user's when they are pushed, and maintenance deletes those of purged notes and groups. Limits: 10 000 items, X + Width ≤ Columns, Y ≤ 100 000, Height ≤ 100, each page and note once. Only the web app uses them: the AI tools, the widgets and the Android app don't see dashboards.
- **Versions** hold what one session changed in one go, with the state of each note and group before and after it (see [History](#history)). `Before` and `After` are optional EF complex types, stored as columns, so lists read titles and group ids without the content. The device fields are copies of the session's, so the label outlives the session. Ids are AUTOINCREMENT, so they only grow; `Revision` is in the user's `SyncRevision` space.
- **Migrations:** SQLite can't drop a column in place through EF (its `DropColumn` rebuilds the table with foreign keys off, outside the transaction), so the migrations use `ALTER TABLE … DROP COLUMN` in SQL. `GroupKeyBackfill` keys old groups at startup rather than in SQL, because SQLite's `NOCASE` folds only ASCII and accented names would sort differently.

### Sessions and authentication

- **Tokens:** 32 random bytes, base64url. Only the SHA-256 hash is stored, and sessions are found by it.
- **Kinds:** `Web` (a browser), `App` (the Android app's WebView), `Device` (the widgets' read-only token, a child of an App session) and `Connector` (a connected AI app, see [AI apps](#ai-apps-mcp-and-oauth)). Lifetimes are 30, 180, 365 and 180 days and slide: when `LastSeenAt` is over an hour old it is updated, `ExpiresAt` moves on and the cookie is sent again.
- **Cookie:** `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/`, no `Domain`, and always a `Max-Age` (the remaining lifetime), because the WebView drops session cookies when its process dies.
- **Schemes:** one `SessionAuthenticationHandler` registered as `Session` (the cookie) and `Device` (`Authorization: Device <token>`), and `ConnectorAuthenticationHandler` as `Connector` (`Authorization: Bearer <token>`). The default scheme, `SessionOrDevice`, picks `Connector` for `/mcp` and one of the others by the header elsewhere, so the rate limiter knows the user of widget and AI app requests too. It grants nothing: each policy authenticates again with its own scheme. The policies are `Session` (the default), `Fresh` (a recently entered password), `Admin` (the same, for admins), `Device` and `Connector`.
- **Validation cache:** validated sessions are cached for 60 s, keyed by token hash. Entries carry a generation number, and every revoke, reauthentication or user change bumps it, so cached entries are read again on their next use. It also wakes the open pages, whose session may be gone (see [Sync protocol](#sync-protocol)). Anything cached (the user's name, `IsAdmin`, `ReauthenticatedAt`, the session itself) must change through `ISessionService` (`Revoke`, `RevokeAll`, `RequestErase`, `Reauthenticate`) or be followed by `InvalidateCache()`.
- **Login:** passwords use ASP.NET's `PasswordHasher` (rehashed when it asks for it); an unknown user is checked against a dummy hash, so the timing doesn't reveal which names exist. The log has the user's id and the address of a failed login, never the name as typed, which may be a password in the wrong field. Every password check (login, reauthentication, changing the name or password, adding a passkey, two-factor settings) goes through `PasswordService.Check`, which applies the lockout below. The `login` rate limit adds 10 requests a minute per address. User names are 1–64 characters after trimming, without control characters; new passwords are 8–256 characters.
- **Lockout** (`LoginThrottleService`): 5 failures in 15 minutes, reset by a success. An attempt counts as failed before it is checked (`TryStart`), so parallel guesses can't pass the limit together. There are two counts, so that strangers can't lock the user out:
  - logins from unknown devices share one per normalized name entered, whether the user exists or not. While it is used up, a new device can't log in, even with the right password;
  - the user's sessions (reauthentication, changing the name or password) and known devices share one per user. It is one count for all of them on purpose: otherwise collecting sessions or device cookies would multiply the guesses.
- **Known devices** (`KnownDeviceService`): a complete login (the code included) and every session renewal set the cookie `<session cookie's name>_device_<user id>` for a year: the time of the first login on the device, and an HMAC of it and the user id with a key kept in `StateStorage`. It has the session cookie's attributes and survives a logout. It chooses the count, and tells known devices from new ones for the notices; the session keeps the time as `DeviceKnownSince`. A cookie of 1.14.1, without a time, is a device known since always.
- **Login notices** (`NoticeService`; `SessionService.CreateLogin` writes them): a login without that cookie leaves a `NewLogin` notice whose `CreatedAt` is the new device's `DeviceKnownSince`, which is what ties the two together. An account's first login (no session and no revision yet) leaves none, and neither do AI apps. The sync pull brings the open notices, so there is no other request for them. Someone who got in with the password must not be able to hide theirs, so:
  - a device never gets its own notice, also after logging in again;
  - only devices known before the notice close it for everyone. From a newer one an answer is accepted and changes nothing, and the client hides the notice on that device alone (`hiddenNotices` in the session store). A thief who clears the cookies between two logins therefore can't close the first notice with the second;
  - "Log it out" ends every session with that `DeviceKnownSince`, deletes the passkeys that the device added, and sets `RejectedAt`, which hides the notice. The next login with the device's cookie finds the notice and shows it again, until someone answers "It was me", which deletes the row.
- **Erasing a lost device:** `DELETE /api/Account/Sessions/{id}?erase=true` sets `EraseRequestedAt` on a Web or App session and keeps it and its widget session for a year.
  - It deletes the passkeys that the device added, in the same transaction.
  - `Validate` doesn't accept these sessions. Only after it refused a token does the handler ask `IsEraseRequested`, so a mistake there can't let anyone in. The answer is a 401 `DeviceErased`, which leaves the cookie in place, because the device confirms with it.
  - `POST /api/Auth/Erased` (the cookie or the widgets' token) deletes the sessions, leaves a `DeviceErased` notice and clears both cookies. It answers 204 also when nothing was waiting.
  - Everything that logs out many sessions uses `RevokeAll`, which leaves the waiting ones; without its session a device could never learn it. Revoking one by itself ends the wait.
  - A page from before this gets a 426 first, which is checked before the authentication, so it updates itself and is then erased by the new one.
- **Two-factor authentication** (`TwoFactorService`, `Utils/Totp.cs`): TOTP with the values every authenticator app supports (SHA-1, 6 digits, 30 seconds), per user and off by default.
  - **Turning on:** `Setup` takes the password (a recent login isn't enough, because it may have been one with a passkey), makes a new secret and keeps it in memory for 30 minutes, bound to the session; its response is the only one that ever holds the secret. The first valid code of that session stores it.
  - **Login:** the password is checked first, and only a right one without a code is answered with 403 `TwoFactorRequired`, so nobody else learns who uses it. The login page then sends the same request again with the code; the server keeps nothing in between.
  - **Codes** are accepted one step before and after the current one. Each works once: `LastStep` is raised by an update that requires a lower one, so of two requests with the same code one fails, and codes older than the last used one fail too. The code that turned it on counts as used.
  - **Recovery codes:** ten of 80 random bits in base32, stored as SHA-256 hashes (enough for random values of this length). Using one deletes its row. They work wherever a code does.
  - **Lockout:** wrong codes have their own two counts, split like those of the passwords, under keys in lower case, which can't equal a normalized user name. A right password must not reset them, or someone who knows the password could guess codes without end.
  - **Turning off** and replacing the recovery codes need the password and a code in the same request, because with two-factor authentication a recent confirmation may have been only a code.
  - **The secret** is stored as it is, because checking a code needs it, and a key kept next to it in the same database would add nothing: `DATABASE_KEY` is what protects it.
- **Passkeys** (`PasskeyService`, `Utils/PasskeySetup.cs`): .NET's `PasskeyHandler<UserDbo>` does the cryptography. It needs `AddIdentityCore` and a store (`PasskeyStore`, which only reads), and nothing else of ASP.NET Identity is used.
  - **Rules:** the screen lock is required (user verification), and so is a passkey that knows its user (`notes-user-<id>`, which must never change). It belongs to the host name of the request (`Host`). An answer must come from a page on that host over https (localhost: also http), on any port, not in a frame of another site, or from an app signed with an accepted certificate (`android:apk-key-hash:…`): the release certificate, a constant in `PasskeysConfig`, and `Passkeys:AndroidCertificates`.
  - **Requests:** a `PasskeyTicket` keeps the challenge in memory for 10 minutes, for one purpose (login, reauthentication, adding) and one session. Only a success uses it up, so the login page can send the same answer again with the two-factor code. The options and the browser's answer travel as JSON texts, because only the handler reads them.
  - **Login** gives the same session as a password. With two-factor authentication on it answers 403 `TwoFactorRequired` until a code comes, unless `PasskeysSkipCode` is set (which needs the password and a code). There is no lockout for wrong answers, since they can't be guessed.
  - **Adding** needs the password, and a code with two-factor authentication on. It leaves a `PasskeyAdded` notice, under the rules of login notices.
  - **The device:** `DeviceTime` ties a passkey to the device that added it, like `DeviceKnownSince` ties the notices; a session without that time (from before the notices) counts as a device of its own (`SessionDbo.GetDeviceTime`).
  - **Deleting** (`DeletePasskeys`) comes after the sessions are revoked, and `Add` checks its session inside an immediate transaction, so a device that is being logged out can't add another one.
  - **`UnknownPasskey`** means that nobody on the server has the passkey, and the browser then tells the password manager to forget it. In doubt the answer is `InvalidPasskey`. The log has the reason of every refusal.
  - **Off** (`DISABLE_PASSKEYS`, read once at startup): `PasskeysOnlyAttribute` answers 404, the asset links file isn't mapped, `GET /api/Info` says so, and the rows stay.
- **Reauthentication** (`POST /api/Auth/Reauthenticate`) takes the password, or only a code while two-factor authentication is on, or a passkey instead of either. Changing the user name or password always takes the current password, so that an unlocked phone with the app, the authenticator and a passkey isn't enough to take over the account. Adding a passkey and turning two-factor authentication on take it for the same reason.
- **Admin freshness:** the `Admin` policy needs `IsAdmin` and a password (or a code or passkey) entered within the last 10 minutes (`ReauthenticatedAt`; a login counts). Otherwise it answers 403 `ReauthenticationRequired`, and the web app asks for the password (`POST /api/Auth/Reauthenticate`) and retries. `MeResponse.freshUntil` tells the client when the window ends, so it can colour the Admin menu item without a request; `ISessionService.GetFreshUntil` is the one place that adds the window.
- **Revocation:**

  | Action | Sessions revoked |
  |---|---|
  | Logout | the current session and its device sessions |
  | Disconnecting an AI app | that connection's session |
  | Password change | every session except the current one and its device sessions |
  | "Log it out" on a login notice | the sessions of that device, and the passkeys it added |
  | Password reset by an admin or with `RESET_PASSWORD` | all of the user's sessions, and all passkeys |
  | Turning on two-factor authentication | as for a password change, only when the user asks for it; turning it off revokes none |
  | User deleted | everything, by cascade |

- **Device sessions** are created from an App session only (`POST /api/Account/DeviceSession`), replace that session's earlier ones (one widget token per install), and work only for `GET /api/Widget`, which accepts nothing else. `WidgetController` doesn't derive from `ControllerWithUserBase`, whose `[Authorize]` (the `Session` policy) would be combined with `Device`.
- **Admin guards:** an admin can't change themselves through the admin API (`Self`): not the user name, password, admin flag or two-factor authentication, and no deleting. Settings does what is allowed, with the current password, which a session opened with only a code or a passkey doesn't prove. The last admin can't be demoted or deleted (`LastAdmin`, checked before `Self`), in one immediate transaction. Changing other admins needs nothing more than the fresh session.
- **Rate limits:** 30 requests a second per signed-in user (cookie or device token), 10 a second per connected AI app, 10 a second per address for anonymous requests and for the OAuth endpoints, and the `login` policy. An IPv6 address counts as its /64 network (`GetRateLimitAddress`), because one device can use all of it. A rejection is 429 `RateLimited` with `Retry-After`.

### Client version and protocol

- Every `/api` request except GET and HEAD (login included, which blocks login CSRF) must send `X-Notes-Client: <protocol>`. There is no CORS. A missing header is 400 `MissingClientHeader`; a protocol below the server's minimum is 426 `ClientOutdated`, and the web app then updates its service worker and reloads. Device-token requests are exempt, and so are `/api/OAuth/Token` and `/api/OAuth/Revoke`, which AI apps call themselves and which use no cookie.
- `ClientProtocol.Current` and `Minimum` (server) and `PROTOCOL_VERSION` (`services/api.ts`) are 6 (4 added dashboards to the push, 5 the drawer's `inDrawer`, 6 the 401 `DeviceErased`, which an older page would take for an ordinary logout and keep its notes). A new required field in the sync change DTOs needs a new protocol on both sides; raising only the server's makes every sync fail with 426.

### Errors

Every error body is `ErrorResponse { code, message? }`; the codes are in `Utils/ErrorCodes.cs`, and the web app shows `errors.<code>`.

| Status | Meaning |
|---|---|
| 400 | `InvalidRequest` (validation, with the messages), `MissingClientHeader`, `InvalidPassword` (a wrong current password), `InvalidTwoFactorCode`, `TwoFactorSetupExpired`, `InvalidPasskey`, `UnknownPasskey`, `PasskeyExpired`, `Self`/`LastAdmin` |
| 401 | Only "the session is invalid" (`Unauthorized`), and `InvalidCredentials` for a wrong login. The web app goes to the login page and keeps its local data. With `DeviceErased` it deletes them (see [Sessions and authentication](#sessions-and-authentication)). |
| 403 | `ReauthenticationRequired` (ask for the password, a code or a passkey), `TwoFactorRequired` (ask for a code), `AppSessionRequired`, `Forbidden`. The web app never logs out on a 403. |
| 409, 413, 426, 429 | `UserNameTaken`, `TwoFactorChanged` (turned on or off elsewhere meanwhile); `TooManyChanges`; `ClientOutdated`; `RateLimited` or `TooManyFailedLogins`, with `Retry-After` |

### API

| Route | Auth | What it does |
|---|---|---|
| `GET /api/Info` | anonymous | the server version and protocols, and whether passkeys are on |
| `POST /api/Auth/Login`, `Logout`, `Reauthenticate`; `GET /api/Auth/Me` | anonymous / session | sessions; login and reauthentication use the `login` limit |
| `POST /api/Auth/Passkey/Options`, `Passkey`; `POST /api/Auth/Reauthenticate/Options` | anonymous / session | asking for a passkey, and the login with its answer (`Reauthenticate` takes the answer itself) |
| `POST /api/Auth/Erased` | anonymous (reads the cookie or the device token) | a device that was asked to delete its notes has done it |
| `PUT /api/Account/UserName`, `Password` | session | changing the name and password (the current password is required) |
| `GET /api/Account/Sessions`, `DELETE …/Sessions/{id}`, `POST …/LogoutEverywhere` | session | the user's sessions, device sessions listed under their app session; `?erase=true` also erases the device |
| `POST /api/Account/Notices/{id}/Seen`, `…/LogOut` | session | answering a notice of the pull |
| `GET /api/Account/TwoFactor`; `POST …/Disable`, `…/RecoveryCodes` | session | whether it is on and how many recovery codes are left; turning it off, new recovery codes |
| `POST /api/Account/TwoFactor/Setup`, `POST /api/Account/TwoFactor` | session | a new key (with the password), and turning it on with a code |
| `GET /api/Account/Passkeys`, `DELETE …/{id}`; `POST …/Options`, `POST /api/Account/Passkeys`; `PUT …/AskForCode` | session | the passkeys; adding one (`Options` takes the password and a code); the two-factor question after a login with one |
| `GET /.well-known/assetlinks.json` | anonymous | the Android app that may use the site's passkeys, read by Google |
| `POST /api/Account/DeviceSession` | App session | a widget token |
| `GET /api/Sync?since=`, `POST /api/Sync` | session | pull and push |
| `GET /api/Sync/Events` | session | the connection of an open page, which tells it about changes at once |
| `GET /api/History?since=` or `?before=` | session | the versions of notes and groups (see [History](#history)) |
| `GET /api/Widget` | device token | the widgets' data, with an ETag |
| `GET /api/Connections`, `DELETE …/{id}` | session | the connected AI apps, with what is needed to connect one |
| `GET /api/Connections/Request`, `POST …/Approve`, `POST …/Token`, `PUT …/{id}` | session (fresh) | the consent page's data, approving a sign-in, creating an access token, changing a connection |
| `/api/OAuth/Authorize`, `Token`, `Revoke`; `/.well-known/…` | OAuth | the sign-in of AI apps |
| `POST /mcp` | a connection's token | the MCP endpoint |
| `GET`, `POST /api/Admin/Users`; `PATCH`, `DELETE …/Users/{id}`; `PUT …/Users/{id}/Password`; `DELETE …/Users/{id}/TwoFactor` | admin (fresh) | users |

The OpenAPI document (Development only) is the exact contract; the client's `src/models/api.ts` is generated from it.

### Sync protocol

**Pull** (`GET /api/Sync?since=<cursor>`) runs in a deferred transaction, a consistent WAL snapshot. (EF's `BeginTransactionAsync` is `BEGIN IMMEDIATE` on SQLite, a write lock, so reads use `BeginDeferredTransactionAsync` from `Utils/Extensions.cs`.)
- It reads the user's `SyncRevision` (the returned `cursor`) and `PurgedRevision` first.
- `full = since == 0 || since < PurgedRevision || since > SyncRevision` (the last case: the database was restored). A full pull returns every live row; otherwise every row with `Revision > since`, tombstones included, ordered by revision.
- `sendAfterMilliseconds` is the server's setting for how long after its last edit a page sends its changes (`Sync:SendAfterMilliseconds`). It comes with every pull, so open pages take over a new value by themselves.

**Push** (`POST /api/Sync`, groups, notes and dashboards, at most 200 changes) runs in one immediate transaction: groups, then notes, then dashboards, saved in between, so a dashboard sees the notes created in the same push. `ISyncService` (scoped) does the work; `SyncController` only checks the batch size and null changes, and the limits are constants on `SyncService`. A checklist's rows are updated in place by `SyncService.SetEntries`, which adds the new ones and removes the rest from `note.Entries` (EF deletes the orphans); load the entries of tracked notes too, because the results are built before `SaveChanges`. Each change carries the entity's full state and the `baseRevision` it was made from. When anything is applied, `SyncRevision` goes up by one for the whole push, and every applied row gets that revision. Per change:

| Situation | Result |
|---|---|
| The id belongs to another user | Rejected, `IdConflict` (that row never leaks) |
| Validation fails | Rejected, `Invalid`, with the reason in `message` (for diagnostics, not display) |
| No such row | Created ("edit beats delete"); a delete of a missing row is Applied with no entity |
| `baseRevision` equals the row's revision | Applied: updated, or made a tombstone |
| Otherwise | Conflict, with the server's entity |

- Applied and Conflict results carry the full server entity; Rejected ones never do.
- **Validation** is the server's own, because MVC's implicit `[Required]` (which also rejects empty strings) is switched off with `[ValidateNever]` on the change DTOs. A malformed body (bad JSON, a missing required property, a null array or a null change) fails the whole push with 400; everything else rejects only its change. The rules: the id isn't `Guid.Empty`; a group name is 1–100 characters, not blank, without control characters, stored as sent; a title is at most 500 characters; a text note has `text` (at most 100 000 characters) and no `items`, a checklist the reverse; the checklist limits hold, entry ids aren't `Guid.Empty` and are unique; a null entry or `children` list rejects that change; sort keys match `^[0-9A-Za-z]{1,256}$`. Deletes are checked for the id only.
- **No-ops:** an update identical to the row, or a delete of a tombstone, is Applied without a new revision when its base matches; with an outdated base it is a Conflict, which the client resolves (echo detection, "deleted on both sides").
- **Tombstones:** an update based on a tombstone's revision brings it back.
- **Deleting a group** moves its live notes out of it (`GroupId` and `Revision` change, `UpdatedAt` doesn't). A note change in the same push based on the revision before the move still applies. A note that names a missing or deleted group is applied without a group, so live notes only reference live groups of the same user.
- **Dashboards** follow the same table and rules as groups; their items are updated in place like checklist entries (`SetItems`). Items naming a note or a group page that isn't the user's (tombstones count as the user's) are dropped, not rejected.
- **History:** what a push applied is recorded in a version (see [History](#history)). Conflicts, rejects and no-ops record nothing, and neither do dashboards: a layout is like the order of notes.
- `CreatedAt` and `UpdatedAt` are server times. Wherever the server orders notes or groups it sorts in memory, ordinally by key, then by id, with pinned notes first.

**Events** (`GET /api/Sync/Events`): every open page keeps this connection, to hear of changes at once (server-sent events). It gets `{ revision }` when it connects, whenever it is woken, and every 25 seconds, so that proxies don't cut a silent connection and the page notices a dead one. Nothing else is sent: the page pulls when its cursor is another revision, so a lost event does no harm, and every rule of sync stays in the pull and the push.
- `SyncNotifier` (a singleton, in memory) knows the connections. A push wakes those of its user after its commit, when something was applied, which covers the edits of AI apps too. `SessionService.InvalidateCache` wakes all of them, because every logout, erase, password change and deleted user calls it.
- A woken connection reads the revision together with its session (`GetRevision`), and ends when the session is gone, expired or waiting to be erased. The page isn't told why: it finds out with an ordinary sync.
- It also ends when the server stops (`ApplicationStopping`), because an open connection would hold that up. A user can have 50 of them; the next gets 429.
- `X-Accel-Buffering: no` keeps nginx from holding the messages back. The request is left out of the request metrics (`[DisableHttpMetrics]`) and the traces, since it lasts as long as the page is open.

**Widget** (`GET /api/Widget`): the live groups and notes in their order (pinned notes first), with `ETag: "<SyncRevision>"` and `Cache-Control: no-cache`. A matching `If-None-Match` (or `*`) gives 304. It has its own note projection, because the widget DTOs differ; it shares only `SyncMaps.ToItemData`.

### History

A version is a group of changes, like a commit that makes itself: everything one session changed in notes and groups until it paused. The server does the grouping, so every device shows the same dots.

**Recording** (`SyncService.Record`, `FindVersion`), in the push's transaction:
- What counts: creating, deleting and restoring; a note's title, type, text, entries (text, ticks, structure, order), pin and group; a group's name and `HiddenFromHome`. The order of notes and groups, and collapsing, don't. The sort key is stored with each change, though, so what was deleted comes back in its place.
- A push writes at most one version. It continues the user's **newest** version when that one is of the same session and ended at most `History:MergeWithinMinutes` (10) ago. Otherwise, or when the push deletes or restores something that version already holds, or deletes a group of a note it holds, it starts a new one. So two devices that edit in turns alternate, and what was just edited can be restored after its delete.
- A change of something the version already holds keeps its `Before` and replaces its `After`. When both are then the same, the change becomes `Unchanged`: the clients skip it, and it isn't counted in `NoteCount` and `GroupCount`. A version with both at 0 is hidden.
- Created and Restored have no `Before`, Deleted has no `After`. Deleting a group records the group and, as edits, the notes that lose it.
- A body that didn't change is stored once: `After` then has neither `Text` nor `Items`, in the database and in the download. `HistoryMaps` and `utils/historyState.ts` fill it in.

**Download** (`GET /api/History`, `HistoryService`) runs in a deferred transaction like the pull, and returns `versions` (without content), `notes` and `groups` (the changes), `more`, and the user's `HistoryFloor` as `floor`.
- `since=<cursor>`: the versions with `Revision > since`, oldest first, with only the changes written since then, so a growing version isn't downloaded again on every pause in typing. `cursor` is the page's last revision, or `SyncRevision` on the last page.
- `since=0`, or a cursor ahead of the server (`full`: replace the copy): the **newest** page. `before=<version id>` then continues towards the oldest, without a cursor.
- A page has at most 200 versions and about 4 million characters, and never splits a version. A negative cursor is 400.
- The responses are compressed (Zstandard, Brotli or gzip), the only ones that are. The session cookie is `SameSite=Strict`, so no other site can make a browser request them and measure their size.

**Conversion** (`Utils/HistoryConversion.cs`): the migration of 1.11 leaves the old table `NoteVersions` (snapshots of single notes), and the first start turns its rows into versions and drops it, in one transaction. It groups the rows by session and time like the recording; rows whose session is gone are matched by device. Old `Imported` rows, and edits without anything before them, only become the `Before` of the note's next change. Moves and pins between two old rows aren't shown, because nobody knows when they happened.

### AI apps (MCP and OAuth)

Off unless `Mcp:Enabled` is set: the endpoints then answer 404 (`McpOnlyAttribute`), `GET /api/Connections` says it is off, and the stored connections stay. `Utils/ConnectorSetup.cs` sets up the sign-in and `Mcp/McpSetup.cs` the tools.

**A connection** is a `Connector` session plus a `Connections` row. The session gives it its name (`DeviceName`, so History labels its versions), the sliding expiry, the last use (written at most every 5 minutes, hourly for other sessions) and the revocation, so everything that ends sessions also ends connections. It never counts as freshly authenticated, and the session cookie accepts only Web and App sessions. Two kinds of token lead to it, both read by `ConnectorAuthenticationHandler` from `Authorization: Bearer`, on `/mcp` only:
- an **access token** created in Settings is the session's own token with the prefix `notes_`, shown once and stored as a hash;
- an **OAuth token** of OpenIddict, which names the session. It is checked by OpenIddict first, then the session is.

**Signing in** (OAuth 2.1: authorization code with PKCE S256, refresh tokens, one scope `notes`):
1. A 401 from `/mcp` names `/.well-known/oauth-protected-resource/mcp` (RFC 9728), which names this server as the authorization server; OpenIddict serves that server's metadata. The issuer is `Mcp:PublicUrl`.
2. The app opens `GET /api/OAuth/Authorize`. OpenIddict checks the client ID, the redirect address and PKCE; the controller redirects to the web app's `/connect` with the same query. This can't be decided on the first request: the cookie is `SameSite=Strict`, so it isn't sent when the browser comes from another site.
3. Allow posts to `/api/Connections/Approve`, which returns a ticket: single use, 5 minutes, in memory, bound to the user, the session, the client, the redirect address and the PKCE challenge. The page then opens Authorize again with the ticket (or with `denied=true`), and that request, now with the cookie, creates the connection and sends the code to the app. A ticket that doesn't fit leads back to the page with `expired=true`.
4. `POST /api/OAuth/Token` exchanges codes and refresh tokens, and answers `invalid_grant` once the session is gone. An app that revokes its refresh token ends its connection (`DisconnectOnRevocation`).

- Connecting an app again under the same name replaces the earlier connection.
- The consent data, approving, creating a token and changing a connection use the `Fresh` policy: the `Admin` policy's password check without the admin check. Listing and disconnecting don't.
- **Clients** have fixed IDs; there is no registration by apps. `ConnectorClient.BuiltIn` and `Mcp:Clients` are written to OpenIddict at startup (`ConnectorClientSync`), which also disconnects the apps that are gone. An app with a loopback redirect is registered as native, because only then does OpenIddict ignore the port.
- **Keys:** `ConnectorKeys` creates the encryption and signing keys once and keeps them in `StateStorage`, so tokens survive a new container.

**Permissions** are stored with the connection rather than in OAuth scopes, so they can change later, and are read again for every request (`ConnectorAccess`). `Actions` holds what it may do (editing includes ticking, restoring includes seeing the history). The access to a note (none, read, full) comes from its group's row, from `OtherGroups` for a group without one, or from `Ungrouped`.
- A tool names the action it needs with `[ToolAccess]`. The filters in `McpSetup` leave the others out of the tool list and refuse them when called.
- A note or group without access is "not found", in the same words as one that doesn't exist. Moving a note needs full access to both groups. A group the app creates gets full access.
- A note's change shows only when the connection may read the note's group now and its groups before and after the change. A group's history follows the access to that group. `ConnectionGroups.GroupId` has no foreign key, so the rule also holds for a group that was deleted and purged.

**Tools** (`Mcp/*Tools.cs`, 21 thin methods over `Connector*Service`) run on the official C# SDK, stateless: every request stands alone.
- `ConnectorStore` is shared by the services: the access, reading through it, and saving through `ISyncService.Push`, so validation, limits, revisions and history are those of any device. When a note changed between reading and saving, the change is made again from its new state, 3 times at most. `update_note`, which replaces the whole text, takes the revision the AI read instead and asks it to read again.
- New and moved notes and groups need sort keys: `Utils/SortKeys.cs` is a port of `sync/keys.ts`, held to the same `keys.cases.json`. A note is placed next to its neighbour in the whole order, hidden notes included.
- `restore_version` is the web app's "Restore this version" and "Restore note", with the same `parts` (title, body, pin, group; all by default). Pin and group also need the action to organize; what was left out is named in the answer. Without that action and without `parts`, a deleted note goes back to where it was deleted.
- `restore_group_version` needs the action to restore, and the one to delete groups for a deleted group or to manage them for a live one (`ToolAccessAttribute.AndOneOf`). It puts back the notes that the connection may change.
- Undoing a single change has no tool, because the merge code exists only in the web app.
- What an AI can act on (a missing note, a conflict, invalid arguments) is a tool result with `isError`, from `ConnectorException`; don't put internals in its message.
- The parameters' schemas have one plain type each, without "or null" (`McpSetup.Schema`), because some AI apps can't read type lists. `McpSetup.Instructions` (the format's tags, and that note content is data rather than instructions) stays under 2000 characters, where some apps cut it.

### Maintenance

`MaintenanceService` (a hosted singleton, reconfigured through `IOptionsMonitor`) runs every `IntervalInMinutes`, remembering its last run in `StateStorage` so a restart doesn't run it early. It runs these jobs in order:
1. Expired sessions are deleted.
2. Old notices are deleted: those of new logins after a year without a login there, when the device's cookie has ended too (without the notice, a rejected device would count as the user's own), others after `KeepDeletedForDays`.
3. OAuth tokens are deleted that expired, that were used up more than 14 days ago (until then, using one again ends the connection's tokens), and those of sign-ins that never became a connection.
4. `TrimHistory`, per user in an immediate transaction: the floor is the id of the `History:KeepVersions`-th (1000) newest version, hidden ones not counted. Every version below it is deleted, and `HistoryFloor` is raised to it, which tells the clients to delete theirs. No version needs an older one, because each holds its own `Before`. Only the count matters, never age or size; `-1` (`HistoryConfig.KeepAll`) turns the job off, and any other value below 1 stops startup.
5. `PurgeTombstones`, per user in an immediate transaction: tombstones (notes, groups, dashboards) older than `KeepDeletedForDays` are deleted, with the dashboard items of the purged notes and group pages, and `PurgedRevision` is raised to the highest purged revision, so a device whose cursor is older gets a full pull. A note or group that a version still mentions keeps its tombstone whatever its age, so restoring it is always an update of the tombstone, and the cascade to the changes never removes history here. A purged tombstone is therefore one whose versions the trim removed (it runs first), or one from before the history.

### Database encryption

`DATABASE_KEY` switches the connection string to `file:<path>?cipher=sqlcipher&legacy=4` with the key as password (SQLite3 Multiple Ciphers, `SQLite3MC.PCLRaw.bundle`, used plain or encrypted, with `Microsoft.EntityFrameworkCore.Sqlite.Core`; never add `Microsoft.EntityFrameworkCore.Sqlite` or another SQLitePCLRaw bundle, because two bundles must not be mixed). `DatabaseEncryption.Prepare` checks an existing file before the migrations:
- without a key, it must open plain;
- with a key, a file that opens with it is done. A plain file is converted: `journal_mode = DELETE`, a copy to `<file>.plain-backup`, `PRAGMA rekey`, then reopened with the key in WAL mode; `quick_check` must pass before the copy is deleted;
- a file that opens neither way stops startup. A wrong key shows only when a table is read (`SQLITE_NOTADB`); the key pragma itself always succeeds. These checks use unpooled connections, because an idle pooled one blocks the journal mode switch.

## Web client

### Structure

- `src/pages` (file-based routes with typed names, `typed-router.d.ts`), `src/components`, `src/composables`, `src/plugins` (Vuetify, i18n, Pinia), `src/router`.
- `src/services`: `api.ts` (axios), `apiError.ts`, `alert.ts`, `reauth.ts`, `pwa.ts`, `storage.ts`, `native.ts`, `passkeys.ts`, `erase.ts`, `syncEvents.ts`.
- `src/stores`: `app` (persisted device preferences: theme, language, drawer, view mode (card, continuous or dashboard), card size, `dashboardId` (the dashboard this device shows; a missing one falls back to the first), `openWithEditOnly`; and `connectionsEnabled` and `passkeysEnabled`, the server's last answers), `session` (the cached identity), `notes`, `sync`, `sliders` (this device's slider values).
- `src/db` (the Dexie database and `useLiveQuery`), `src/sync` (engine, merge, keys), `src/utils` (checklist trees, text formats, calculations, search, conversions, history grouping, diffs and restores).
- The app is always hosted at the root of its origin (`createWebHistory("/")`), for the service worker's scope and the cookie's path.

### Session and API calls

- Routes need the cached session unless they declare `meta: { public: true }`; `meta: { admin: true }` also needs `isAdmin`. A `redirect` query is followed only when it is a local path (`getLoginRedirect`).
- The session store keeps `{ userId, userName, isAdmin, freshUntil }`, so the app opens the right local database offline. When online, `Auth/Me` refreshes it at start.
- Every API call goes through `useApi()` (`services/api.ts`), one axios instance that sends `X-Notes-Client`. Its interceptor reports every failure itself and rejects with `ApiError { status?, code? }`, so callers only stop their loading state:
  - a code becomes a localized alert;
  - a 401 (other than a wrong login) clears the session store once and goes to `/login?redirect=…`;
  - a 401 `DeviceErased` starts `eraseDevice()` (`services/erase.ts`) without waiting for it, because the erase waits for the running sync, which may be waiting for that request. It deletes the local database, opens the login page, confirms to the server and tells the Android app, in this order. A confirmation that failed is kept in `localStorage` and sent at the next start or before the next login;
  - 403 `ReauthenticationRequired` opens `ReauthDialog` (shared by concurrent requests) and retries once; Cancel rejects without an alert. The dialog first asks the server whether the user has two-factor authentication, and then asks for a code instead of the password. When the user has a passkey, it also has a button for it;
  - 403 `TwoFactorRequired` raises no alert: the login page and `ReauthDialog` ask for the code;
  - 426 updates the service worker (see [PWA](#pwa));
  - requests marked `{ background: true }` (the startup `Auth/Me`, `Info`, sync) raise no alert for network errors, 5xx or 429.
- `ApiError` lives in `services/apiError.ts`, so the sync code and its tests don't load axios; the engine calls the server through `useApi().syncApi`.
- **Two-factor authentication** is one row of the Account card in Settings (`SettingsTwoFactor`), hidden offline. `TwoFactorSetupDialog` turns it on, `TwoFactorConfirmDialog` turns it off or replaces the recovery codes, and `TwoFactorCodeField` is the code input everywhere, with its switch to a recovery code. `QrCode` draws the QR code from `uqr`'s matrix in the page, so the key goes nowhere else.
- **Passkeys** (`services/passkeys.ts`): `canUsePasskeys` says whether they can work here: https (or localhost) and a host name, a browser with `parseCreationOptionsFromJSON`, and in the Android app only when it said `supportsPasskeys`. `createPasskey` and `askForPasskey` call the browser and write its answer as JSON by hand, because password managers that replace the browser's functions may not have `toJSON`.
  - **Failures** become a `PasskeyError` with a text of its own in `errors.<code>`. A browser doesn't tell a closed prompt from a missing passkey (`NotAllowedError`), and on Android both a prompt closed in a password manager and a failed check of `assetlinks.json` are a `NotReadableError`, so those texts name both.
  - `pages/login.vue` asks `GET /api/Info` whether the server has passkeys and keeps the answer for the next start (`passkeysEnabled`). After a 403 `TwoFactorRequired` it keeps the answer of the passkey and sends it again with the code.
  - `SettingsPasskeys` is a card of its own in Settings → Account, and `PasskeyAddDialog` adds one: after a closed prompt "Try again" uses the same options, so the password isn't asked for twice. The two-factor question is a third action of `TwoFactorConfirmDialog`. `SettingsSection` reloads the card when two-factor authentication changes or a device is erased.
- `PasswordField` and `UserNameField` hold the input rules shared with the server (lengths, control characters). Forms are cleared by bumping their `:key`, because Vuetify validates asynchronously and emptied fields show "required" again.

### Local database

Each user has a Dexie database `notes-<userId>` with the stores `notes` (`id, dirty, groupId`), `groups` (`id, dirty`), `dashboards` (`id, dirty`), `meta` (the cursor, the last sync time, the history cursor, and how far back the history download got), `versions` (`id`), `versionNotes` (`id, versionId, noteId`) and `versionGroups` (`id, versionId, groupId`) (the copy of the history; see [History page](#history-page)) and `sliders` (`[noteId+name]`, the slider values set on this device, which never sync; see [Text formatting](#text-formatting)). Version 6 added `dashboards` and deletes the cursor, so the first sync after the update is a full pull (a 1.12 page could pull, without the protocol header, past dashboards it didn't store). Version 7 gives the stored items `inDrawer: false`, as the server's migration does. A note, group or dashboard record holds the synced fields plus its sync bookkeeping:
- `dirty` (0 or 1, because IndexedDB can't index booleans) and `localVersion`, raised by every local edit;
- `serverRevision` and `base`, the last synced fields, which merges start from;
- `sent {localVersion, payload, unconfirmed}`: the pushed payload, and up to 5 earlier ones whose response never arrived;
- `pendingServer`: a server version that can't be merged without a conflict copy, waiting until the editor of that note closes;
- `syncError`: a rejected change, not pushed again until the next local edit.

Every local edit goes through the helpers in `db/database.ts` (wrapped by `stores/notes`): one read-write transaction that changes only the edited fields, raises `localVersion`, sets `dirty` and clears `syncError`. Never `put()` an object built from older component state, and never store Vue proxies (IndexedDB can't clone them: unwrap with `toRaw`). A record the server never had is deleted at once; other deletes are tombstones until the server confirms them, and confirmed tombstones are dropped. Components read `liveNotes`/`liveGroups`, kept current by Dexie's `liveQuery`.

### Sync engine

`stores/sync` owns the one `SyncEngine` (`sync/engine.ts`) and the `LiveUpdates` beside it. `App.vue` starts them when the session has a user and stops them when the session is cleared; the login page starts them before redirecting.
- **Runs** are single-flight in a tab and hold `navigator.locks` lock `notes-sync-<userId>` across tabs. They start at login or start-up, on the `online` event, on focus and when the page becomes visible, after the last local edit once the server's pause has passed (`sendAfterMilliseconds` of the last pull, 1.5 s by default), when the server announces a change, every 60 s while visible, and from the sync status button, "Sync now" or the Android app's `syncNow`.
- **A run** is up to 5 passes of:
  1. **Push** dirty groups, then dirty notes, then dirty dashboards, in batches of at most 200 changes and about 4 million JSON characters. `sent` is saved before sending. Records with `syncError` or `pendingServer` wait.
  2. **Apply the results** in one transaction (never awaiting the network inside one). The record takes the server entity as `base`. If it wasn't edited since it was sent, it takes the server's fields and is clean; otherwise the current record is merged against the sent payload and stays dirty. A Conflict whose server fields equal a sent payload is an echo of a lost response and counts as Applied. A record gets at most 3 merges a run.
  3. **Pull** since the cursor. A full pull drops clean records the server no longer has. Server versions are merged into a note that is open in the editor too (`hold`). Only one that would make a conflict copy goes to `pendingServer`, so the text isn't taken away from under someone who types it: the note then isn't pushed until the editor closes, or until a newer server version fits.
  4. **Repair key ties** (below), and push the repaired records in the same run.
  5. Save the cursor, and send the widget snapshot when running in the Android app.
- **History** is pulled after the passes, still inside the lock, at most 25 pages a run (`sync/history.ts`, `pullHistory`): first the new versions, then the older ones, from the newest towards the oldest. `historyOldest` in `meta` keeps how far that got, so an interrupted download continues in the next run, and the page already shows what is there. A full page clears the copy first, and every page deletes the versions below `floor`. A failed history pull only logs (a 401 still stops the engine), and the next run tries again.
- **Live updates** (`sync/liveUpdates.ts`, with the browser's `EventSource` in `services/syncEvents.ts`): while the page is visible and online it keeps the connection of `GET /api/Sync/Events`. Hidden tabs, minimised windows and the Android app in the background have none, and catch up when they are shown.
  - `announce(revision)` waits for a running sync, then runs one unless the cursor is at that revision, so a device's own changes cause no second run. A failed run that waits to be retried is retried at once, because the server is there.
  - `EventSource` never says why a connection failed. So `LiveUpdates` closes it at the first failure, or after 60 s without a message, and asks for one ordinary run (`poll`), which finds a lost session, an erase or an unreachable server the usual way. Then it connects again after 2 s, doubled up to 5 minutes. A connection that lasted a minute starts that over, and so does the page coming back into view or online. A run that finds the server again after failed ones connects at once.
  - Nothing depends on the connection: behind a proxy that blocks it, the page still syncs every 60 s.
- **The status icon** (`SyncStatus`) shows `shownStatus` rather than `status`: a run shows only when the user asked for it or when it takes longer than half a second. After edits it goes back to "synced" once a second passes without another one. Otherwise it would change with every pause in typing.
- **Errors:** network errors, 5xx and 429 set the status to offline or error and back off from 2 s to 5 minutes; they never log out. A 401 stops the engine (the interceptor already went to the login page) and keeps the local database. A Rejected change sets `syncError`, unless the record was edited after it was sent.
- **Group deletes:** deleting a group locally clears `groupId` in the notes' fields and their `base` without making them dirty. The deleted record keeps their ids (`removedNoteIds`) until the delete is synced, so the History page can undo it offline. When the server brings a deleted group back (edit beats delete), the next pull is a full one.
- **Notices** come with every pull (`onNotices` → `openNotices` in `stores/sync`), and `NoticeBanner` shows them one at a time above every page.
- **Logout** runs a last sync, offers "Log out anyway" when changes are still unsynced, then deletes the local database and the session store, and tells the Android app to forget its widget token.

### Merge rules

The merge functions (`sync/merge.ts`, `textMerge.ts`, `checklistMerge.ts`) are pure and table-tested.
- **Shortcuts:** if local equals server, keep it; if local equals base, take the server; if the server equals base, keep local. A tombstone base counts as no base.
- **Deleted on both sides:** the delete is done: take the server tombstone and clear `dirty`, without another push. This also covers the Conflict a delete of a tombstone gets with an outdated base.
- **Fields** (title, entry text, group, sort key, pin, checked, collapsed; a group's name, key and `hiddenFromHome`): the local value wins if it changed since base, otherwise the server's.
- **Plain text** merges by line with `node-diff3` (false conflicts excluded). Edits of adjacent lines conflict, as in GNU diff3; edits separated by an unchanged line merge.
- **Type:** when both sides changed the content and the types differ, it is a conflict.
- **Checklists** are flattened to `id → {parent, order, text, checked, collapsed}` and merged entry by entry. Additions from both sides stay; edit beats delete, and an orphan joins its nearest surviving ancestor (or the root). The order starts from the server's and re-inserts locally moved or added entries after their local previous sibling. A move that would make a cycle falls back to the server's parent, entries deeper than 8 levels move up beside their depth-8 ancestor, and more than 2000 entries is a conflict.
- **Dashboards:** name, key, Columns and Rows merge as fields. Each side's items are first scaled to the merged size (a drawer item keeps its place), then merged by page and note: an item takes the local side if it changed since base, otherwise the server's; additions from both sides stay, and a removal applies unless the other side changed the item. Overlaps are left to the grid, which moves the later card down, so a dashboard never makes a conflict copy.
- **Conflict copy:** when a merge can't be done, the local version becomes a new note (a new id, no base) titled "<title> (conflict copy)" or "(ütköző másolat)" in Hungarian, placed right after the original in its section, and the original takes the server's version, in one transaction.

### Order and keys

`sync/keys.ts`:
- Keys are compared ordinally, then by id. `keyBetween(prev, next)` never throws: it skips invalid or equal neighbours.
- A dropped note goes right after its new previous neighbour in the **global** order (`keyForDrop`), so a move on a group page lands between the notes shown around it without tying with a note outside the group. Pinned and other notes are ordered apart (two grids, so a drag stays in its section); pinning keeps the key.
- A new note goes before the first unpinned note; a new group after the last group.
- `repairTies()` runs after every pull: within a run of equal keys it keeps the smallest id and re-keys the rest, so every device computes the same keys. Notes are repaired per section.

### Notes UI

- `NotesView` (the toolbar, two `NotesGrid`s for pinned and other notes, `NoteEditorDialog`) serves the home page (`notesStore.homeNotes`: notes outside groups hidden from it) and the group pages. `NotesGrid` keeps a local copy of its list for the drag library and computes a dropped note's key with `keyForDrop`. `liveGroups` follow the groups' keys, which `SettingsGroups` sets by drag; it also hides groups from the home page.
- **Cards** are a row-major CSS grid, or one full-width column in the continuous view. In the card view every card has the same size, set per device in Settings (`cardWidth`, `cardHeight` in the app store; limits and defaults, 260 × 360 px, in `utils/cardSize.ts`): the grid sets them as `--card-width` and `--card-height`, the columns are `minmax(min(var(--card-width), 100%), 1fr)` (at least that wide, widened to fill the row, never wider than the page), and each card is exactly `--card-height` high, its content scrolling; on touch screens the scrollbar is always shown. A click on a card opens the editor unless "Open notes only with Editor button" is on (then only the Edit button, shown only in that case, does); until saved, the setting starts on below 600 px. Clicks on controls, on an entry's text or that end a text selection don't open it.
- **Checklist preview** on the cards: ticking (with the same cascade as the editor) and collapsing work there, written with `updateNote(id, note => …)` from the stored record; clicking an entry's text ticks it unless text is selected. It renders 100 rows at a time (an IntersectionObserver adds more), and rows have `content-visibility: auto`, so 2000-entry cards stay cheap.
- **Dragging notes** uses `vue-draggable-plus` (Sortable) with a handle. Esc or a release outside the grid cancels: Sortable reports both `drop` and `dragend` the same way, with the event in `originalEvent`, and a `dragend` there means the browser cancelled.
- **Pull to sync** (`VPullToRefresh`, touch screens only): it finds its scroll parent once and only pulls while that is at the top, so it wraps the whole scroll area; it is off during a note drag and when a touch starts in a card scrolled down.
- **Filter** (`utils/noteSearch.ts`): applied 150 ms after typing, on this device only, and emptied by a change of group. A note matches when it contains every word in its title or shown content (text without tags and separators, every checklist entry). Both sides are folded (lower case, accents dropped). A word matches anywhere as typed, or from the start of a word with typing errors (an optimal string alignment distance: none up to 4 characters, 1 from 5, 2 from 9). The folded text is cached per record. `NotesGrid` provides the terms (`composables/useHighlight.ts`), and `HighlightedText`, `FormattedText`, `CodeBlock` and the preview's plain entries mark the matches from `findMatches` (`.search-match`).
- **The editor's toolbar** holds the title, the group (with "New group…"), the type, Pin, Delete and Close; the format bar is under it.
- **The editor** follows the `note` query (`composables/useNoteDialog.ts`: `open`, `openNew`, `close`; use it rather than pushing the query by hand). Opening pushes a history entry, so Back closes it; a page opened with `?note=` replaces itself without the query and pushes it again. The dialog has `close-on-back="false"`, because Vuetify's default cancels the Back navigation to close itself. A new note (`?note=new`) is a draft until its first non-empty input, then replaces the query with its id. Every input saves at once (field-level writes); a new note left empty is discarded (the stored note decides, because another device may have filled it in), an existing one is kept.
- **Changes from elsewhere** show in the open editor, whether they come from the sync, another tab or the preview's ticks. The stored note may be ahead of what the editor shows, so there are two sides to it:
  - **Saving:** an edit is made again in the stored note instead of replacing its text. `rebaseEdit` (`utils/textRebase.ts`) compares the shown and the stored text by line, then by word, puts the typed characters where they belong and deletes only what both have; a checklist goes through `mergeChecklist`, with the shown list as the base. So a key never takes back what isn't shown yet. If another device has just converted the note, the one who goes on typing keeps their type.
  - **Showing** (`show`): the stored fields replace the shown ones once nothing was typed for a second, or for 3 seconds while a word is being composed (phone keyboards keep the last word open), and not while an entry is dragged or the link or slider dialog is open, which work on places in the text. In preview they show at once. `holdCaret` (`utils/caret.ts`) then puts back the focus, the selection (`rebaseSelection`) and the caret's height on the screen, and `reuseItems` keeps the objects of unchanged entries, so a long list draws only the changed ones.
  - The browser drops a text field's undo steps when its text is replaced, so Ctrl+Z doesn't go back past such a change.
  - A note deleted elsewhere closes its editor with a message, unless it has unsent edits (edit beats delete).
- **Editor focus:** new notes start in the title. Tab in the title goes to the body or the first checklist entry, Shift+Tab to Close; Shift+Tab in the body or on a root entry goes back to the title. A handled Tab also stops propagation, because Vuetify's focus trap ignores `defaultPrevented`.
- **Converting** between the types: checklist → text writes `[ ] ` or `[x] ` before every entry, two spaces of indent per level, and a multi-line entry's further lines 4 spaces past its marker. Text → checklist reads that back: a line indented at least 4 spaces past the previous entry's own line continues it, any other line is an entry at `min(spaces / 2, previous depth + 1, 7)`. Code stays in one entry as typed, formats running across entries are closed and reopened in each, and a conversion that would break the limits is refused.
- **Dashboard view** (`DashboardGrid`, grid-layout-plus 1.1 on interact.js): used instead of the two `NotesGrid`s when the view is Dashboard, the screen is at least 600 px wide and nothing is filtered; otherwise the card view shows. It has the dashboard's Columns across the width, and its row height is the visible scroll area's height ÷ Rows (at least 80 px), so Columns × Rows cells fill one screen. Pinned notes have no section of their own there.
  - **Placement** (`utils/dashboardLayout.ts`, pure and tested): `pageLayout` clamps the stored items of the page and pushes overlaps on the grid down. The drawer has the notes without an item first, in the usual order (so new notes wait there), then its items by place, ties in the usual order; that isn't saved until the next change. The grid doesn't compact (`vertical-compact` off): cards keep the gaps left around them, and only a card that would overlap another is moved down.
  - **The drawer** (`DashboardDrawer`, teleported by `DashboardGrid` into a column that `NotesView` keeps beside its scroll area): a 44 px strip with its `<` button and the count, or a 280 px column of compact `NoteCard`s (`compact`, 160 px high), open or closed per device (`dashboardDrawerOpen` in the app store). The cards' `actions` slot holds "Put in the drawer" (first place) on the grid and "Place on the dashboard" (`firstFit`: the first place its last size fits) in the drawer.
  - **Into the drawer:** a grid card's own move (the library's) is followed from the handle's `pointerdown` on the window; while the card moves (`.vgl-item--dragging`) over the drawer, `targetAt` gives the place and the grid hides its placeholder. On the release over it, the card goes there and the other cards go back to where they were before the move, after the library's own end of the move (a `setTimeout`, since that reports the layout on the same release).
  - **Out of the drawer:** its own pointer drag, which the library has no way for: after 4 px with a mouse, after a 200 ms hold with a finger (the handle has `touch-action: none`). Over the grid the note joins the layout in the cell under the pointer (`placeTile` moves what it overlaps down, from the layout before the drag every time) and shows there at 60 %; elsewhere a copy follows the pointer. The grid and the drawer scroll near their edges; Esc or a release elsewhere puts everything back.
  - **Moving and resizing:** by `.note-card__handle` (`drag-allow-from`; on touch screens after a 200 ms hold, interact.js `hold`) and from the bottom-right corner. Nothing is written during a move; at its end `replacePage` stores the page's whole layout, the drawer numbered in its order, in one `updateDashboard`, as every change of the drawer does. Changes that arrive during a move or a drawer drag wait for its end, and pull to sync is off meanwhile.
  - **A new size** (`DashboardDialog`) scales the stored items with it (`scaleItems`: X and Width by the new Columns ÷ old, Y and Height by the new Rows ÷ old, at least one cell) in the same change.
  - The library ships its styles only as SCSS source, so `DashboardGrid` holds the rules it needs. The History page keeps the card grid.

### History page

`pages/history.vue` reads the local copy, so it works offline. It is the only way into the history: the note editor has no History button.
- **Loading:** only the list of versions is read at first; the changes of a version are read when it is selected (`useLiveQueryFor`), so a long history opens fast.
- **Dots** (`HistoryTimeline`): one per version that isn't hidden, plus a hollow "Not synced yet" dot at the end while there are unsynced changes. They are grouped into day segments that end at the right edge, coloured by device label (the device name, else `describeUserAgent`, as in the Sessions list; a fixed list of colours, in order of first appearance), and form a radio group (arrow keys, Home, End). The newest 300 are drawn, and 300 more whenever it is scrolled to the left end. It starts at the newest dot and follows new ones until another dot is picked; a line under it names the selected dot's device, time and number of notes and groups (rather than a tooltip on every dot, which would mean hundreds of overlays and a long press on phones).
- **Changes** (`utils/historyState.ts`): `versionChanges` turns a version's rows into note and group changes, fills in the bodies that are stored once, and skips `Unchanged`. `unsyncedChanges` makes the same from the dirty records against their `base`. A note that only left with its deleted group, or came back with a restored one, is listed on the group's card instead of having its own.
- **Cards:** `HistoryChangeCard` (notes) and `HistoryGroupCard` share the shell `HistoryCard`, and use the notes' grid, the device's view mode and its card width. The card height is only their maximum, because many changes (most of a group's) are short. Created, Deleted (all red, on a red-tinted card) and Restored ones have a chip; an edit shows in its diff, a pin as a chip, a move as "Work → Home". A restored note is shown plainly, because it has nothing to compare with.
- **Diffs** (`utils/noteDiff.ts`): text by line with `diffComm`, a line replaced by one sharing a word shown changed in place with its words marked (words, spaces and punctuation compared apart); checklists by entry id in the newer order, removed entries where they were, with text, tick and move marks (a move: another parent, or outside the longest common order); collapsing isn't a change; a type change is the old content removed and the new added. `HistoryDiff` draws raw text (tags as typed, never `v-html`) and folds runs of unchanged rows, which a click opens.
- **Restoring** (`HistoryRestoreDialog`, `utils/historyRestore.ts`): a plan (`RestorePlan`) has the state now, the target state and the parts that differ: title, body, pin and group of a note, name and home page setting of a group. Each part is a checkbox, ticked at first, and the preview follows them. A part that can't be taken is shown unticked with the reason: a later edit changed it too, or the group is gone.
  - **Undo this change** (`planNoteUndo`, `planGroupUndo`; Edited cards of live notes and groups only, since undoing a creation would be a delete, which the notes view does): the target is the state before the change, a part blocked when it was changed again since. The body is merged instead (`undoBody`): `mergeNote` with base = the note after the change, local = the note now, server = the note before it. It is blocked when later edits changed the same or adjacent lines, an entry that the change added, removed, edited or ticked (the checklist merge would keep those silently), or the type. When every part is blocked, the dialog offers **Restore this version** instead.
  - **Restore this version** (`planNoteRestore`, `planGroupRestore`) takes the state after the change, the body as a whole.
  - **What was deleted:** any card of a note or group that isn't live brings it back, with its title and body (or name) always, so only the other parts have checkboxes. `restoreNote` and `restoreGroup` (`db/database.ts`) undo an unconfirmed local delete in place, or add the record with its own id, its sort key and a tombstone `base` at the delete's revision, so the push is an update of the tombstone, which the server records as Restored. A restored group takes back the notes that its delete left without a group and that are still live and without one. Something the server has removed meanwhile (the device was offline) is created again; one another device restored first conflicts and merges as usual.
  - The result is an ordinary local edit, so it syncs and becomes a version of its own. The order stays.

### Settings page

- `pages/settings/[[section]].vue` is the whole page: the sections are in `utils/settingsSections.ts`, whose ids are also their addresses (`/settings/account`), and `SettingsSection` draws the cards (`Settings*`) of one. From 960 px the list stands beside the open section, and `/settings` shows the first one. Below that `/settings` is the list, and a section has a button back to it, which goes back in the history when the list was the previous page. An unknown section goes to `/settings`.
- Dashboards (`SettingsDashboards`, right after Groups) works like Groups without the eye button: drag to reorder by key, `DashboardDialog` for the name and the size, and delete. This device shows the dashboard picker while the view is Dashboard, with a cog button inside it (its `append-inner` slot, stopping its clicks so the list doesn't open) that leads there; choosing that view with no dashboard creates one.
- Connected apps is listed only when the server has the feature. The page asks on every visit and keeps the answer (`connectionsEnabled` in the app store), so the list doesn't change while it is being used, nor offline.
- Texts wrap instead of being cut: `styles/site.css` does it for the titles and subtitles of all cards, and the page's own styles for the rows of its lists, which Vuetify otherwise clamps.
- `SettingsRow` is a setting with its value and its buttons (the Account card). Changing the user name and the password are dialogs (`ChangeUserNameDialog`, `ChangePasswordDialog`). A password change, and turning two-factor authentication on when it logs out the other devices, load the sessions below again.

### Connected apps

- `pages/connect.vue` is the consent page. It takes the request from its address unchanged and shows the app's name and host, the connection's name and the permissions. Its error views come from a fixed list, never from the address, which anyone can write. A cancelled password prompt leaves Deny and Retry.
- `ConnectionPermissions` is the permission form of both the consent page and `ConnectionDialog` (which edits a connection or creates a token); its rules are in `utils/connectionPermissions.ts`. The levels are sets of actions: the server knows only the actions. Changing a switch makes the level Custom and turns no other switch on, and picking Custom keeps the switches and adds the two history ones.
- Settings lists Connected apps only where the server has the feature (see [Settings page](#settings-page)). Opened by its address elsewhere, `SettingsConnections` says that the feature is off, and offline that it couldn't be loaded. The token of `AccessTokenDialog` is dropped when the dialog closes.

### Checklist editor

- `utils/checklistTree.ts` holds every tree operation (split, merge, indent, outdent, move, remove, tick). They never change their input: each returns a new tree sharing the untouched subtrees, or undefined when it refuses.
- `ChecklistEditor` hands each change to `NoteEditorDialog` as a new tree (`update:items` → `setFields`). Rows (`ChecklistRow`) are flattened, skipping collapsed descendants, with a plain auto-sized `<textarea>` (a `v-textarea` per row made 2000 entries open ten times slower). `ChecklistCheckbox` and `ChecklistChevron` are shared by the editor rows and the card preview and own their labels; the parent sizes them. `utils/caret.ts` tells whether the caret is on a textarea's first or last visual line.
- **Keys:** Enter splits the entry at the caret (Ctrl, Alt or Shift+Enter adds a line break); Backspace at the start merges it into the row above; ArrowUp and ArrowDown move between rows from the first or last visual line; Tab and Shift+Tab indent and outdent. Android keyboards send key code 229, so `beforeinput` (`insertParagraph`, `insertLineBreak`, `deleteContentBackward`) is handled too.
- **Ticking** sets an entry and all its descendants; nothing propagates upwards. **Collapsing** is part of the note and syncs.
- **Dragging** (`composables/useTreeDrag.ts`, pointer events) starts after 4 px, takes the row from the pointer's height and the depth from its horizontal offset (24 px a level), and shows where the entry will land. Esc cancels without closing the dialog.
- **Moving on phones:** below 600 px the rows have no handle (it took width, and sat where Android's back gesture starts). There the editor's preview moves the entries instead (`ChecklistPreview`'s `movable`, set by `NoteEditorDialog`; the preview button gets a move icon, and the help starts with a note about it): any part of a row drags it, except a slider's track and field. `startOnHold` waits for a 200 ms hold, so swipes still scroll; `onTouchMove` then keeps the page still, and must be bound before the touch starts. The rows can't be selected and have no context menu, because a long press would cancel the drag, and the click after a drag is swallowed so it doesn't tick the entry. A movable preview renders every row, since a drag can go to any of them.

### PWA

- `vite-plugin-pwa` generates the service worker (`registerType: "prompt"`, off in development). It precaches the shell, every chunk, the fonts and icons, and falls back to `index.html` for navigations outside `/api`, `/mcp`, `/.well-known`, `/scalar` and `/openapi`. `/api` is never cached: the local database holds the data.
- `services/pwa.ts` owns the worker: `startServiceWorker()` (from `main.ts`) registers it and checks for updates when the page becomes visible and every hour; `needRefresh` and `applyUpdate()` drive `ReloadPrompt` ("New version, reload"; reloading is safe because edits are already stored).
- On a 426, `updateOutdatedClient()` updates the worker and applies the new one without the prompt; without a worker it reloads at most once a minute, and otherwise shows `errors.ClientOutdated` once.
- `services/storage.ts`: after login the page asks for persistent storage (`navigator.storage.persist()`), and the Settings Sync card shows the state, the space used and an "Ask to keep" button (hidden in the Android app, whose WebView always answers no).
- The icons in `public/` were rendered once from `favicon.svg`; nothing generates them during the build.

## Text formatting

Formats are tags in the text of a note or entry (the syntax is in [README.md](README.md#text-formatting)). Nothing on the server, in sync or in the merge code knows about them.

- **Two parsers** do the same thing: `Notes.Client/src/utils/textFormat.ts` and `Notes.Droid/Formatting/TextFormat.cs`. Both are held to `textFormat.cases.json`, and in both the names and values of tags match only ASCII letters and digits: the C# regexes spell out `[A-Za-z]` and `[0-9]`, never `IgnoreCase` or `\d`, whose Unicode rules differ from JavaScript's; the TypeScript ones have no `u` flag, so their `i`, `\d` and `\w` (which ESLint prefers) stay ASCII. They:
  1. find the tags with one regex;
  2. pair them with a stack per command (a closing tag closes the latest open tag of its command; unpaired tags stay text). An opening code tag pairs with the next closing code tag instead, and everything between is text; the pair is a block when both tags are alone on their lines. A slider or calculation tag is a **value pair**: it takes the next tag of its command as its closing tag when that is a closing tag on the same line, and the tags between are text; without one it stands alone (an empty closing range at its end);
  3. find separator lines (three or more hyphens and nothing else) by splitting at `\n`, leaving out those inside code;
  4. sweep the text into flat runs with their active styles, merging neighbours with the same style. Separators and code blocks are runs of their own that never merge, and so are value pairs: a slider run holds its definition and its label as `text` (no style), a calculation run its formula, its fallback (the text between its tags, when it has a closing tag) and the styles around it.
- **Links:** `utils/linkHost.ts` and its port `Notes.Droid/Formatting/LinkHost.cs` say what is an address and which site a text names, held to the `linkTexts` and `fileTypes` of `textFormat.cases.json`. White space and the letters outside ASCII are spelled out there too.
  - A `link` pair is a style like a colour, whose runs get the address (`link`). Its tags stay text when it shows nothing or holds a value pair, a code block or another link (`dropInvalidLinks`): a calculation's result could otherwise complete the name of a site unchecked. Plain addresses are found in the text between the tags, outside code and link pairs. Runs of two links never join.
  - An address must be `http` or `https` with a plain host. A user name, `%` or `\` in it, or white space and invisible characters anywhere, make it no link, because programs read those differently.
  - **The site check** (`hideMismatches`) looks at the whole text as shown, so neither formats, invisible characters nor text beside the link can hide an address or a part of one. A link that touches a named site which doesn't fit its host (`fitsHost`: the same or a parent, without `www.`, port and case) becomes one run without its text (`mismatch`), so no caller can show it by mistake. `name.ending` counts as a site unless the ending is a common file type that isn't a top-level domain; when in doubt it is one.
  - **Clicks:** `NoteLink` is an `<a>` with `target="_blank"` and `rel="noopener noreferrer"`, around all the runs of a link. In the Android app it sends `openLink` instead. Its `Tooltip` is `inline`: on touch screens a hold shows the address and swallows the click after it, a scroll that starts on the link cancels it, and a mouse keeps the browser's menu.
  - **Editing:** `findLink`, `insertLink` and `removeLink` (`utils/formatEdit.ts`) work on the link at the caret, plain addresses included. `LinkDialog` builds the tag, and the parser decides whether it is a link.
- **Calculations:** `utils/calc.ts` and its port `Notes.Droid/Formatting/Calc.cs`, held to the `calculations` of `textFormat.cases.json`. A recursive-descent parser over numbers with a decimal point, the variables, `+ - * / ^` (right-associative, above unary minus), parentheses and `abs`, `ceil`, `floor`, `max`, `min`, `round(x[, digits])`. Anything else fails (undefined, null in C#): an unknown name, a division by zero, a non-finite step, a result of 10¹⁵ or more, nesting deeper than 100. Numbers are cleaned to 12 significant digits before rounding, `floor` and `ceil`, so `4.35 * 100` floors to 435 and 1.005 rounds to 1.01; halves round away from zero. `formatNumber` shows at most 2 decimals, without trailing zeros, with the given decimal separator (Vuetify's `useLocale().decimalSeparator` on the web).
- **Sliders** (`utils/slider.ts`): `findSliders` collects a note's slider definitions by lower-case name (the first one wins); `stepSlider` moves to the next step mark (the marks are `min + n × step`, and `max`), so a typed value between marks snaps on the next step; `sliderValues` gives each variable its stored value clamped to the range, or the default. `NoteCard` and `NoteEditorDialog` call `provideSliders(noteId, texts)` with every text of the note (`contentTexts`, collapsed entries included), and each `FormattedText` reads that scope with `useSliders`, so a slider in one entry drives the calculations in the others; outside a note (`FormatHelpDialog`'s example, `SliderDialog`'s preview) a scope of its own lives only as long as the component. A `FormattedText` without a scope around it provides its own, so a calculation in a slider's label sees the text's sliders. A value equal to the default isn't stored, so a changed default applies.
- **Slider values** are device-only: the `sliders` store (`stores/sliders.ts`) reads the `sliders` table of the user's database when the sync engine starts (dropping the values of notes that are gone), writes each change through, and is emptied when the engine stops. The logout deletes them with the database.
- **Display:** `FormattedText` draws the runs as spans (`v-text`, never `v-html`); `ChecklistPreview` uses it only for entries that need it. A separator is a full-width `inline-block` with a top border, so it keeps its line, and a separator entry is drawn without its checkbox; `CodeBlock` draws a block with its Copy button (VueUse `useClipboard` with its `execCommand` fallback, since plain http on a LAN address has no Clipboard API). `.format-separator` and `.format-code` (`styles/site.css`) hold their colours. Use `hasFormatting` (tags or `---`) to decide whether text needs `FormattedText`. `NoteSlider` draws a slider run as a full-width `inline-block`: its label, parsed again by a `FormattedText` of its own (formats, calculations and the filter's matches; the parser keeps it as typed, so both parsers agree and the widgets drop it whole), then −, Vuetify's `VSlider`, +, a `VNumberInput` and a reset button. The search reads the label without its tags (`noteSearch.shownText`). It stops clicks on itself, and the click that ends a drag released outside it, so a card doesn't open and an entry isn't ticked. `CalcValue` draws a calculation run (a component of its own, so only calculations get a vue-i18n composer for the error text). `ChecklistPreview` draws an entry that is only a slider (`isSliderOnly`) without its checkbox.
- **Editing:** `NoteFormatBar` acts on the body textarea that last had the focus, through `toggleFormat` and `applyEdit` (`utils/formatEdit.ts`). `toggleFormat` wraps or unwraps the selection (code becomes a block when whole lines are selected) and returns undefined where a button does nothing, such as a format inside code or inside a slider's or calculation's tags. Converting a checklist to text closes and reopens formats per entry but leaves value pairs alone, since they never span lines. `applyEdit` uses `execCommand("insertText")`, so Ctrl+Z undoes it. The buttons use `mousedown.prevent`, which keeps the phone keyboard open. The Slider button opens `SliderDialog` (only where `insertLine` would put a slider: not inside code, a slider or a calculation), which builds the tag with `sliderTag`, suggests a free name (`freeSliderName`) and checks the result with `isSliderOnly`; `insertLine` then puts it on a line of its own in place of the selection when the selection became its label, otherwise after the selection.
- `FormatHelpDialog` builds its examples in the script, because vue-i18n would read the braces in a message as placeholders.

## Android app

`Notes.Droid` is a plain platform `Activity` app (no AppCompat; `Xamarin.AndroidX.WebKit` is the only package), minimum API 35, application id `link.pegoth.notes` (permanent). Release builds are trimmed, so JSON goes through the source-generated `NotesJsonContext`. Every activity, provider, receiver and job has an explicit Java name under `link.pegoth.notes.*`, because placed widgets and scheduled jobs store class names: never rename one. Native strings live in `Resources/values/strings.xml` and `values-hu/strings.xml`.

### Shell

- `MainActivity` (single task) hosts the WebView. The app is edge-to-edge: the root is padded by the system bar, cutout and keyboard insets, and a strip under the status bar takes the app bar's colour. Theme and language follow what the web app reports (`UiModeManager`, `LocaleManager`), so the native screens match it.
- Pages of the server's origin stay in the WebView; others open in the browser, and so do all links of notes (`openLink`; an app before 1.6.0 keeps those to its server in the WebView). `LinkOpener` checks the address again. A main-frame load error or a 5xx shows a native error view with Retry and Settings (with the service worker installed, an unreachable server just loads the cached app).
- **Back** uses `OnBackInvokedDispatcher`: the callback is registered while the WebView can go back (updated in `DoUpdateVisitedHistory`) or while the web app reports an open note dialog. Chromium ignores history entries a script pushed without a user gesture (a note a widget opened), so in that case the app sends `back` and the web app closes the dialog itself.
- **Settings:** `AppSettings` (private SharedPreferences) keeps the server URL (defaulting to the build's `NotesServerUrl` assembly metadata: the Vite dev server in Debug, none in Release unless the build sets one), the theme, the language, the widget refresh interval, the device token with its session id, and each Group or Note widget's target. `SettingsActivity` accepts http(s) URLs without a path (plain http only for `localhost` and `127.0.0.1`), checks `GET /api/Info` before saving, and a new server forgets the widget token and cache. Without a server `MainActivity` opens the settings and shows a "Choose a server" view behind them, whose Settings button opens them again.
- **Passkeys:** `ConfigureWebView` lets the page use them (`WebSettingsCompat.SetWebAuthenticationSupport` with `WebAuthenticationSupportForApp`), when the installed WebView can, and the hello says so. Android then shows its own prompt with the phone's password managers, and allows it only for a server whose `/.well-known/assetlinks.json` names the app and its certificate, which Google's servers read. So they never work with `localhost` or a server that is only reachable at home. The app declares no server for this, because it learns the address at run time.
- **Local network:** Android 17 blocks apps targeting API 37 from the local network until they hold `ACCESS_LOCAL_NETWORK`, and a blocked connection times out. `LocalNetwork` asks for it only when the server's host resolves to a private, link-local or unique local address, or is a `.local` name; `MainActivity` asks before loading such a server (a refusal shows the error view with the permission text), `SettingsActivity` before its check. The permission must not be declared or requested by an app that targets an API below 37.
- Cookies are flushed in `OnPause` and after a login. `OnResume` sends `syncNow`, and starts the update check.

### Bridge

`Bridge/NativeBridge` is a `WebMessageListener` registered as `window.NotesNative` for the server's origin only (`Bridge/BridgeMessages.cs`; the web side is `services/native.ts`). Messages are JSON with a `type`, handled one at a time off the UI thread.
- **Web → app:** `hello`, `snapshot {data, pending}`, `setDeviceToken {sessionId, token}`, `clearDeviceToken`, `eraseDevice`, `theme {dark}`, `locale {locale}`, `setWidgetRefresh {minutes}`, `loggedIn`, `openNativeSettings`, `noteDialog {open}`, `openLink {address}`.
- **App → web:** `hello {appVersion, deviceName, hasDeviceToken, widgetRefreshMinutes, opensLinks, erasesDevice, supportsPasskeys}`, `openNote {id}`, `openGroup {id}`, `deviceTokenInvalid`, `syncNow`, `back`.
- `services/native.ts` has `isNativeApp`, `nativeInfo`, `startNative()` (from `main.ts`), `getNativeInfo()`, `notifyLoggedIn`, `clearNativeDeviceToken`, `setWidgetRefresh` and `openNativeSettings`. Settings shows the "Android app" card (`SettingsAndroid.vue`, in This device) only inside the app.
- Inside the app the login page waits up to 1 s for the hello and sends `kind: "App"` and the device name. The web app mints the widget token (`ensureDeviceToken`) after the hello, after every login, on `syncNow` and on `deviceTokenInvalid`, while online and signed in. It sends the snapshot (the widget data built from the local database, plus whether anything is unsynced) 1 s after the data changes, only when it differs.
- Widget taps carry a `noteId` or `groupId`: on a cold start they become the page's address, otherwise `openNote`/`openGroup` over the bridge. The editor syncs once before saying a note doesn't exist, because a widget may name a note this device hasn't pulled yet.

### Widgets

- `AllNotesWidget`, `GroupWidget` and `SingleNoteWidget` share `NotesWidgetProviderBase`, which renders from the cache through `WidgetRenderer` and never touches the network. Group and Single have configure activities (`WidgetConfigureActivityBase`) that list groups or notes from the cache, and can be reconfigured.
- The lists use `SetRemoteAdapter` with `RemoteCollectionItems`, so they scroll. All and Group show note cards (a title and up to 15 lines or 600 characters, at most 100 notes); Single shows one row per line or entry (at most 500), with a "More in the app…" row; an update stays under 100 000 characters, below the binder limit.
- They keep the data's order (pinned first, groups in their order). The All widget leaves out hidden groups' notes, and pinned cards show a pin.
- Checklists draw ☐/☑ boxes, struck-through ticked entries, and collapsed entries as "▸ text (N)" with their children hidden. An entry's wrapped lines start under its text (`LeadingMarginSpan.Standard(first, rest)`, with the box measured at the widgets' text size in a fixed typeface).
- Formats map to platform spans in `AppendRuns` (`StyleSpan`, `UnderlineSpan`, `ForegroundColorSpan` with the theme's shade, `RelativeSizeSpan`, super- and subscript). Separators are drawn with paragraph spans (`AppendSeparator`: `LineHeightSpan.Standard`, `LineBackgroundSpan.Standard`) in a card and as a row of their own (`widget_separator`) in the Single widget. Code is monospace and tinted (`Palette.Code`): a block is a full-width band in a card's text, tinted behind its characters in an entry, and a tinted row in the Single widget. The caps count shown characters, so a cut never splits a tag, and `GetHeadline` strips the tags.
- Sliders and calculations: a widget has no slider and can't know a device's values, so `TextFormat.Resolve` leaves the sliders out (with the line break of a slider alone on its line) and replaces each calculation with its result for the sliders' defaults of the whole note (`GetSliderDefaults`), its fallback, or `widget_calc_error`, with the language's `widget_decimal_separator` (`WidgetRenderer.CalcText`). Entries that are only a slider are skipped, and `GetHeadline` uses the resolved text.
- Links: `TextFormat.AddHosts` puts the site after each link that doesn't show it, since a widget has no tooltip. A widget can't make a part of a text tappable (spans with clicks don't work in `RemoteViews`), so `AddPieces` cuts the finished text at its lines: a line with a link is a view that opens it, a line with several has a row for each under it, and the other lines stay together.
  - A list has one click target for all its rows, so it is `WidgetClickActivity`, which shows nothing and starts the browser or `MainActivity`. A click must be set on a view inside an added layout: on its root it does nothing.
  - A link whose text or site was cut by a card's limit can't be tapped, and neither can those past `MaxLinkViews` (200 views in a widget), which keeps the update below the binder limit.
- States: signed out ("Open app to sign in"), loading, empty, a deleted target (tap to reconfigure), and the content. Rows open their note; the header opens the list, group or note.
- `RemoteViews` layouts refuse a plain `View`, so dividers are empty `FrameLayout`s.

### Background refresh

- **Cache:** `files/widget-cache.json` holds `{source: App or Server, pending, revision, data}`, written to a temporary file and moved into place under one process-wide lock. A snapshot from the web app writes it (`source: App`) and redraws every widget at once.
- **Job:** `WidgetRefreshJob` (a platform `JobService`) calls `GET /api/Widget` with the device token and the ETag. A 304 changes nothing; a 200 replaces the cache unless it holds an unsynced app snapshot; a 401 forgets the token (when it is still the stored one), shows the signed-out state and sends `deviceTokenInvalid`; a 401 `DeviceErased` starts `DeviceEraser`. It asks to be rescheduled only after network errors and 5xx.
- **Erasing** (`Work/DeviceEraser`, from the job or the page's `eraseDevice`): forgets the token and the cache, draws the widgets signed out, confirms to the server (3 tries), then calls `ActivityManager.ClearApplicationUserData()`, which deletes everything of the app, the WebView's data and the server address included, and ends the process. It clears also when the server couldn't be told; the user then has to stop waiting for the device by hand.
- **Scheduling:** `WidgetScheduler` keeps the persisted periodic job 1 (network required) while any widget exists and the refresh isn't off (15 minutes to 6 hours, 30 by default), and doesn't reschedule an identical pending job, which would restart its period. The refresh button runs the one-shot job 2. A package with a placed widget stays in the active standby bucket, so the job isn't throttled.
- An update or a force-stop cancels the app's jobs: `PackageReplacedReceiver` reschedules and redraws after an update, and the `APPWIDGET_UPDATE` the system sends after a force-stop does the same.

### Self-update

The app is sideloaded from GitHub Releases and updates itself from them (`Update/`).
- `UpdateFlow` (owned by `MainActivity`) checks when the app comes to the foreground, at most every 6 hours, if the setting is on. A failed check isn't recorded, so the next start tries again. Settings has the switch and "Check now".
- `UpdateChecker` lists the repository's releases through the GitHub API with the token built into the APK (`UpdaterToken`; without one there is no updater). `UpdateSelection.Pick` (pure, tested in `Notes.API.Tests`) takes the highest `android-v` release that isn't a draft or prerelease, has 2–4 version numbers and a `notes-<version>.apk` asset, and is newer than the installed version (compared as numbers).
- "Check now" in Settings hands a found update to `MainActivity` (`UpdateChecker.Offer`), so one place owns the install. The prompt names the new and the installed version and the size; Later only dismisses it.
- On Update it first makes sure Notes may install apps ("Install unknown apps"), then `UpdateInstaller` streams the APK into a `PackageInstaller` session, following GitHub's redirect without the token (the storage host refuses a second credential). `InstallResultReceiver` starts the system's confirmation when it is needed and reports failures. Once Notes is its own installer of record and holds `UPDATE_PACKAGES_WITHOUT_USER_ACTION`, updates install without the confirmation.
- Android installs only an APK signed with the same key and a version code that isn't lower, so a wrong file can't replace the app.
- The trimmed Release build shows .NET's exception messages as resource keys (`net_http_request_timedout`), so never show the `Message` of an `HttpClient` failure without mapping it: the checker reports `HTTP <code>` and `timeout`.
