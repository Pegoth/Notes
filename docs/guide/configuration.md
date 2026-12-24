# Configuration

Settings come from `appsettings.json` and environment variables; in an environment variable, `__` separates the levels (`Auth__WebSessionDays`).

| Setting | Default | Meaning |
|---|---|---|
| `Database` | `/data/notes.db` in the image | The SQLite file. Required; must end in `.db`. |
| `DEFAULT_USER`, `DEFAULT_PASS` | – | The admin created when there are no users. `DEFAULT_PASS` is also the password that `RESET_PASSWORD` sets. |
| `DATABASE_KEY` | – | Encrypts the database file (see [Encrypting the database](server.md#encrypting-the-database)). Set it only in the container's environment, never in a config file. |
| `Backup:Keep` | 2 | How many of the copies that the server makes [before an update of the database](server.md#the-backup-before-an-update) are kept. `-1` keeps them all, `0` makes none. |
| `RESET_TWO_FACTOR` | – | A user name whose two-factor authentication is turned off at startup, for an admin who can't log in any more (see [Two-factor authentication](account-security.md#two-factor-authentication)). Remove it afterwards. |
| `RESET_PASSWORD` | – | A user name whose password is set to `DEFAULT_PASS` at startup, for an only admin who forgot it (see [Forgotten passwords](server.md#forgotten-passwords)). Remove it afterwards. |
| `DISABLE_PASSKEYS` | – | `true` turns [passkeys](server.md#passkeys-on-your-server) off for everyone. |
| `DISABLE_PUBLIC_SHARING` | – | `true` turns public links to notes off for everyone. Those that exist stop working until the variable is removed. |
| `Sharing:MaxPeoplePerNote` | 20 | How many people one note can be shared with, open invitations included. A lower value ends nothing that is shared already. |
| `Sharing:MaxLinksPerNote` | 20 | How many links one note can have. |
| `Auth:CookieName` | `__Host-notes_session` | The session cookie's name. |
| `Auth:WebSessionDays`, `AppSessionDays`, `DeviceSessionDays`, `ConnectorSessionDays` | 30, 180, 365, 180 | Session lifetimes for browsers, the Android app, its widgets and connected AI apps. Each use extends them. |
| `Auth:ReauthenticationMinutes` | 10 | How long after entering the password or a two-factor code, or using a passkey, the admin pages stay open and AI apps can be connected. |
| `Auth:SessionCacheSeconds` | 60 | How long a validated session is cached in memory. |
| `Auth:MaxFailedLogins`, `Auth:LockoutMinutes` | 5, 15 | Failed password checks allowed per user name, and for how long. Wrong two-factor codes are counted the same way, per user. The user's signed-in sessions and the devices they have logged in on before share a separate count, so someone guessing passwords can't lock them out there, only on new devices. |
| `Passkeys:AndroidCertificates` | – | SHA-256 fingerprints (a list) of the certificates that sign your own builds of the Android app, so they can use passkeys. The released app is always accepted. |
| `ForwardedHeaders:KnownProxies`, `KnownIPNetworks` | – | The reverse proxies whose forwarded headers are trusted (lists). |
| `Sync:SendAfterMilliseconds` | 1500 | How long after your last edit a device sends its changes, in milliseconds (250 to 60000), for all users. Other open devices show them right after that. Open pages take over a new value with their next sync. |
| `History:KeepVersions` | 1000 | How many versions (dots on the History page) are kept per user. Maintenance removes the ones beyond that, oldest first, whatever their age or size. `-1` keeps them all. A deleted note or group can be restored for as long as the version with its delete is kept. |
| `History:MergeWithinMinutes` | 10 | Changes from the same session within this many minutes of each other make one version, whatever notes and groups they are in. 0 makes a version of every synced change. |
| `Mcp:Enabled` | false | Lets users connect AI apps (see [Letting users connect AI apps](server.md#letting-users-connect-ai-apps)). |
| `Mcp:PublicUrl` | – | The server's public address, such as `https://notes.example.com`. Required when `Mcp:Enabled` is set. |
| `Mcp:Clients:<client ID>:Name`, `RedirectUris`, `Secret` | – | More AI apps that may sign in with OAuth. `RedirectUris` is a list; `Secret` is optional. |
| `Maintenance:IntervalInMinutes` | 60 | How often expired sessions, old notices, old deleted notes and groups, and the history versions beyond `History:KeepVersions` are removed. |
| `Maintenance:KeepDeletedForDays` | 90 | How long deleted notes and groups are remembered for devices that haven't synced yet. A device that syncs later downloads everything again. A deleted note or group that still has history is remembered longer, until `History:KeepVersions` removes its last version. |
| `Maintenance:Disable` | false | Turns maintenance off. |
| `OpenTelemetry:Endpoint`, `Protocol` | – | An OTLP endpoint for traces, metrics and logs; `Protocol` is `Grpc` (default) or `HttpProtobuf`. Without them the standard `OTEL_*` variables apply. |
| `LogSettings:LogLevel`, `LogSettings:Sinks` | `Information`, `Console` | Logging. |

## Rate limits

The server also has a few fixed rate limits: 30 requests a second per signed-in user, 10 a second per connected AI app, 10 a second per address otherwise, and 10 logins and other checks of a password, two-factor code or passkey a minute per address. An IPv6 network (/64) counts as one address.
