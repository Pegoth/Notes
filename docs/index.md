---
layout: home

hero:
  name: Notes
  text: Notes and checklists on your own server
  tagline: Works offline in the browser and on Android, with home-screen widgets
  image:
    src: /logo.svg
    alt: The icon of Notes
  actions:
    - theme: brand
      text: Features
      link: /guide/features
    - theme: alt
      text: Run the server
      link: /guide/server
    - theme: alt
      text: GitHub
      link: https://github.com/Pegoth/Notes

features:
  - title: Text and checklists
    details: Checklists have nested entries that can be ticked, collapsed and dragged. A note can be turned into the other kind and back.
    link: /guide/features#two-kinds-of-notes
  - title: Local first
    details: Every edit is saved on the device at once. The app keeps working without a network, and edits from several devices are merged.
    link: /guide/features#local-first
  - title: Live on all open devices
    details: A change made on one device shows on the others about two seconds later, also in a note that is open in the editor.
    link: /guide/features#live-on-all-open-devices
  - title: Sharing
    details: Share a note with other users of your server, to read or to edit, or with anyone through a public link.
    link: /guide/sharing
  - title: History
    details: Every change is kept in versions. Undo a single one, or bring back an earlier state or a deleted note.
    link: /guide/web-app#history
  - title: Formats, tables and calculations
    details: Colours, sizes, code and links, tables that are edited as a grid and calculate, and sliders that scale a recipe.
    link: /guide/text-formatting
  - title: Accounts for everyone
    details: Several users, each with their own notes, two-factor authentication and passkeys. A lost device can be told to delete its notes.
    link: /guide/account-security
  - title: Android app and widgets
    details: The same app, with three home-screen widgets and its own update check.
    link: /guide/android-app
  - title: Your own AI
    details: Connect Claude, ChatGPT or a self-hosted AI app to your notes, within the access you give it. Off until the server's owner turns it on.
    link: /guide/ai-apps
---

## What it looks like

<p><a href="public/images/notes-cards.png"><img src="public/images/notes-cards.png" alt="The notes in the card view" height="260"></a> <a href="public/images/notes-phone.png"><img src="public/images/notes-phone.png" alt="The notes on a phone" height="260"></a> <a href="public/images/menu-phone.png"><img src="public/images/menu-phone.png" alt="The menu on a phone" height="260"></a> <a href="public/images/login-phone.png"><img src="public/images/login-phone.png" alt="The login page on a phone" height="260"></a></p>

## Before you use it

> [!WARNING]
> The code was written by Claude, an AI model, under the owner's direction. Back up the database often (see [Updating and backing up](guide/server.md#updating-and-backing-up)).
>
> **Don't store overly sensitive information in your notes.** The server isn't designed to be especially secure: by default, notes are stored as plain text in its database. An optional key [encrypts the database file](guide/server.md#encrypting-the-database), which protects a stolen copy of it, but there is no end-to-end encryption: the server reads the notes, and so can whoever runs it.
