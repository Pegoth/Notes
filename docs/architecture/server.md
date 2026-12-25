# Server

## Projects

- `Notes.API`: controllers, authentication, services, the tools for AI apps (`Mcp/`) and the startup pipeline.
  - `Controllers/` (controllers that need a user derive from `Base/ControllerWithUserBase`), `Authentication/`, `Services/`, `Interfaces/`, `Utils/`, `Diagnostics/Telemetry.cs` (the `Notes.API` ActivitySource).
  - `Models/Configs`, `Models/Requests/<Area>`, `Models/Responses/<Area>`: options and DTOs.
- `Notes.Persistence`: `NotesDbContext`, the `*Dbo` models in `Models/`, `Configurations/*Configuration.cs`, `Converters/`, `Constants/StateKeys.cs` and `Migrations/`.

## Startup and pipeline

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

At startup it validates the options, prepares the database file (`DatabaseEncryption.Prepare`), backs it up and runs the migrations (`DatabaseMigration`, see [Migrations and backups](#migrations-and-backups)), gives keys to groups that have none (`GroupKeyBackfill`, for databases older than group ordering), converts the history of 1.10 and older (`HistoryConversion`, see [History](history.md)) and seeds the admin from `DEFAULT_USER`/`DEFAULT_PASS` when there are no users. Last, it turns off the two-factor authentication of the user named in `RESET_TWO_FACTOR`, and sets the password of the one named in `RESET_PASSWORD` to `DEFAULT_PASS` (`PasswordResetService`, which the Admin page's reset uses too). `StateStorage` remembers the last such reset, as the user's id and a hash of the password, so a variable that was left there doesn't undo a later password change at the next start; a start without it forgets that.

## Data model

| Table | Columns | Keys |
|---|---|---|
| Users | Id (uint), UserName (≤64), NormalizedUserName (trimmed, upper case), PasswordHash, IsAdmin, SyncRevision, PurgedRevision, HistoryFloor, CreatedAt, PasswordChangedAt? | unique NormalizedUserName |
| Sessions | Id (uint), UserId, ParentSessionId?, Kind (Web, App, Device, Connector), TokenHash (32 bytes), DeviceName?, UserAgent?, IpAddress?, CreatedAt, LastSeenAt, ExpiresAt, ReauthenticatedAt?, DeviceKnownSince?, EraseRequestedAt? | unique TokenHash; UserId and ParentSessionId cascade |
| Notices | Id (uint, random), UserId, Kind (NewLogin, DeviceErased, PasskeyAdded, ConnectionAdded; ShareInvited, ShareAccepted, ShareDeclined, ShareLeft, ShareEnded, LinkOpened), DeviceName?, UserAgent?, IpAddress? (copies of the session's), ShareId?, NoteId? (the user's own note, no foreign key), UserName?, NoteTitle? (copies), ConnectionId? (the AI app's session, no foreign key), ConnectionName? (a copy), CreatedAt, UpdatedAt, RejectedAt?, ReadAt? | UserId and ShareId cascade |
| Shares | Id (uint), NoteId? (the owner's note), OwnerId?, OwnerName, RecipientId?, RecipientName (as typed), RecipientNoteId?, CanEdit, State (Waiting, Accepted, Ended), EndReason? (Stopped, Deleted, AccountDeleted), DeviceTime (the device that shared it), CreatedAt, ExpiresAt? (of the invitation), AcceptedAt? | unique RecipientNoteId; all four ids are set null |
| ShareLinks | Id (uint), NoteId, Token, IsPublic, CanEdit, SingleUse, DeviceTime, CreatedAt, ExpiresAt?, OpenCount, LastOpenedAt? | unique Token; NoteId cascades |
| IgnoredUsers | Id (uint), UserId, IgnoredUserId, CreatedAt | unique (UserId, IgnoredUserId); both cascade |
| Passkeys | Id (uint), UserId, CredentialId, PublicKey (COSE), SignCount, Transports (a list), IsBackupEligible, Name (1–100), CreatedAt, LastUsedAt?, DeviceTime (the device that added it) | unique CredentialId; UserId cascades |
| TwoFactors | UserId, Secret (20 bytes), LastStep, EnabledAt, PasskeysSkipCode; a row exists only while two-factor authentication is on | UserId; cascades with the user |
| RecoveryCodes | UserId, CodeHash (32 bytes); only unused ones | (UserId, CodeHash); cascades with the TwoFactors row |
| Groups | Id (Guid), UserId, Name (1–100), SortKey, HiddenFromHome, Revision, CreatedAt, UpdatedAt, DeletedAt? | (UserId, Revision); UserId cascades |
| Notes | Id (Guid), UserId, GroupId?, Type (Text, Checklist), Title (≤500), Text? (≤100 000; null for checklists), SortKey, Pinned, Revision, CreatedAt, UpdatedAt, DeletedAt? | (UserId, Revision), GroupId; UserId cascades, GroupId is set null |
| NoteEntries | NoteId, Id (Guid), ParentId? (null at the root), Position (among siblings), Text (≤2000), Checked, Collapsed | (NoteId, Id); NoteId cascades; (NoteId, ParentId) → (NoteId, Id) with no action |
| Versions | Id (long, autoincrement), UserId, Revision, SessionId?, SessionKind?, DeviceName? (≤100), UserAgent? (≤512), AuthorId?, AuthorName? (another user, instead of a session), CreatedAt, UpdatedAt, NoteCount, GroupCount | (UserId, Id), (UserId, Revision); UserId cascades, SessionId and AuthorId are set null |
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
- **Versions** hold what one session changed in one go, with the state of each note and group before and after it (see [History](history.md)). `Before` and `After` are optional EF complex types, stored as columns, so lists read titles and group ids without the content. The device fields are copies of the session's, so the label outlives the session. Ids are AUTOINCREMENT, so they only grow; `Revision` is in the user's `SyncRevision` space.
- **Migrations:** SQLite can't drop a column in place through EF (its `DropColumn` rebuilds the table with foreign keys off, outside the transaction), so the migrations use `ALTER TABLE … DROP COLUMN` in SQL. `GroupKeyBackfill` keys old groups at startup rather than in SQL, because SQLite's `NOCASE` folds only ASCII and accented names would sort differently.

## Client version and protocol

- Every `/api` request except GET and HEAD (login included, which blocks login CSRF) must send `X-Notes-Client: <protocol>`. There is no CORS. A missing header is 400 `MissingClientHeader`; a protocol below the server's minimum is 426 `ClientOutdated`, and the web app then updates its service worker and reloads. Device-token requests are exempt, and so are `/api/OAuth/Token` and `/api/OAuth/Revoke`, which AI apps call themselves and which use no cookie.
- `ClientProtocol.Current` and `Minimum` (server) and `PROTOCOL_VERSION` (`services/api.ts`) are 8 (4 added dashboards to the push, 5 the drawer's `inDrawer`, 6 the 401 `DeviceErased`, which an older page would take for an ordinary logout and keep its notes, 7 shared notes, 8 the notice `ConnectionAdded`). A new kind of notice needs a new protocol too: a page that doesn't know the kind can't open the bell at all, and that would hide the notice of a stranger's login as well. A new required field in the sync change DTOs needs a new protocol on both sides; raising only the server's makes every sync fail with 426.

## Errors

Every error body is `ErrorResponse { code, message? }`; the codes are in `Utils/ErrorCodes.cs`, and the web app shows `errors.<code>`.

| Status | Meaning |
|---|---|
| 400 | `InvalidRequest` (validation, with the messages), `MissingClientHeader`, `InvalidPassword` (a wrong current password), `InvalidTwoFactorCode`, `TwoFactorSetupExpired`, `InvalidPasskey`, `UnknownPasskey`, `PasskeyExpired`, `Self`/`LastAdmin` |
| 401 | Only "the session is invalid" (`Unauthorized`), and `InvalidCredentials` for a wrong login. The web app goes to the login page and keeps its local data. With `DeviceErased` it deletes them (see [Sessions and authentication](authentication.md)). |
| 403 | `ReauthenticationRequired` (ask for the password, a code or a passkey), `TwoFactorRequired` (ask for a code), `AppSessionRequired`, `Forbidden`. The web app never logs out on a 403. |
| 409, 413, 426, 429 | `UserNameTaken`, `TwoFactorChanged` (turned on or off elsewhere meanwhile); `TooManyChanges`; `ClientOutdated`; `RateLimited` or `TooManyFailedLogins`, with `Retry-After` |

## API

| Route | Auth | What it does |
|---|---|---|
| `GET /api/Info` | anonymous | the server version and protocols, and whether passkeys are on |
| `POST /api/Auth/Login`, `Logout`, `Reauthenticate`; `GET /api/Auth/Me` | anonymous / session | sessions; login and reauthentication use the `login` limit |
| `POST /api/Auth/Passkey/Options`, `Passkey`; `POST /api/Auth/Reauthenticate/Options` | anonymous / session | asking for a passkey, and the login with its answer (`Reauthenticate` takes the answer itself) |
| `POST /api/Auth/Erased` | anonymous (reads the cookie or the device token) | a device that was asked to delete its notes has done it |
| `PUT /api/Account/UserName`, `Password` | session | changing the name and password (the current password is required) |
| `GET /api/Account/Sessions`, `DELETE …/Sessions/{id}`, `POST …/LogoutEverywhere` | session | the user's sessions, device sessions listed under their app session; `?erase=true` also erases the device |
| `POST /api/Account/Notices/{id}/Seen`, `…/LogOut`, `…/Disconnect`; `POST /api/Account/Notices/Read` | session | dismissing or answering a notice of the pull; marking notices as read |
| `GET /api/Account/TwoFactor`; `POST …/Disable`, `…/RecoveryCodes` | session | whether it is on and how many recovery codes are left; turning it off, new recovery codes |
| `POST /api/Account/TwoFactor/Setup`, `POST /api/Account/TwoFactor` | session | a new key (with the password), and turning it on with a code |
| `GET /api/Account/Passkeys`, `DELETE …/{id}`; `POST …/Options`, `POST /api/Account/Passkeys`; `PUT …/AskForCode` | session | the passkeys; adding one (`Options` takes the password and a code); the two-factor question after a login with one |
| `GET /.well-known/assetlinks.json` | anonymous | the Android app that may use the site's passkeys, read by Google |
| `POST /api/Account/DeviceSession` | App session | a widget token |
| `GET /api/Sync?since=`, `POST /api/Sync` | session | pull and push |
| `GET /api/Sync/Events` | session | the connection of an open page, which tells it about changes at once |
| `GET /api/History?since=` or `?before=` | session | the versions of notes and groups (see [History](history.md)) |
| `GET /api/Widget` | device token | the widgets' data, with an ETag |
| `GET /api/Shares` | session | what the user shares with whom, their links, and whom they ignore |
| `POST /api/Shares/People`; `PUT`, `DELETE …/{id}` | session | inviting someone to a note by name; the right and the invitation's end, and stopping |
| `POST /api/Shares/Invitations/{id}/Accept`, `Decline`, `Ignore`; `DELETE /api/Shares/Ignored/{id}` | session | answering an invitation of the pull; no longer ignoring someone |
| `POST /api/Shares/Received/{noteId}/Adopt` | session | making a note that is no longer shared the user's own |
| `POST /api/Shares/Links`; `PUT`, `DELETE …/{id}` | session | making a link to a note; its right and end, and revoking it |
| `POST /api/Shares/Link`, `…/Link/Accept` | session | what a link for users of the server offers, and accepting it |
| `POST /api/Public/Note` | anonymous | the note of a public link |
| `GET /api/Connections`, `DELETE …/{id}` | session | the connected AI apps, with what is needed to connect one |
| `GET /api/Connections/Request`, `POST …/Approve`, `POST …/Token`, `PUT …/{id}` | session (fresh) | the consent page's data, approving a sign-in, creating an access token, changing a connection |
| `/api/OAuth/Authorize`, `Token`, `Revoke`; `/.well-known/…` | OAuth | the sign-in of AI apps |
| `POST /mcp` | a connection's token | the MCP endpoint |
| `GET`, `POST /api/Admin/Users`; `PATCH`, `DELETE …/Users/{id}`; `PUT …/Users/{id}/Password`; `DELETE …/Users/{id}/TwoFactor` | admin (fresh) | users |

The OpenAPI document (Development only) is the exact contract; the client's `src/models/api.ts` is generated from it.

## Maintenance

`MaintenanceService` (a hosted singleton, reconfigured through `IOptionsMonitor`) runs every `IntervalInMinutes`, remembering its last run in `StateStorage` so a restart doesn't run it early. It runs these jobs in order:
1. Expired sessions are deleted.
2. Old notices are deleted: those of new logins after a year without a login there, when the device's cookie has ended too (without the notice, a rejected device would count as the user's own), others after `KeepDeletedForDays`, except open invitations.
3. Invitations and links whose own end has passed are deleted, and both sides are told. What has no end stays.
4. OAuth tokens are deleted that expired, that were used up more than 14 days ago (until then, using one again ends the connection's tokens), and those of sign-ins that never became a connection.
5. `TrimHistory`, per user in an immediate transaction: the floor is the id of the `History:KeepVersions`-th (1000) newest version, hidden ones not counted. Every version below it is deleted, and `HistoryFloor` is raised to it, which tells the clients to delete theirs. No version needs an older one, because each holds its own `Before`. Only the count matters, never age or size; `-1` (`HistoryConfig.KeepAll`) turns the job off, and any other value below 1 stops startup.
6. `PurgeTombstones`, per user in an immediate transaction: tombstones (notes, groups, dashboards) older than `KeepDeletedForDays` are deleted, with the dashboard items of the purged notes and group pages, and `PurgedRevision` is raised to the highest purged revision, so a device whose cursor is older gets a full pull. A note or group that a version still mentions keeps its tombstone whatever its age, so restoring it is always an update of the tombstone, and the cascade to the changes never removes history here. A purged tombstone is therefore one whose versions the trim removed (it runs first), or one from before the history.

## Migrations and backups

EF Core commits after each migration, so an update that fails in its second one leaves a database that neither version is made for. `DatabaseMigration` therefore copies the file before the first one and puts the copy back when a migration, `GroupKeyBackfill` or `HistoryConversion` fails:
1. **A new database** (no applied migrations) is only migrated.
2. **EF Core's lock** (a row in `__EFMigrationsLock`) is deleted when an earlier start left it. EF Core takes it at every start and waits for it without an end, so a server killed during a migration would never start again.
3. **When a migration is pending,** the database is closed: `SqliteConnection.ClearPool` closes the app's last connection, and SQLite moves the `-wal` into the file and deletes it and the `-shm`. The code never deletes them, because after a crash the `-wal` holds saved changes. If one is still there, another program has the database open (or the disk is full), and the start stops. The lock is cleared only after the same check, so a server that is migrating right now keeps its own.
4. **The copy** is made as `backup/<file>.tmp`, opened with the key, checked with `quick_check` and then renamed to `<file>.<last applied migration>.bak`, so a `.bak` is always complete. A name that is taken (someone went back to a backup and updated again) gets a number, `.2.bak`. Any error stops the start with the database unchanged.
5. **After a failure** the copy is moved over the database, not copied, so a container that restarts in a loop doesn't fill the disk. This happens only in the start that failed: later, the database could hold newer changes. If it can't be done, the log names the backup.
6. **After a success** the oldest backups beyond `Backup:Keep` (2) are deleted, by file date, which is that of the database's last change. Only files with exactly this kind of name count.

## Database encryption

`DATABASE_KEY` switches the connection string to `file:<path>?cipher=sqlcipher&legacy=4` with the key as password (SQLite3 Multiple Ciphers, `SQLite3MC.PCLRaw.bundle`, used plain or encrypted, with `Microsoft.EntityFrameworkCore.Sqlite.Core`; never add `Microsoft.EntityFrameworkCore.Sqlite` or another SQLitePCLRaw bundle, because two bundles must not be mixed). `DatabaseEncryption.Prepare` checks an existing file before the migrations:
- without a key, it must open plain;
- with a key, a file that opens with it is done. A plain file is converted: `journal_mode = DELETE`, a copy to `<file>.plain-backup`, `PRAGMA rekey`, then reopened with the key in WAL mode; `quick_check` must pass before the copy is deleted;
- a file that opens neither way stops startup. A wrong key shows only when a table is read (`SQLITE_NOTADB`); the key pragma itself always succeeds. These checks use unpooled connections, because an idle pooled one blocks the journal mode switch.
