# Architecture

How Notes works: the server, the web app, the text format and the Android app. [Setting up](../development/setup.md) covers building and running it.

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
- **No AI inside.** Users can connect an AI app of their own, which works through the server's MCP endpoint as one more device (see [AI apps](ai-apps.md)).

## Pages

| Page | What it covers |
|---|---|
| [Server](server.md) | The projects, the startup and the request pipeline, the data model, the protocol version, errors, the API's routes, maintenance, migrations with their backups, and database encryption. |
| [Sessions and authentication](authentication.md) | Sessions, the login and its lockout, login notices, erasing a lost device, two-factor authentication, passkeys, and what ends which sessions. |
| [Sync](sync.md) | Pull, push and live events, the device's own database, the sync engine, the merge rules, and the order of notes. |
| [Sharing](sharing.md) | Notes shared between users, and links to notes. |
| [History](history.md) | How versions are recorded, downloaded and shown, and how restoring works. |
| [AI apps](ai-apps.md) | Connections, the sign-in with OAuth, permissions, and the MCP tools. |
| [Web client](web-client.md) | The structure, API calls, the notes page with its editor and dashboard, the checklist editor, Settings, and the PWA. |
| [Text formatting](text-formatting.md) | The two parsers, links, tick boxes, tables, sliders and calculations, and how they are shown and edited. |
| [Android app](android-app.md) | The WebView shell, its bridge to the page, the widgets and their refresh, and the self-update. |
