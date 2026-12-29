# Notes

A self-hosted, multi-user notes service: plain-text and nested-checklist notes that work offline in the browser and on Android, with home-screen widgets.

**[Read the documentation](https://pegoth.github.io/Notes/)**, or [browse it here](#documentation).

> [!WARNING]
> The code was written by Claude, an AI model, under the owner's direction (see [AI notice](#ai-notice)). Back up the database often (see [Updating and backing up](docs/guide/server.md#updating-and-backing-up)).
>
> **Don't store overly sensitive information in your notes.** The server isn't designed to be especially secure: by default, notes are stored as plain text in its database. An optional key [encrypts the database file](docs/guide/server.md#encrypting-the-database), which protects a stolen copy of it, but there is no end-to-end encryption: the server reads the notes, and so can whoever runs it.

- **Server:** an ASP.NET Core API (.NET 11) with a SQLite database, shipped as one Docker image that also serves the web app.
- **Web app:** a Vue 3 + Vuetify progressive web app. It keeps a local copy of your notes, works offline and syncs when it can.
- **Android app:** a thin WebView shell around the web app, with three native home-screen widgets and its own update check.

<p><a href="docs/public/images/notes-cards.png"><img src="docs/public/images/notes-cards.png" alt="The notes in the card view" height="260"></a> <a href="docs/public/images/notes-phone.png"><img src="docs/public/images/notes-phone.png" alt="The notes on a phone" height="260"></a> <a href="docs/public/images/menu-phone.png"><img src="docs/public/images/menu-phone.png" alt="The menu on a phone" height="260"></a> <a href="docs/public/images/login-phone.png"><img src="docs/public/images/login-phone.png" alt="The login page on a phone" height="260"></a></p>

## Features

- **Two kinds of notes:** plain text, and checklists with nested entries.
- **Organising:** groups, pinned notes, a manual order, dashboards where you place the notes yourself, and a filter that forgives typing errors.
- **Text formatting:** colours, sizes, code, links, tables that calculate, tick boxes, and sliders whose calculations scale a recipe.
- **Local first:** every edit is saved on the device at once. The app works without a network, edits from several devices are merged, and a change shows on the other open devices about two seconds later.
- **Sharing:** with other users of your server, to read or to edit, or with anyone through a public link.
- **History:** every change is kept in versions. A single one can be undone, and a deleted note brought back.
- **Accounts:** several users, two-factor authentication, passkeys, and logging out a lost device together with its notes.
- **Your own AI:** users can connect Claude, ChatGPT or a self-hosted AI app to their notes, within the access they give it. Off until the server's owner turns it on.
- **Android widgets:** all notes, one group, or a single note.

[Features](docs/guide/features.md) shows all of them with pictures.

## Quick start

```sh
docker run -d --name notes \
  -v /srv/notes:/data \
  -e DEFAULT_USER=admin \
  -e DEFAULT_PASS='choose-a-password' \
  -e DATABASE_KEY='a long random passphrase' \
  -p 8080:8080 \
  ghcr.io/pegoth/notes:latest
```

The container's user (1654) must be able to write `/srv/notes`, and the server needs a reverse proxy with HTTPS in front of it, because the login works only over HTTPS. [Running the server](docs/guide/server.md) has the details. The Android app is the APK in the newest [`android-v*` release](https://github.com/Pegoth/Notes/releases) (see [The Android app](docs/guide/android-app.md)).

## Documentation

- **Guide:** [Features](docs/guide/features.md), [Running the server](docs/guide/server.md), [Configuration](docs/guide/configuration.md), [The web app](docs/guide/web-app.md), [Text formatting](docs/guide/text-formatting.md), [Sharing notes](docs/guide/sharing.md), [The Android app](docs/guide/android-app.md), [Account security](docs/guide/account-security.md), [Connecting an AI app](docs/guide/ai-apps.md)
- **Development:** [Setting up](docs/development/setup.md), [Tests](docs/development/tests.md), [Conventions](docs/development/conventions.md), [Documentation](docs/development/documentation.md), [Android development](docs/development/android.md), [Releases](docs/development/releases.md)
- **Architecture:** [Overview](docs/architecture/overview.md), which lists a page for each area
- **[Changelog](docs/changelog.md):** what each release changed. The server and web app share one version (`v1.5.0` tags); the Android app has its own (`android-v1.4.1` tags), because it only changes when its native side does.

## AI notice

This software was written by [Claude](https://www.anthropic.com/claude), Anthropic's AI model, using [Claude Code](https://www.anthropic.com/claude-code). That covers the code, the tests and the documentation, including the screenshots. The project's owner set the requirements, made the design decisions, and tested and released it.

## License

[MIT](LICENSE)
