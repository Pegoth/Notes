# Running the server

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
- Database migrations run automatically at startup, after a [backup of the database](#the-backup-before-an-update).
- All settings are listed in [Configuration](configuration.md).

## Behind a reverse proxy

- Proxy everything on the site to `http://<container>:8080`. The proxy should send `X-Forwarded-For`, `X-Forwarded-Proto` and `Host` (SWAG's standard `proxy.conf` does).
- Tell the app which proxy to trust, so rate limits and the session list see the real client addresses instead of the proxy's: set `ForwardedHeaders__KnownIPNetworks__0` to the proxy's Docker network (for example `172.18.0.0/16`, from `docker network inspect <network>`) or `ForwardedHeaders__KnownProxies__0` to its address.
- [Passkeys](account-security.md#passkeys) need two things from the proxy: the site's own host name in `Host`, because a passkey belongs to it, and for the Android app `/.well-known/assetlinks.json`, passed on like the rest of the site (see [Passkeys on your server](#passkeys-on-your-server)).
- Every open page keeps a connection open (`/api/Sync/Events`), over which it learns of changes at once. nginx needs no setting for it: the app asks it not to hold the messages back (`X-Accel-Buffering: no`), and repeats itself every 25 seconds so that the connection isn't cut. Another proxy must not buffer this address. If changes made on one device take up to a minute to show on another open one, the proxy holds the messages back.
- Don't put a single sign-on layer (Authelia, Authentik) in front of the site: the app has its own login, and an SSO redirect breaks the API, the offline app and the widgets.
- Check with `curl -I https://notes.example.com/` that no security header is sent twice. The app sets `X-Content-Type-Options`, `Referrer-Policy` and `Content-Security-Policy` (which allows only files of the app itself), and some proxy configurations add their own.

## Passkeys on your server

Users can add [passkeys](account-security.md#passkeys) without any setup, as long as they open the server over https by a name rather than an IP address.
- **In the Android app** they also need a server that Google can reach from the internet. Google's servers read `https://<your server>/.well-known/assetlinks.json`, a small public file that names the Notes app and the certificate it is signed with, before Android lets the app use the site's passkeys. A server that is only reachable at home can use passkeys in browsers, but not in the app. Right after the file is there for the first time, a password manager may still say that passkeys aren't supported: try again a little later.
- To check the file, open that address from outside your network: it has to show a short JSON text with `link.pegoth.notes`. A reverse proxy that answers `/.well-known/` itself should keep only `/.well-known/acme-challenge/`. Google remembers a failed read for about 10 minutes.
- **If the server's name changes,** the old passkeys no longer work, because they belong to the name. Everyone then logs in with the password, and adds them again.
- **To turn passkeys off,** set `DISABLE_PASSKEYS=true`. The login button, the card in Settings and the file for Google are then gone. Passkeys that were already added stay in the database, and work again once the variable is removed.
- If you build and sign the Android app yourself, add the SHA-256 fingerprint of your certificate as `Passkeys__AndroidCertificates__0`.

## Letting users connect AI apps

Users can [connect their own AI apps](ai-apps.md) once these two are set:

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

## Encrypting the database

Set `DATABASE_KEY` to encrypt `notes.db` (and its WAL file) with SQLite3 Multiple Ciphers in the SQLCipher 4 format.

- A new database is created encrypted. An existing plain database is encrypted in place on the first start with a key: it is copied to `notes.db.plain-backup` first, checked after the conversion, and the copy is deleted only when the check passes.
- A wrong or missing key stops the server at startup with "wrong or missing DATABASE_KEY", and leaves the file alone.
- **Back up the key apart from the data.** Without it the database can't be opened.
- DB Browser for SQLite (its SQLCipher edition, with the SQLCipher 4 defaults) and the `sqlcipher` command line open the file with the key.
- The [backups before updates](#the-backup-before-an-update) are encrypted like the database. Those made before you set the key stay readable without it: the log names them when the database is encrypted, so you can delete them.
- The key protects a stolen database file or backup. It doesn't protect against someone who controls the running server or can read the container's environment.
- Without a key, the file holds everything readable: the notes, and the two-factor keys of the users who turned [two-factor authentication](account-security.md#two-factor-authentication) on. The server needs those keys to check codes, so it can't store only a hash of them, as it does with passwords, session tokens and recovery codes. Someone with an unencrypted file or backup can make valid codes, and then only the password protects the account.

## Forgotten passwords

An admin can set a new password for another user on the Admin page. An only admin who forgot their own uses the container's environment:
1. Set `RESET_PASSWORD` to the user name and `DEFAULT_PASS` to a new password of 8 to 256 characters, and recreate the container.
2. Log in with that password, change it in Settings, and remove `RESET_PASSWORD`. The server's log says what it did, or why it did nothing.

Like a reset by an admin, it logs the user out everywhere, deletes their [passkeys](account-security.md#passkeys) and leaves [two-factor authentication](account-security.md#two-factor-authentication) on. The same reset runs only once, so a forgotten `RESET_PASSWORD` doesn't undo a later password change; to repeat it with the same password, start the server without the variable first.

An only admin who still has a passkey can do without the variable: log in with it, add a second admin on the Admin page, log in as that one, and reset the first one's password from there.

## Updating and backing up

- **Update:** pull the new image and recreate the container. The data in `/data` stays, and migrations run at startup.
- **Back up** the whole `/data` folder (`notes.db` and its `-wal` and `-shm` files) while the container is stopped, and keep `DATABASE_KEY` somewhere else.

### The backup before an update

When a new version has to change the database, the server first copies it into the folder `backup` next to it. The copy is named after the last migration that the database had, such as `/data/backup/notes.db.20261223172904_Sharing.bak`.
- **If the update fails,** the server puts the copy back by itself and stops. The log says what went wrong, and the version you had before works again.
- **If the copy can't be made,** the server stops before it changes anything, for example when the disk is full (a copy needs as much space as the database) or another program has the database open.
- **The newest 2 copies stay.** `Backup__Keep` sets another number, `-1` keeps them all, and `0` turns the copies off; a failed update then can't be undone.
- **It doesn't replace your own backups:** the copies are on the same disk, and are made only when an update changes the database. A note that you delete stays in the older copies until they are deleted.

**To go back to the version before an update:**
1. Stop the container.
2. In `/data`, delete `notes.db`, and `notes.db-wal` and `notes.db-shm` if they are there. An old `-wal` would damage the database that you put in its place.
3. Copy the backup from `/data/backup` to `/data/notes.db`. The container's user must be able to write it.
4. Start the image of the old version, such as `ghcr.io/pegoth/notes:1.18.3`, with the same `DATABASE_KEY`.

Everything that was changed since the update is lost, on the devices too: they take over what the server has.
