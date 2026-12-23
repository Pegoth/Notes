# Notes

A self-hosted, multi-user notes service: plain-text and nested-checklist notes that work offline in the browser and on Android, with home-screen widgets.

> The code was written by Claude, an AI model, under the owner's direction (see [AI notice](#ai-notice)). Back up the database often (see [Updating and backing up](#updating-and-backing-up)).
>
> **Don't store overly sensitive information in your notes.** The server isn't designed to be especially secure: by default, notes are stored as plain text in its database. An optional key [encrypts the database file](#encrypting-the-database), which protects a stolen copy of it, but there is no end-to-end encryption: the server reads the notes, and so can whoever runs it.

- **Server:** an ASP.NET Core API (.NET 11) with a SQLite database, shipped as one Docker image that also serves the web app.
- **Web app:** a Vue 3 + Vuetify progressive web app. It keeps a local copy of your notes, works offline and syncs when it can.
- **Android app:** a thin WebView shell around the web app, with three native home-screen widgets and its own update check.

<p><a href="images/notes-cards.png"><img src="images/notes-cards.png" alt="The notes in the card view" height="260"></a> <a href="images/notes-phone.png"><img src="images/notes-phone.png" alt="The notes on a phone" height="260"></a> <a href="images/menu-phone.png"><img src="images/menu-phone.png" alt="The menu on a phone" height="260"></a> <a href="images/login-phone.png"><img src="images/login-phone.png" alt="The login page on a phone" height="260"></a></p>

## Features

- **Two kinds of notes:** plain text, and checklists with nested entries (up to 8 levels and 2000 entries). Entries can be ticked (children follow their parent), collapsed, dragged to a new place or level, and indented with Tab and Shift+Tab. On phones, the editor's move button (four arrows) switches from editing to moving: hold an entry anywhere, then drag it. A note can be turned into the other kind and back without losing its entries.

  <p><a href="images/checklist-editor.png"><img src="images/checklist-editor.png" alt="Editing a nested checklist" height="160"></a> <a href="images/checklist-editor-phone.png"><img src="images/checklist-editor-phone.png" alt="Editing a checklist on a phone" height="160"></a> <a href="images/checklist-move-phone.png"><img src="images/checklist-move-phone.png" alt="Moving a checklist entry on a phone" height="160"></a></p>

- **Organising:** optional groups, which can be reordered and hidden from the home page; pinned notes, which come first; a manual order for everything, set by dragging; and a filter that finds notes by every word you type, ignores accents and forgives small typing errors, and marks what it found.

  <p><a href="images/groups-page.png"><img src="images/groups-page.png" alt="A group's page" height="160"></a> <a href="images/filter.png"><img src="images/filter.png" alt="The filter marking its matches" height="160"></a> <a href="images/settings-groups.png"><img src="images/settings-groups.png" alt="Reordering and hiding groups in Settings" height="100"></a></p>

- **Text formatting:** bold, italic, underline, colours, sizes, superscript, subscript, inline code, code blocks with a Copy button, and separator lines, written as simple tags (see [Text formatting](#text-formatting)). A format bar inserts them, and a preview shows the result.

  <p><a href="images/text-formatting-editor.png"><img src="images/text-formatting-editor.png" alt="The editor with the format bar and the tags" height="160"></a> <a href="images/text-formatting-preview.png"><img src="images/text-formatting-preview.png" alt="The editor's preview of the same note" height="160"></a> <a href="images/text-formatting-help.png"><img src="images/text-formatting-help.png" alt="The formatting help" height="160"></a></p>

- **Links:** web addresses in notes can be clicked, and link tags show another text for an address (see [Links](#links)). They open in a new tab, or in the phone's browser from the Android app and the widgets. Hovering over a link, or holding it on a phone, shows where it goes, and a text that names another site than the address isn't shown at all.

  <p><a href="images/links.png"><img src="images/links.png" alt="A note with links, one of them showing its address" height="160"></a> <a href="images/links-dialog.png"><img src="images/links-dialog.png" alt="Making a link" height="160"></a> <a href="images/android-widget-links.png"><img src="images/android-widget-links.png" alt="Links in a widget, with the sites they open" height="160"></a></p>

- **Sliders and calculations:** a slider in a note sets a number, and calculations in the same note follow it, for example to scale a recipe (see [Sliders and calculations](#sliders-and-calculations)). Each device keeps its own slider values.

  <p><a href="images/sliders-calculations.png"><img src="images/sliders-calculations.png" alt="A recipe scaled by a slider" height="160"></a> <a href="images/sliders-dialog.png"><img src="images/sliders-dialog.png" alt="The slider creator" height="160"></a></p>

- **Local first:** every edit is saved to the device at once and synced in the background. The app keeps working without a network, and edits made on several devices at the same time are merged. Text that can't be merged line by line becomes a separate "conflict copy" note, so nothing is lost.

  <p><a href="images/settings-sync.png"><img src="images/settings-sync.png" alt="The sync status in Settings" height="100"></a></p>

- **Live on all open devices:** while Notes is open on several devices, a change made on one shows on the others about two seconds later, wherever it was made: ticks, text, order, groups, dashboards, and what a connected AI app does. A note that is open in the editor follows too, without moving the caret or interrupting your typing. The server's owner can shorten the pause before a change is sent (`Sync:SendAfterMilliseconds`).

  <p><a href="images/live-updates.png"><img src="images/live-updates.png" alt="A checklist open on the PC, with the entries just ticked on the phone" height="160"></a> <a href="images/live-updates-phone.png"><img src="images/live-updates-phone.png" alt="The same checklist open on the phone" height="160"></a></p>

- **Sharing:** share a note with other users of your server, by their user name or with a link. They accept it, and from then on everyone sees the same title and content, whoever changes it. You decide who can edit and who can only read, and can stop at any time. A public link shows a note to anyone, without a login (see [Sharing notes](#sharing-notes)).

  <p><a href="images/sharing-people.png"><img src="images/sharing-people.png" alt="Sharing a note with three people" height="160"></a> <a href="images/sharing-received.png"><img src="images/sharing-received.png" alt="A received note, tinted, and one that is no longer shared" height="160"></a> <a href="images/sharing-links.png"><img src="images/sharing-links.png" alt="A public link to a note, and how often it was opened" height="160"></a> <a href="images/sharing-public.png"><img src="images/sharing-public.png" alt="The page of a public link, without a login" height="160"></a></p>

- **Notifications:** the bell in the top bar shows what needs your attention: notes that others share with you, their answers, notes that are no longer shared, and logins on new devices. The number of unread ones is on the bell, and what you read or dismiss on one device changes on the others too.

  <p><a href="images/notifications.png"><img src="images/notifications.png" alt="The bell with an invitation, two answers and a note that is no longer shared" height="160"></a></p>

- **History:** every change to notes and groups is kept in versions, like commits that make themselves: what a device changes within a few minutes is one version, with everything it did. The History page shows them on a timeline and marks added and removed text, moves between groups, pins and renames. It undoes a single change while keeping later edits, restores the parts you pick of an earlier version, and brings deleted notes and groups back. It works offline too.

  <p><a href="images/history.png"><img src="images/history.png" alt="The History page with a phone's edits" height="160"></a> <a href="images/history-groups.png"><img src="images/history-groups.png" alt="A version with a renamed and a deleted group, a moved and a pinned note" height="160"></a> <a href="images/history-undo.png"><img src="images/history-undo.png" alt="Undoing one change while keeping later edits" height="160"></a> <a href="images/history-restore.png"><img src="images/history-restore.png" alt="Picking what to restore of an earlier version" height="160"></a></p>

- **Your own AI:** users can connect an AI app they already use (Claude, Claude Code, ChatGPT or a self-hosted one) to their notes. It then searches, reads and edits notes for them, within what they allow: an access level, single actions, and the groups it may see. Notes itself contains no AI and sends nothing to one. What a connected app changes syncs like any edit and shows in History under its name, where it can be undone. Off until the server's owner turns it on (see [Connecting an AI app](#connecting-an-ai-app)).

  <p><a href="images/connect.png"><img src="images/connect.png" alt="Choosing what Claude may do" height="160"></a> <a href="images/settings-connections.png"><img src="images/settings-connections.png" alt="The connected apps in Settings" height="160"></a></p>

- **Dashboards:** a third view where you place the notes yourself: move a card by its handle, and drag its corner to make it span more cells. Cards stay where you put them, with empty cells around them if you like. Each dashboard has its own number of columns and rows, which fill the screen, and a layout for the home page and for each group. Dashboards are stored on the server, so every device and a new phone get them back; each device picks the one it shows. Phones, and the filter, show the card view.
  - **The drawer:** the `<` on the right opens a drawer beside the dashboard, for notes you don't want on it. Its notes are smaller cards in an order you choose: drag a note in, out onto the grid (the cards in its way move down) or to another place in the drawer, or use the buttons on the cards. New notes wait in the drawer until you place them, and each page has a drawer of its own.

  <p><a href="images/dashboard.png"><img src="images/dashboard.png" alt="Notes placed and sized on a dashboard" height="160"></a> <a href="images/dashboard-drawer.png"><img src="images/dashboard-drawer.png" alt="A note dragged from the drawer onto the dashboard" height="160"></a> <a href="images/settings-dashboards.png"><img src="images/settings-dashboards.png" alt="The dashboards in Settings" height="100"></a></p>

- **Card or continuous view**, light and dark themes, English and Hungarian. In the card view every card is the same size, which each device sets in Settings; longer notes scroll inside their card.

  <p><a href="images/settings-device.png"><img src="images/settings-device.png" alt="The view and the card size in Settings" height="100"></a></p>

  <p><a href="images/notes-continuous.png"><img src="images/notes-continuous.png" alt="The continuous view" height="160"></a> <a href="images/notes-dark.png"><img src="images/notes-dark.png" alt="The dark theme" height="160"></a> <a href="images/settings-hungarian.png"><img src="images/settings-hungarian.png" alt="Settings in Hungarian" height="160"></a></p>

- **Accounts:** several users, each with their own notes. Admins add and remove users and reset passwords. Every user can rename themselves, change their password, add passkeys, turn on two-factor authentication, and see and end their sessions on other devices.

  <p><a href="images/admin-users.png"><img src="images/admin-users.png" alt="The Admin page" height="160"></a> <a href="images/settings-sessions.png"><img src="images/settings-sessions.png" alt="The sessions in Settings" height="90"></a> <a href="images/settings-account.png"><img src="images/settings-account.png" alt="The user name, password and two-factor authentication in Settings" height="100"></a></p>

- **Two-factor authentication:** each user can turn it on for their own account. Logging in then also needs a code from an authenticator app, such as Google Authenticator or Ente Auth, or one of ten recovery codes (see [Two-factor authentication](#two-factor-authentication)).

  <p><a href="images/two-factor-setup.png"><img src="images/two-factor-setup.png" alt="Turning on two-factor authentication with a QR code" height="160"></a> <a href="images/two-factor-login-phone.png"><img src="images/two-factor-login-phone.png" alt="The login asking for a code on a phone" height="160"></a></p>

- **Passkeys:** log in with your fingerprint, face or screen lock instead of the password, in browsers and in the Android app, and confirm it's you the same way on the Admin page (see [Passkeys](#passkeys)). The server's owner can turn them off.

  <p><a href="images/settings-passkeys.png"><img src="images/settings-passkeys.png" alt="The passkeys in Settings" height="100"></a> <a href="images/passkeys-confirm.png"><img src="images/passkeys-confirm.png" alt="The admin pages asking for a passkey or the password" height="160"></a></p>

- **Lost devices and new logins:** logging out a lost device can also delete the notes stored on it, and a login on a device you haven't used before shows on your other devices, where you can log it out (see [Lost devices and new logins](#lost-devices-and-new-logins)).

  <p><a href="images/login-notice.png"><img src="images/login-notice.png" alt="A notification about a login on a new device" height="160"></a> <a href="images/erase-device.png"><img src="images/erase-device.png" alt="Logging out a lost phone and deleting the notes on it" height="160"></a></p>

- **Security:** server-side sessions in an HttpOnly cookie, login throttling, and optional encryption of the database file (SQLCipher 4 format). The admin pages ask for the password (or a passkey or two-factor code) again after 10 minutes.

  <p><a href="images/admin-reauthentication.png"><img src="images/admin-reauthentication.png" alt="The admin pages asking for the password again" height="160"></a></p>

- **Android widgets:** all notes, one group, or a single note, kept up to date by the app and by a background refresh. Tapping a note opens it in the app, and tapping a link the browser.

  <p><a href="images/android-widget-all-notes.png"><img src="images/android-widget-all-notes.png" alt="The All notes widget" height="160"></a> <a href="images/android-widgets.png"><img src="images/android-widgets.png" alt="A Group widget and a Note widget" height="160"></a> <a href="images/android-widget-configure.png"><img src="images/android-widget-configure.png" alt="Choosing the note of a Note widget" height="160"></a></p>

## Running the server

The server is the Docker image `ghcr.io/pegoth/notes`, which CI builds from every `v*` release tag (tagged with the version, such as `1.5.0`, and `latest`).

```sh
docker run -d --name notes \
  -v /srv/notes:/data \
  -e DEFAULT_USER=admin \
  -e DEFAULT_PASS='choose-a-password' \
  -e DATABASE_KEY='a long random passphrase' \
  -p 8080:8080 \
  ghcr.io/pegoth/notes:latest
```

- The app listens on plain HTTP, port 8080. Put a reverse proxy that terminates TLS in front of it: outside Development the session cookie is `Secure` and plain HTTP requests are redirected to HTTPS.
- Serve it at the root of its own (sub)domain, such as `https://notes.example.com/`. The service worker and the session cookie (`__Host-` prefixed, `Path=/`) need the whole origin.
- The database lives in the `/data` volume (`/data/notes.db`). The container runs as user 1654, so that user must be able to write the folder (`chown 1654 /srv/notes`), or run the container as the folder's owner (for example `--user 99:100` on Unraid with a `nobody:users` folder).
- On the first start, when there are no users yet, an admin is created from `DEFAULT_USER` and `DEFAULT_PASS`. Log in and change the password in Settings. Once a user exists, the two variables do nothing by themselves (`DEFAULT_PASS` is also the new password for `RESET_PASSWORD`, [below](#forgotten-passwords)).
- Database migrations run automatically at startup.

### Behind a reverse proxy

- Proxy everything on the site to `http://<container>:8080`. The proxy should send `X-Forwarded-For`, `X-Forwarded-Proto` and `Host` (SWAG's standard `proxy.conf` does).
- Tell the app which proxy to trust, so rate limits and the session list see the real client addresses instead of the proxy's: set `ForwardedHeaders__KnownIPNetworks__0` to the proxy's Docker network (for example `172.18.0.0/16`, from `docker network inspect <network>`) or `ForwardedHeaders__KnownProxies__0` to its address.
- [Passkeys](#passkeys) need two things from the proxy: the site's own host name in `Host`, because a passkey belongs to it, and for the Android app `/.well-known/assetlinks.json`, passed on like the rest of the site (see [Passkeys on your server](#passkeys-on-your-server)).
- Every open page keeps a connection open (`/api/Sync/Events`), over which it learns of changes at once. nginx needs no setting for it: the app asks it not to hold the messages back (`X-Accel-Buffering: no`), and repeats itself every 25 seconds so that the connection isn't cut. Another proxy must not buffer this address. If changes made on one device take up to a minute to show on another open one, the proxy holds the messages back.
- Don't put a single sign-on layer (Authelia, Authentik) in front of the site: the app has its own login, and an SSO redirect breaks the API, the offline app and the widgets.
- Check with `curl -I https://notes.example.com/` that no security header is sent twice. The app sets `X-Content-Type-Options`, `Referrer-Policy` and `Content-Security-Policy` (which allows only files of the app itself), and some proxy configurations add their own.

### Passkeys on your server

Users can add [passkeys](#passkeys) without any setup, as long as they open the server over https by a name rather than an IP address.
- **In the Android app** they also need a server that Google can reach from the internet. Google's servers read `https://<your server>/.well-known/assetlinks.json`, a small public file that names the Notes app and the certificate it is signed with, before Android lets the app use the site's passkeys. A server that is only reachable at home can use passkeys in browsers, but not in the app. Right after the file is there for the first time, a password manager may still say that passkeys aren't supported: try again a little later.
- To check the file, open that address from outside your network: it has to show a short JSON text with `link.pegoth.notes`. A reverse proxy that answers `/.well-known/` itself should keep only `/.well-known/acme-challenge/`. Google remembers a failed read for about 10 minutes.
- **If the server's name changes,** the old passkeys no longer work, because they belong to the name. Everyone then logs in with the password, and adds them again.
- **To turn passkeys off,** set `DISABLE_PASSKEYS=true`. The login button, the card in Settings and the file for Google are then gone. Passkeys that were already added stay in the database, and work again once the variable is removed.
- If you build and sign the Android app yourself, add the SHA-256 fingerprint of your certificate as `Passkeys__AndroidCertificates__0`.

### Letting users connect AI apps

Users can connect their own AI apps ([below](#connecting-an-ai-app)) once these two are set:

```sh
  -e Mcp__Enabled=true \
  -e Mcp__PublicUrl='https://notes.example.com' \
```

- `Mcp__PublicUrl` is the address the server is reached at: https, without a path. The server acts as the sign-in (OAuth) server for the AI apps itself; no other service is involved.
- The reverse proxy must pass on `/mcp` and `/.well-known/` like the rest of the site. A proxy that answers `/.well-known/` itself should keep only `/.well-known/acme-challenge/`.
- **Cloud apps** (Claude, ChatGPT) call the server from their makers' servers, so it must be reachable from the internet. Claude also needs port 443. A server that is only reachable at home works with apps that run there: Claude Code on your computer, or a self-hosted AI app.
- Claude, Claude Code and ChatGPT are known to every server. Another app that signs in with OAuth has to be added with its redirect (callback) address, for example LibreChat:

  ```sh
  -e Mcp__Clients__librechat__Name=LibreChat \
  -e Mcp__Clients__librechat__RedirectUris__0='https://chat.example.com/api/mcp/notes/oauth/callback' \
  ```

  `librechat` is then the client ID to enter in that app. Add `Mcp__Clients__librechat__Secret` if the app insists on a client secret. Removing an app here disconnects it for everyone. Apps that can send a token need none of this.
- Changes apply after a restart. While the feature is off, the connections are kept but don't work.

### Encrypting the database

Set `DATABASE_KEY` to encrypt `notes.db` (and its WAL file) with SQLite3 Multiple Ciphers in the SQLCipher 4 format.

- A new database is created encrypted. An existing plain database is encrypted in place on the first start with a key: it is copied to `notes.db.plain-backup` first, checked after the conversion, and the copy is deleted only when the check passes.
- A wrong or missing key stops the server at startup with "wrong or missing DATABASE_KEY", and leaves the file alone.
- **Back up the key apart from the data.** Without it the database can't be opened.
- DB Browser for SQLite (its SQLCipher edition, with the SQLCipher 4 defaults) and the `sqlcipher` command line open the file with the key.
- The key protects a stolen database file or backup. It doesn't protect against someone who controls the running server or can read the container's environment.
- Without a key, the file holds everything readable: the notes, and the two-factor keys of the users who turned [two-factor authentication](#two-factor-authentication) on. The server needs those keys to check codes, so it can't store only a hash of them, as it does with passwords, session tokens and recovery codes. Someone with an unencrypted file or backup can make valid codes, and then only the password protects the account.

### Forgotten passwords

An admin can set a new password for another user on the Admin page. An only admin who forgot their own uses the container's environment:
1. Set `RESET_PASSWORD` to the user name and `DEFAULT_PASS` to a new password of 8 to 256 characters, and recreate the container.
2. Log in with that password, change it in Settings, and remove `RESET_PASSWORD`. The server's log says what it did, or why it did nothing.

Like a reset by an admin, it logs the user out everywhere, deletes their [passkeys](#passkeys) and leaves [two-factor authentication](#two-factor-authentication) on. The same reset runs only once, so a forgotten `RESET_PASSWORD` doesn't undo a later password change; to repeat it with the same password, start the server without the variable first.

An only admin who still has a passkey can do without the variable: log in with it, add a second admin on the Admin page, log in as that one, and reset the first one's password from there.

### Updating and backing up

- **Update:** pull the new image and recreate the container. The data in `/data` stays, and migrations run at startup.
- **Back up** the whole `/data` folder (`notes.db` and its `-wal` and `-shm` files) while the container is stopped, and keep `DATABASE_KEY` somewhere else.

### Configuration

Settings come from `appsettings.json` and environment variables; in an environment variable, `__` separates the levels (`Auth__WebSessionDays`).

| Setting | Default | Meaning |
|---|---|---|
| `Database` | `/data/notes.db` in the image | The SQLite file. Required; must end in `.db`. |
| `DEFAULT_USER`, `DEFAULT_PASS` | – | The admin created when there are no users. `DEFAULT_PASS` is also the password that `RESET_PASSWORD` sets. |
| `DATABASE_KEY` | – | Encrypts the database file (see above). Set it only in the container's environment, never in a config file. |
| `RESET_TWO_FACTOR` | – | A user name whose two-factor authentication is turned off at startup, for an admin who can't log in any more (see [below](#two-factor-authentication)). Remove it afterwards. |
| `RESET_PASSWORD` | – | A user name whose password is set to `DEFAULT_PASS` at startup, for an only admin who forgot it (see [above](#forgotten-passwords)). Remove it afterwards. |
| `DISABLE_PASSKEYS` | – | `true` turns [passkeys](#passkeys-on-your-server) off for everyone. |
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
| `Mcp:Enabled` | false | Lets users connect AI apps (see above). |
| `Mcp:PublicUrl` | – | The server's public address, such as `https://notes.example.com`. Required when `Mcp:Enabled` is set. |
| `Mcp:Clients:<client ID>:Name`, `RedirectUris`, `Secret` | – | More AI apps that may sign in with OAuth. `RedirectUris` is a list; `Secret` is optional. |
| `Maintenance:IntervalInMinutes` | 60 | How often expired sessions, old notices, old deleted notes and groups, and the history versions beyond `History:KeepVersions` are removed. |
| `Maintenance:KeepDeletedForDays` | 90 | How long deleted notes and groups are remembered for devices that haven't synced yet. A device that syncs later downloads everything again. A deleted note or group that still has history is remembered longer, until `History:KeepVersions` removes its last version. |
| `Maintenance:Disable` | false | Turns maintenance off. |
| `OpenTelemetry:Endpoint`, `Protocol` | – | An OTLP endpoint for traces, metrics and logs; `Protocol` is `Grpc` (default) or `HttpProtobuf`. Without them the standard `OTEL_*` variables apply. |
| `LogSettings:LogLevel`, `LogSettings:Sinks` | `Information`, `Console` | Logging. |

The server also has a few fixed rate limits: 30 requests a second per signed-in user, 10 a second per connected AI app, 10 a second per address otherwise, and 10 logins and other checks of a password, two-factor code or passkey a minute per address. An IPv6 network (/64) counts as one address.

## The web app

Open the server's address in a browser and log in. The page is a progressive web app: the browser can install it, and once it has loaded it also starts without a network. Notes are kept in the browser's IndexedDB, per user, and synced shortly after each edit, as soon as something changes on another device while the page is visible, and whenever the page comes back online or into view. Logging out deletes the local copy (after a last sync).

History shows what changed: a timeline of dots at the top, one for each version, coloured by device, with the newest on the right. A version holds everything a device changed in one go, in any number of notes and groups: changes less than 10 minutes apart belong together (`History:MergeWithinMinutes`), until another device changes something or you delete what you just edited. Creating, editing, ticking, moving to another group, pinning, renaming, hiding and deleting all count; the order of notes and groups, and collapsed entries, don't.

Selecting a dot shows the notes and groups it changed, added text in green and removed text in red.
- **Undo this change** takes back only what that version did and keeps later edits. What a later edit changed again can't be undone on its own; it says so, and the rest still can.
- **Restore this version** puts the note or group back as it was right after the version.
- **Restore note** and **Restore group** bring back something deleted, for as long as the server keeps the version with the delete (`History:KeepVersions`). A group gets its notes back too, except those that are in another group by then.

Each of them first asks what to take: the title, the body, the pin and the group of a note, or the name and the home page setting of a group. Only what differs is listed, and a preview shows the result. The result is a new change, which syncs and can itself be undone. On phones the buttons are icons; a long press shows their names.

Settings has a section for each topic, listed beside the open one, or on phones as the first page:
- **Groups:** add, rename, reorder and delete groups, and hide them from the home page.
- **Dashboards:** add, edit (the name, the columns and the rows), reorder and delete dashboards. A new size scales the layouts with it.
- **Sharing:** the notes you share, with whom and by which links, and the people whose invitations you ignore (see [Sharing notes](#sharing-notes)).
- **This device:** the card, continuous or dashboard view, the dashboard this device shows, the cards' width and height (the width is the least: cards widen to fill the row), and whether a click on a card opens the note or only its Edit button does. In the Android app also its server and the widgets' refresh.
- **Account:** the user name, the password, [two-factor authentication](#two-factor-authentication), the [passkeys](#passkeys) and the sessions, where a [lost device](#lost-devices-and-new-logins) is logged out.
- **Connected apps:** the AI apps that can use your notes, when the server allows them (see [Connecting an AI app](#connecting-an-ai-app)).
- **Sync:** the sync status, and the space the notes use on the device.
- **About:** the versions of the server and the app.

Admins also get the Admin page for users.

<p><a href="images/settings.png"><img src="images/settings.png" alt="The Account section of Settings" height="160"></a> <a href="images/settings-phone.png"><img src="images/settings-phone.png" alt="The sections of Settings on a phone" height="160"></a></p>

### Sharing notes

Open a note and press **Share**. The dialog has two tabs: people, and links.

<p><a href="images/settings-sharing.png"><img src="images/settings-sharing.png" alt="Everything you share, in Settings" height="100"></a> <a href="images/sharing-link-phone.png"><img src="images/sharing-link-phone.png" alt="The page of a link on a phone, with the button for the app" height="160"></a></p>

**With a person:** enter their user name. They get an invitation in the [bell](#notifications), and can accept it, decline it, or ignore you, which keeps further invitations of yours away from them.
- Once they accept, the note is among their notes too, tinted and with your name on it. What either of you changes in the title and the content shows on the other side.
- Each side has its own group, pin, order, collapsed entries, dashboard, slider values and history. In the history, the other person's changes show under their name.
- You choose whether they **can edit** or only **read**, and can change that later. The invitation can end after 1, 7 or 30 days, or after a time of your own; without an end it waits until you withdraw it.
- A user name that doesn't exist looks like someone who hasn't answered yet, and so does someone who ignores you. Otherwise anyone could try out who uses the server.

**When it ends,** nobody loses the note:
- When you stop sharing it, or delete it, the others keep it as it was. It turns orange, and they can **adopt** it as a note of their own, or delete it.
- When they delete it, yours stays, and a notification tells you.
- A received note can't be shared further until it is adopted.

**With a link** there are two kinds:

| | For users of this server | Public |
|---|---|---|
| Who can open it | Anyone with an account, after logging in | Anyone who has the link, without a login |
| What they get | The note itself, like with an invitation, to read or to edit | A page with only the note, as it is at that moment. They can collapse entries, move sliders and copy text; nothing is saved |
| What you see | Who accepted it | How often it was opened, and when last |

- A link can work **only once**, and can end like an invitation. A public one that works only once first asks, so that the preview in a chat app doesn't use it up.
- **Revoke** a link and it stops working at once. People who accepted a note with it keep it, until you stop sharing with them.
- **Anyone who has a public link can read the note** and pass the link on. The page doesn't say whose note it is.
- On a phone, the page of a link for users has a button that opens it in the [Android app](#the-android-app).

Settings → Sharing lists everything you share. The server's owner can turn public links off (`DISABLE_PUBLIC_SHARING`), and set how many people and links a note can have.

### Notifications

The bell in the top bar holds the notifications, the newest first; the red number says how many are unread.
- **Mark as read** (the check mark) takes the highlight away, **Dismiss** (the cross) deletes the notification. Dismissing an invitation declines it, so that asks first.
- What asks for an answer has its buttons in the notification, and says what will happen before it does it.
- Without a connection the bell shows the last known list, and the buttons wait until you are online.
- Notifications are deleted after 90 days (`Maintenance:KeepDeletedForDays`). Invitations stay until they are answered or end, and notifications about a login for a year.

They show only inside Notes; it doesn't send messages to your phone or computer.

### Two-factor authentication

It is off until a user turns it on for their own account, in Settings → Account:
1. **Turn on** asks for your password, then shows a QR code to scan with an authenticator app (any that supports time-based codes, such as Google Authenticator, Ente Auth or Aegis), and the same key as text for an app on the same device. The QR code is drawn in the browser; the key goes to no other service.
2. Enter the code that the app shows. You can also log out your other devices and connected AI apps here; otherwise they stay logged in.
3. Save the ten recovery codes: they are shown only once, and each works once in place of a code.

From then on:
- Logging in asks for a code after the password. Each code works once, and the code before and after the current one are accepted too, for a phone whose clock is a little off.
- The later prompts (for the Admin page and for connecting an AI app) ask for a code instead of the password, or for a [passkey](#passkeys). Changing the user name or password still needs the current password.
- Devices that are already logged in, the widgets and connected AI apps keep working without a code.
- **Turn off** and **New recovery codes** in Settings need the password and a code.

If you lose the authenticator app, log in with a recovery code, turn two-factor authentication off with another one, and turn it on again with the new app. Without recovery codes, an admin can turn it off for you on the Admin page (the shield with a key in your row). An only admin who lost both sets `RESET_TWO_FACTOR` to their user name in the container's environment, recreates the container, logs in with the password alone, and removes the variable again.

How the key is stored, and why encrypting the database matters for it, is in [Encrypting the database](#encrypting-the-database).

### Passkeys

A passkey lets you log in with what unlocks your phone or computer: a fingerprint, your face, or the PIN. Your device or password manager keeps the key and uses it only after you unlock it. The server stores only a public half, which is of no use to someone who steals it, and a fake site can't use your passkey, because it works only for the address it was made on.

**To add one,** open Settings → Account → **Add a passkey** and enter your password (and a code, with two-factor authentication). The device then asks where to keep it, such as Google Password Manager, Bitwarden or Windows Hello. One passkey is enough for every device that shares the password manager, for example for the Android app and the phone's browser.

**Log in with a passkey** is then a button on the login page, without typing a user name.
- With [two-factor authentication](#two-factor-authentication) on, the login still asks for a code afterwards. **Ask for a two-factor code after a passkey when logging in** in Settings turns that off, and needs the password and a code.
- The later prompts (for the Admin page and for connecting an AI app) have a **Use a passkey** button, which replaces the password or the code.
- The password stays: you need it to change it or the user name, to add a passkey, and to turn two-factor authentication on or off.
- Anyone who can unlock the device can use its passkeys, so someone who knows your phone's PIN can log in as you.

**Your other devices get a [notification](#notifications)** when a passkey is added. If it wasn't you, delete the passkey and change your password.

**Passkeys are deleted** with the bin next to them, and by these:
- a password reset by an admin or with `RESET_PASSWORD` deletes all of the user's;
- **Log it out** on the notification about a new device, and logging out a [lost device](#lost-devices-and-new-logins) with **Also delete the notes stored on it**, delete those that were added on that device.

Changing your own password keeps them. Your password manager may still offer a deleted passkey until you delete it there too.

**If there is no button,** the server has passkeys turned off, the page isn't opened over https by a name, the browser is too old, or the Android app is older than 1.7.0. If the app says that it can use passkeys only when your server can be reached from the internet, see [Passkeys on your server](#passkeys-on-your-server).

### Lost devices and new logins

**If you lose a device,** log it out in Settings → Account → Sessions, and tick **Also delete the notes stored on it**. The device is logged out at once, and stays in the list as "Waiting to be erased" until it has deleted its notes; your other devices then say so. **Stop waiting for this device** ends the wait, and leaves the notes on it. The [passkeys](#passkeys) that were added on the device are deleted at once.
- **A browser** deletes its notes the next time Notes is opened there with a connection.
- **The Android app** does it also without being opened, when a widget refreshes in the background. It resets itself completely, the server's address included, and its widgets show that they are signed out. This needs version 1.6.0 of the app, with a widget placed and the refresh turned on.
- **It can't reach everything:** a device that never goes online keeps its notes, and so does a browser where Notes wasn't opened for 30 days (`Auth:WebSessionDays`), because it has forgotten its login by then. The server waits for a year. Changes that the device hadn't synced are lost.

A password change logs out all other devices too, but doesn't delete anything on them.

**When someone logs in on a new device,** your other devices get a [notification](#notifications) with the browser or the phone's name, its address and the time, at once while Notes is open.
- **It was me** closes the notification on all your devices.
- **Log it out** ends that device's sessions, deletes the passkeys that it added, stops what it shared and offers to change your password. If the device logs in again, the notification comes back.
- The new device never sees the notification about itself, and can't close it for the others.
- A device counts as new when it doesn't have the cookie of an earlier login, so clearing the cookies or using a private window makes one. The first login of an account gives no notification.

### Connecting an AI app

An AI app that supports remote MCP servers ("connectors") can work with your notes. You add your Notes server to the app once; the app then opens a page of your server, where you choose what it may do. This needs a server that [allows it](#letting-users-connect-ai-apps): Settings then has a **Connected apps** section with the address and the client IDs to copy.

| App | How to connect |
|---|---|
| **Claude** (web, desktop, phone) | On [claude.ai/customize/connectors](https://claude.ai/customize/connectors): **Add** → **Add custom connector**, and enter `https://notes.example.com/mcp`. As the sign-in method choose OAuth with **your own OAuth client**, with the client ID `claude` and no secret. In Team and Enterprise plans an owner adds it once for the organization, and then everyone signs in to Notes with their own user. |
| **Claude Code** | `claude mcp add --transport http --client-id claude-code notes https://notes.example.com/mcp`, then `/mcp` in Claude Code to sign in. |
| **ChatGPT** | On [chatgpt.com/plugins](https://chatgpt.com/plugins): **+** → **Add custom MCP server**, with the address above and the client ID `chatgpt`. Needs a Business, Enterprise or Edu plan. Not tested yet: OpenAI's help doesn't say where to enter a client ID. |
| **A self-hosted AI app or a script** | **Create access token** in Settings → Connected apps, and enter the token in the app as a Bearer token or API key, or send it as the header `Authorization: Bearer notes_…`. Apps with OAuth can also sign in like the ones above, once the server's owner has [added them](#letting-users-connect-ai-apps). |

An AI app with several users should use OAuth: with one token, everyone there would work in the notes of the token's owner.

**What it may do** is chosen when connecting:

| Level | Allows |
|---|---|
| Read only | searching and reading notes |
| Read and edit | also creating, editing, ticking, moving, pinning and reordering notes |
| Full | also deleting notes, seeing the history of notes and groups and restoring from it, and creating, changing and deleting groups |
| Custom | any selection of these actions |

- For each group, the app has the access chosen above, can only read, or has no access. Notes without access are invisible to it, as if they didn't exist, and so are the versions from when a note was in such a group. Notes without a group, and groups you create later, have a setting of their own.
- It never gets to your account, password, sessions or the Admin page.
- Connecting an app and changing its access ask for your password (or a passkey or two-factor code), unless you entered it in the last 10 minutes.
- **Edit** in Settings changes the access, which applies at once; **Disconnect** ends it at once. Changing your password and "Log out everywhere" disconnect every app, and an app that isn't used for 180 days is disconnected too.
- Its edits show in History under the name you gave the connection. A note or group it deleted can be restored there like any other.

**Before you connect one:** the AI reads your notes to answer you, so what it reads goes to the company that runs it and is handled under its terms. With a model on your own hardware, it stays with you. An AI can also make mistakes, or be misled by text in a note that came from someone else. Give it no more access than it needs, and leave out the groups that it shouldn't see.

### Text formatting

Formats are tags in a note's text or in a checklist entry: `${name}` opens one and `${/name}` closes it. The tags are ordinary text, so every device and the server keep them as typed.

| Short | Full | Value | Effect |
|---|---|---|---|
| `b` | `bold` | | **bold** |
| `i` | `italic` | | *italic* |
| `u` | `underline` | | underlined |
| `c` | `color` | a colour name | coloured text |
| `s` | `size` | `0`–`4` | 0.8×, 1×, 1.25×, 1.5× or 2× the normal size |
| `pow` | `power` | | superscript |
| `sub` | `subscript` | | subscript |
| `code` | | | code, shown as typed |
| `l` | `link` | a web address | a link (see [Links](#links)) |

- A value follows a colon or an equals sign: `${c:red}warning${/c}`, `${size=3}Title${/size}`. Short and full names can be mixed (`${color:red}…${/c}`), and case doesn't matter.
- The colours are red, orange, yellow, green, teal, blue, purple, pink, brown and grey, each with a shade for the light and the dark theme.
- Formats may span lines and overlap, and the same format nests: the innermost colour or size wins.
- `${code}` shows everything up to the next `${/code}` as typed, tags included. With both tags alone on their lines it is a code block, with a Copy button.
- A line of three or more hyphens and nothing else (`---`) is drawn as a separator line.
- A tag that has no partner or isn't valid is shown as typed. Titles are never formatted.

#### Links

```
https://example.com/test?key=value
${l:https://example.com/a/very/long/address}the shop's ${b}opening hours${/b}${/l}
```

- An address that starts with `http://` or `https://` is a link by itself. The punctuation after it isn't part of it, nor is a closing bracket that it didn't open.
- `${l:address}text${/l}` (or `${link:…}`) shows the text, and opens the address. The text may hold formats and span lines, but no slider, calculation, code block or other link.
- The editor's **Link** button makes one from the selected text, and changes or removes the one the caret is in. It adds a missing `https://`.
- Links work on the cards, in the editor's preview and in the labels of sliders. The editor's text fields, titles, code and the History page show them as text.
- A click always opens a new tab, never the page you are on. The Android app and its widgets open the phone's browser, or the app you gave a site to, also for links to your own Notes server.
- **Where a link goes** is shown by hovering over it, or by holding it on a phone. The widgets show the site after the text instead: "My bank (example.com)".
- **A text that names another site** is replaced by "the link's text names another site", and can't be clicked. For `https://shop.example.com/…` the text may name `shop.example.com` or the domain above it, `example.com`, but not `example.org` or `other.example.com`. File names such as `report.pdf` are fine, but `readme.md` and `backup.zip` count as sites, because `.md` and `.zip` are real domain endings.
- Only plain web addresses are links: no other schemes (`javascript:`, `file:`…), and no addresses with a user name, such as `https://bank.com@example.org`, which look like another site.
- The opened site gets nothing from Notes: not your login (browsers send that only to your Notes server), and not the address of the page the link was on.

#### Sliders and calculations

A slider sets a number, and calculations in the same note use it. A recipe for 5 servings that scales:

```
${slider:x/1/5/10/0.25}Servings${/slider}
${calc:200/5*x} g flour
${calc:4.7/5*x} dl water
```

- `${slider:name/min/default/max}` or `${slider:name/min/default/max/step}` draws a slider across the whole width, on a line of its own, with − and + buttons (to the next step), a field to type any value in the range, and a button that resets it to the default. The step is 1 unless given. An optional `${/slider}` ends the slider's label: the text between the tags, shown above it.
- A name is ASCII letters, digits and `_`, starting with a letter, and case doesn't matter. The numbers use a decimal point and may be negative. A slider is shown as typed when its minimum isn't below its maximum, its default isn't between them, or its step isn't above zero.
- `${calc:formula}` (or `${calculate:…}`) shows the formula's result, with at most 2 decimals, in the language's number format (`4.7` in English, `4,7` in Hungarian). A formula has numbers with a decimal point, the note's slider names, `+ - * / ^`, parentheses, and the functions `round(x)` or `round(x, digits)`, `floor`, `ceil`, `abs`, `min` and `max`, whose arguments are separated by commas. Spaces don't matter.
- A formula that can't be calculated (a division by zero, an unknown name) shows "calculation error", or the text before an optional `${/calc}`: `${calc:x/y}n/a${/calc}`.
- Calculations use the sliders anywhere in the note: in the text, or in any entry of a checklist. Sliders of the same name share one value, with the first one's range and default.
- The tags stay on one line. A slider's label may hold formats and calculations: `${slider:x/1/5/10}${calc:x} servings${/slider}` shows the slider's value before the label. A calculation's fallback is shown as typed, tags included. A checklist entry that is only a slider has no checkbox.
- The editor's **Slider** button (next to Code) opens a slider creator with fields for the label, the name and the numbers, and a preview. It puts the slider on a line of its own at the caret; text selected on one line becomes its label.
- A slider's value is kept on the device until you change it again, reset it or log out, so each device can scale differently. Editing the note keeps it, moved into the new range if it falls outside.
- The Android widgets show no sliders, and their calculations use each slider's default.

The editor's Help button shows all of this with examples.

## The Android app

The app needs Android 15 or later. Each `android-v*` release tag builds a signed APK, `notes-<version>.apk`, attached to the GitHub Release; install it from there (Android asks once to allow installing apps from the browser or file manager you use).

<p><a href="images/android-app.png"><img src="images/android-app.png" alt="The Android app" height="160"></a></p>

- **Server:** on its first start the app asks for the address of your Notes server, and checks that a Notes server answers there. To use another one later, open the app's Settings (Settings → This device → Change server, or Settings on the error screen). Plain HTTP is accepted only for `localhost`. A build can set a server to open without asking (`NotesServerUrl`, see [DEVELOPMENT.md](DEVELOPMENT.md#android-releases)).
- **Local network:** on Android 17, when the server's name resolves to an address on the local network, the app asks for the "local network" permission. Without it the server can't be reached at home.
- **Passkeys:** the app can log in with a fingerprint, face or screen lock when the server can be reached from the internet (see [Passkeys](#passkeys)). This needs version 1.7.0 of the app, and a current Android System WebView.
- **Sharing links** open in the phone's browser first, because Android gives a web address only to an app that was built for that site, and this one works with any server. The page has the button **Open in the Notes app**, which shows the same note in the app, where you are logged in already. This needs version 1.8.0 of the app, with the server of the link set in it. If nothing happens in the small browser of a chat app, choose "Open in browser" in its menu.
- **Widgets:** add *All notes* (the notes of the home page), *Group* or *Note* from the launcher's widget list; the last two ask which group or note to show and can be changed later. They show formats, pins and collapsed entries as the app does, and calculations with the sliders' defaults (without the sliders), but can't be edited: a tap opens the note, or the link in the tapped line (a line with several links has a row for each under it). They update at once when the app changes something, and otherwise refresh in the background (every 30 minutes by default; Settings → This device changes it or turns it off). The refresh button on a widget refreshes it now.
- **Updates:** when the app opens (at most every 6 hours) it looks for a newer `android-v*` release and offers to install it. The first update asks to allow "Install unknown apps" for Notes, and Android may ask for a confirmation. The updater needs a GitHub token built into the APK (see [DEVELOPMENT.md](DEVELOPMENT.md#android-releases)); builds without one don't update themselves.

## Versions

The server and web app share one version (`v1.5.0` tags); the Android app has its own (`android-v1.4.1` tags), because it only changes when its native side does. [CHANGELOG.md](CHANGELOG.md) lists what each release changed.

## Development

- [DEVELOPMENT.md](DEVELOPMENT.md): setting up, running, testing and releasing.
- [ARCHITECTURE.md](ARCHITECTURE.md): how the pieces work, including the sync protocol and the Android app.

## AI notice

This software was written by [Claude](https://www.anthropic.com/claude), Anthropic's AI model, using [Claude Code](https://www.anthropic.com/claude-code). That covers the code, the tests and the documentation, including the screenshots. The project's owner set the requirements, made the design decisions, and tested and released it.

## License

[MIT](LICENSE)
