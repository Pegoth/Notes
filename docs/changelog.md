# Changelog

The server and the web app share one version, released with `v*` tags (the Docker image). The Android app has its own, released with `android-v*` tags (the APK). Each entry says which of them it covers.

Changes that aren't released yet are listed under Unreleased; a release turns them into its entry.

## Unreleased

## Android app 1.11.2 (2026-12-30)

- **Added:** the widgets draw tables with borders, the background of the headers, stripes and really merged cells, as wide as in the web app. Until now a table was only text whose columns were lined up. Long texts wrap in tables with the option `wrap`, and are cut in the others.
- **Added:** a tap on a table's cell with a link opens it, when the cell shows all of it.

## 1.25.1: server and web app (2026-12-29)

- **Added: a header column in tables.** Two pipes after the first cell of the first row (`a || b | c`) make the first column a header, with or without a header row. The bar above the table has a button for it, and `sum(left)` leaves the column out.
- **Added: merged cells in tables.** A cell that is only `<` is merged with the one on its left, and one that is only `^` with the one above. The bar has buttons to merge with the cell to the right or below, and to split a cell. A merged cell counts once in sums, and rows that it joins stay together when the table is sorted. Update the Android app too: widgets of an older one show an empty column for `||`, and the marks as typed.
- **Changed:** `||` after the first cell of a table's first row was an empty cell until now. It needs a space for that: `a | | c`. A cell with only `<` or `^` needs a backslash (`\<`).
- **Changed:** the instructions for AI apps include the header column and merged cells.
- **Changed:** the Table button and "Edit as text" switch all tables of the note to text, and they stay text until you switch them back, also when the note is opened again. Until now only the one table changed, and it became a grid again as soon as the caret left it.

## Android app 1.11.1 (2026-12-29)

- **Added:** the widgets show the header column of a table in bold, and merged cells with the room of all their columns.

## 1.25.0: server and web app (2026-12-29)

- **Added: tables.** Lines between `${table}` and `${/table}`, with `|` between the cells, are a table. Options in the tag set its look (`grid`, `rows`, `stripes`), whether it takes up the `full` width (the default) or only what its cells need (`fit`), whether long texts `scroll` or `wrap`, and whether a click on a header sorts it (`sortable`); colons in the line below the header align the columns. In the editor a table is a grid between the lines, and the format bar's new Table button makes one of the selected lines or an empty one, and in a table switches between the grid and its text. "Table editor" in Settings, This device, sets how a device edits them: inline, in a dialog, or only as text; checklists use the dialog instead of the inline one.
- **Added: tick boxes in texts.** `[ ]` and `[x]` anywhere in a text, a checklist entry or a table are tick boxes that can be clicked on the card. Those in your existing notes become tick boxes too; `\[ \]` shows the characters themselves.
- **Added: calculations in tables**, with the other cells: `${calc:[Qty]*[Price]}`, `${calc:sum(above)}`. New functions are `sum`, `avg` and `count`. A decimal comma in a cell is read as one, so `1,234` is a bit more than one.
- **Added: a number format for calculations**, after a second colon: `${calc:x/3:0.00}`, `${calc:x*1000:#,##0}`.
- **Added:** the formatting help starts with a list of all commands, which go to their explanation.
- **Changed:** changes made on two devices at the same time merge in smaller pieces: tables by cell, and tick boxes on their own. Until now ticking two neighbouring lines made a conflict copy.
- **Changed:** Undo goes back through the text and the tables of a note alike, once the note has a table.
- **Changed:** the instructions for AI apps include tables, tick boxes and number formats.

## Android app 1.11.0 (2026-12-29)

- **Added:** the widgets show tables, with their columns lined up, tick boxes in texts, and calculations in their number format. Long texts in a table are cut, and the last columns are left out where the widget is too narrow.
- **Changed:** a widget is drawn again when it is resized.

## 1.24.0: server and web app (2026-12-29)

- **Changed** (web app): the titles and texts of notes are in a monospace font, Roboto Mono, on the cards, in the editor, on the History page and in shared links, so columns line up. Code has the size of the text around it now. Menus, buttons and settings keep their font.
- **Fixed** (web app): a long title of a note wraps on its card and on the History page. It was cut at the card's edge, together with the pin.

## Android app 1.10.0 (2026-12-29)

- **Changed:** the widgets are in a monospace font, as the notes in the web app are since 1.24.0. It is the phone's own, because Android doesn't let a widget bring one. Bold code now shows bold.

## 1.23.1: server and web app (2026-12-28)

- **Fixed** (web app): the icon is now also at `/favicon.ico`, where dashboards and bookmark managers look for it. Until now that address answered 404.

## 1.23.0: server and web app (2026-12-27)

- **Changed** (web app): in the Android app 1.9.0, the widgets follow the Notes view in Settings, This device, which says so there. Nothing changes in browsers.

## Android app 1.9.0 (2026-12-27)

- **Changed:** the notes in the All notes and Group widgets have a border, like the cards of the app.
- **Changed:** these widgets follow the Notes view in Settings, This device. In the Continuous view they show whole notes, however long; in the Card and Dashboard views they show the start of longer notes, as before. This needs server 1.23.0.
- **Changed:** the Note widget no longer stops after 500 lines or entries. Android limits how much widgets can show together, so only a very large amount of text still ends with "More in the app…".

## 1.22.1: server and web app (2026-12-27)

- **Changed** (web app): the format bar's indent buttons changed places, and are called Increase Indent and Decrease Indent in English.
- **Fixed** (web app): moving or resizing a note on a dashboard no longer selects the text of the notes under the pointer.

## 1.22.0: server and web app (2026-12-26)

- **Added** (web app): the format bar has Indent and Outdent buttons, on the PC and on phones. In a checklist they move the entry one level in or out, so a phone, whose keyboard has no Tab, makes sub-entries without switching to moving. In a text they put two spaces at the start of the line, or of every selected line, and take them away again.
- **Changed** (web app): where the format bar's buttons don't all fit, as on most phones, the formats are in two menus, Text formatting (bold, italic, underline, colour, size, superscript, subscript) and Special (code, link, slider). The indent buttons, the preview and the help are always in the bar.

## 1.21.0: server and web app (2026-12-26)

- **Ticked entries move to the bottom** (web app): a new setting in Settings, This device, off at first. An entry ticked on that device then moves below the other entries of its level, to the end of the list or only to the next separator (`---`), and goes back above the ticked ones when it is unticked. It waits 2 seconds first, so an entry ticked by accident can be unticked before it goes away; the wait can be changed, or turned off with 0. The entry really moves in the note, so all devices show it in its new place.

## 1.20.0: server and web app (2026-12-25)

- **Fixed** (server): "Log it out" on a login notification, and logging out a lost device with "Also delete the notes stored on it", now also disconnect the AI apps and access tokens that were connected on that device. Until now, someone who got into an account and connected an app kept reading the notes with it. Apps that were connected before this update have no device stored and stay: look through them in Settings, Connected apps.
- **Added** (server and web app): when an AI app is connected or an access token is created, your other devices get a notification with the app's name and the device. "Disconnect" ends its access, and offers to change your password.
- **Before updating:** open pages update themselves (the sync protocol is now 8).

## 1.19.0: server and web app (2026-12-24)

- **Added** (server): before an update changes the database, the server copies it to the folder `backup` next to it, and puts the copy back if the update fails. The newest 2 copies stay; `Backup:Keep` sets how many (see [The backup before an update](guide/server.md#the-backup-before-an-update)).
- **Fixed** (server): a server that was killed during an update of the database starts again, instead of waiting forever for the lock it left there.

## 1.18.3: server and web app (2026-12-23)

- **Changed** (web app): on the page of a public link, the border goes around the note itself, which is centred and has a limited width, instead of around the whole page.

## 1.18.2: server and web app (2026-12-23)

- **Fixed** (web app): with some ad blockers, the Share button of a shared note had no icon, and the Share dialog and Settings, Sharing didn't list the people a note is shared with.
- **Changed** (web app): the page of a public link shows the note with a border, and has switches for the language and the theme at the top right. The choice is kept in the visitor's browser.

## 1.18.1: server and web app (2026-12-23)

- **Fixed** (web app): after an update of the server, a second tab that was in the background now updates itself too, instead of asking for a reload.
- **Changed** (web app): a click outside an open menu of the top bar (notifications, language, user) only closes it, instead of also opening the note under it.
- **Changed** (web app): "Log it out" on a login notification and "Stop ignoring" in Settings, Sharing now ask first, because they can't easily be undone.

## 1.18.0: server and web app (2026-12-23)

- **Sharing notes** (server and web app): share a note with another user of your server by their user name, with the Share button in the note. They can accept, decline or ignore it, and from then on both of you see the same title and content, whoever changes it. You choose whether they can edit or only read, and can change that or stop sharing at any time. A received note is tinted and says who it is from; group, pin and order stay with each side, and so does the history, where changes of the other person show under their name. When a note is deleted or no longer shared, the other one keeps theirs and can adopt it. Settings, Sharing lists everything you share, and the people you ignore. `Sharing:MaxPeoplePerNote` limits how many people a note can be shared with (20).
- **Links to notes** (server and web app): the Share dialog also makes links. One for users of your server lets whoever opens it accept the note, like an invitation. A public one shows only the note, to anyone and without a login: read only, on the whole screen, as the note is at that moment. A link can work only once, can end after a time you choose, and can be revoked at any time; you see how often a public one was opened. `DISABLE_PUBLIC_SHARING=true` turns public links off for the whole server, and `Sharing:MaxLinksPerNote` limits the links of a note (20).
- **Sharing links in the Android app** (web app): the page of a link has a button that opens it in the app (from 1.8.0), where you are logged in already.
- **Notifications** (server and web app): a bell in the top bar shows what the banner above the pages showed before (new logins, new passkeys, erased devices), with the number of unread ones. Each can be marked as read or dismissed, on all of your devices at once, except a login or passkey notice on a device newer than it: that device only changes it for itself.
- **Before updating:** open pages update themselves (the sync protocol is now 7), and every device downloads its notes once again.
- **Changed** (web app): the language choice in the top bar is an icon, with the letters of the current language on it.
- **Fixed** (web app): a text with thousands of unclosed format tags could hold up the page for a second or more.

## Android app 1.8.0 (2026-12-23)

- **Sharing links:** the page of a sharing link has a button that opens it in the app, where you are logged in already. The app opens the links of its own server. Needs server 1.18.0.
- **Fixed:** a text with thousands of unclosed format tags could hold up the widgets for a second or more.

## 1.17.0: server and web app (2026-12-23)

- **Live updates** (server and web app): while Notes is open on several devices, a change made on one shows on the others at once instead of within a minute. Logging out or erasing a device that has Notes open works at once too. A reverse proxy must not hold back `/api/Sync/Events`; nginx needs no setting for it.
- **Live updates in the open editor** (web app): a change from another device also shows in the note you have open, once you stop typing for a second, and the caret keeps its place. When both changed the same lines of a text, the other version waits until you close the note, as before. A note deleted on another device closes with a message.
- **The pause before a change is sent** (server) is the new setting `Sync:SendAfterMilliseconds` (`Sync__SendAfterMilliseconds` as an environment variable): 1500 by default as before, and from 250 to 60000.
- **Changed** (web app): the sync icon no longer flickers with every short sync.

## 1.16.1: server and web app (2026-12-22)

- **Changed** (web app): the two buttons of the login page have the same width and stand under each other.

## 1.16.0: server and web app (2026-12-22)

- **Passkeys** (server and web app): log in with a fingerprint, face or screen lock instead of the password, in browsers and in the Android app (from 1.7.0), and use the same on the Admin page and for connecting AI apps. Passkeys are added in Settings, Account, with the password. With two-factor authentication on, the login still asks for a code, unless you turn that off there. Your other devices show a notice about a new passkey. In the Android app they need a server that can be reached from the internet, because Google reads the new file `/.well-known/assetlinks.json` from it.
- **Passkeys can be turned off** (server) for everyone with the environment variable `DISABLE_PASSKEYS=true`. `Passkeys:AndroidCertificates` accepts your own builds of the Android app.
- **Changed** (server and web app): turning on two-factor authentication always asks for the password, also right after a login. "Log it out" on a login notice, erasing a lost device and a password reset by an admin also delete passkeys.
- **A way back in after a forgotten password** (server): an only admin sets the new environment variable `RESET_PASSWORD` to their user name, and the next start sets their password to `DEFAULT_PASS`, logs them out everywhere and deletes their passkeys. It works once, so a variable that was left there doesn't undo a later password change.

## Android app 1.7.0 (2026-12-22)

- **Passkeys:** log in with a fingerprint, face or screen lock in the app too, with the passkeys of the phone's password manager. Needs server 1.16.0, reachable from the internet, and a WebView that supports them.

## 1.15.0: server and web app (2026-12-22)

- **Links** (server and web app): web addresses in notes can be clicked, and `${l:address}text${/l}` shows another text for one. The editor's new Link button makes, changes and removes them. Links open in a new tab. Hovering over a link, or holding it on a phone, shows its address. A text that names another site than the address is replaced by an error. AI apps are told about the tag.
- **Erase a lost device** (server and web app): logging out another device in Settings, Account can also delete the notes stored on it. A browser does it the next time Notes is opened there online; the Android app (from 1.6.0) also in the background, when a widget refreshes, and resets itself. Until then the device is listed as waiting to be erased.
- **Notices about new logins** (server and web app): when someone logs in on a device you haven't used before, your other devices show its name, address and time. "It was me" closes the notice, and "Log it out" ends that device's sessions and offers to change your password. The new device can't hide the notice.
- **Before updating:** open pages update themselves (the sync protocol is now 6).
- **Fixed** (web app): on phones, a tooltip no longer opens when a scroll starts on its button.

## Android app 1.6.0 (2026-12-22)

- **Links:** links in notes open in the phone's default browser, those to your own server included. In the widgets a tap on a line with a link opens it, and a line with several links has a row for each under it. A widget shows the site after a link whose text doesn't name it.
- **Erase a lost device:** a phone logged out with "Also delete the notes stored on it" deletes its notes and its login, and forgets the server's address, also without being opened when a widget is placed and refreshes in the background. The widgets then show that they are signed out. Needs server 1.15.0.

## 1.14.1: server and web app (2026-12-22)

- **Admins can't change themselves on the Admin page** (server and web app): their own user name and password change only in Settings, with the current password. Before, a two-factor code alone was enough to set a new password through the API.
- **Nobody can lock you out by guessing passwords** (server): failed logins from strangers no longer block your signed-in sessions, or logins from devices where you have logged in before (the server recognizes them by a cookie; devices signed in now get it by themselves). Only a new device has to wait.
- **The log no longer has what was typed as the user name** in a failed login (server): it could be a password typed into the wrong field. It names the user's id and the IP address instead.
- **Stricter pages** (server): browsers now run only the app's own scripts and connect only to the app's own server (Content-Security-Policy), as a second line of defence. If your reverse proxy adds a policy of its own, both apply.
- **Fixed** (server): login attempts sent at the same time could pass the limit of 5 failures, and one IPv6 connection could get around the limits per address by changing its address.

## 1.14.0: server and web app (2026-12-21)

- **The dashboard's drawer** (server and web app): the Dashboard view has a drawer on its right, opened with its `<` button, for notes that shouldn't be on the dashboard. Its notes are smaller cards in their own order, and move in and out by dragging or with a button on each card. Each page has its own drawer, and new notes wait there until they are placed, as do the notes of a page that was never arranged.
- **Before updating:** open pages update themselves (the sync protocol is now 5).

## 1.13.0: server and web app (2026-12-21)

- **Dashboards** (server and web app): a third view, Dashboard, where notes are moved by their handle and resized from their corner on a grid, and stay where they are put, empty cells around them included. Each dashboard sets its columns and rows (1 to 12), which fill the screen, and keeps a layout for the home page and for each group page. Dashboards are stored on the server and sync like notes; each device picks the one it shows in Settings, This device, and Settings, Dashboards creates, edits, reorders and deletes them. Screens below 600 px and the filter show the card view.
- **Before updating:** open pages update themselves (the sync protocol is now 4), and every device downloads its notes once again.

## 1.12.0: server and web app (2026-12-20)

- **Cards of one size** (web app): in the card view every note card has the same height, and longer notes scroll inside it. Settings, This device sets the cards' width and height for each device; cards widen to fill the row. The History page's cards take the width too, and the height as their most.

## 1.11.1: server and web app (2026-12-20)

- **Cut-off texts on phones** (web app): the texts in Settings wrap to more lines instead of ending in "…", for example under a hidden group and in About. The names in Groups get more room there. Long titles and subtitles of dialogs wrap too.

## 1.11.0: server and web app (2026-12-20)

- **History in versions** (server and web app): a dot on the History page is now one version with everything a device changed in one go, in notes and in groups. New groups, renamed, hidden and deleted groups, notes moved between groups and pins are recorded too, and a deleted group can be restored together with its notes. The server makes the versions, so the dots stay the same on every device and after logging in again. Deleting something that was just edited makes a version of its own, so it can always be restored.
- **Restoring and undoing in parts** (web app): the dialogs have a checkbox for the title, the body, the pin and the group of a note, and for the name and the home page setting of a group. When a later edit changed one of them again, the others can still be undone.
- **How much history is kept** (server): `History:KeepVersions` now counts these versions (dots) instead of the versions of single notes, and `-1` keeps all of them. Nothing else limits the history, neither age nor size.
- **Long histories** (server and web app): the newest versions are downloaded first and the older ones continue after an interrupted connection. The download is compressed, and the page opens fast with thousands of versions.
- **AI apps** (server): they can see and restore the history of groups, see moves and pins, and restore only some parts of a note. Apps that may delete groups can bring them back.
- **Before updating:** the existing history is converted at the first start, which can't be undone. Copy `notes.db` first. Open pages update themselves, and every device downloads the history once again.

## 1.10.0: server and web app (2026-12-20)

- **Two-factor authentication** (server and web app): users can turn it on for their own account in Settings. Logging in then also needs a code from an authenticator app (Google Authenticator, Ente Auth and similar) or one of ten recovery codes, and the later password prompts ask for a code instead. Off by default. Admins can turn it off for a user who lost their app and codes, and the new setting `RESET_TWO_FACTOR` does it for an admin who can't log in. The keys are stored in the database, which is readable without `DATABASE_KEY`.
- **Settings in sections** (server and web app): Settings is split into Groups, This device, Account, Connected apps, Sync and About, instead of one long page. The sections are listed beside the open one; on phones the list comes first, and Back returns to it. Each section has its own address, such as `/settings/account`. The user name and the password are changed in dialogs.
- **History of deleted notes** (server and web app): a deleted note's history is no longer removed with the note after `Maintenance:KeepDeletedForDays` (90 days). Only the number of versions counts now (`History:KeepVersions`), so a deleted note can be restored until newer changes push its delete out. One older version of each note always stays, so the first edit of a note after a long time shows as an edit that can be undone, not as a new note. When the older versions are already gone, the card says so.
- **Text sizes** (web app): some small texts and headings had lost their styles. On the History page the days and the line about the selected dot are smaller, so the line fits a phone, and the Created, Deleted and Restored labels no longer shrink next to a long title. The headings of the formatting help and the slider creator look like the others.

## 1.9.0: server and web app (2026-12-19)

- **Your own AI** (server and web app): users can connect an AI app (Claude, Claude Code, ChatGPT or a self-hosted one) to their notes over MCP. Connecting opens a page that asks what the app may do: an access level (read only, read and edit, full) or single actions, and the access to each group. The new Connected apps card in Settings has the address and client IDs, the connected apps with Edit and Disconnect, and access tokens for apps without OAuth. The app can search, read and edit notes and, if allowed, delete them, use the history and manage groups; its changes show in History under its name. Off by default. New settings: `Mcp:Enabled`, `Mcp:PublicUrl`, `Mcp:Clients` and `Auth:ConnectorSessionDays` (180).

## 1.8.1: server and web app (2026-12-19)

- **History** (web app): on phones a change's buttons (Undo this change, Restore this version, Restore note) are icons with a tooltip, so they fit in one row. On wider screens they stay next to each other when the note's group is shown too.

## 1.8.0: server and web app (2026-12-19)

- **Moving checklist entries on phones** (web app): the drag handles are gone there, where they took width and started the back gesture. The editor's preview button, with a move icon there, now switches between editing and moving: hold an entry anywhere and drag it to a new place or level. The help explains it first.
- **Checklist editor** (web app): "Add entry" is as wide as the list, centred, and further from the last entry. The expand and collapse buttons take less width, on touch screens in the notes' cards too.

## Android app 1.5.1 (2026-12-18)

- **Server address** (Android app): the app no longer comes with a server. On its first start it asks for the address of your Notes server (an app that used the built-in one asks once after the update). A build can still set one with `NotesServerUrl`.

## 1.7.1: server and web app (2026-12-18)

- **History** (web app): a deleted note's card is tinted red and its title struck through, like its text.

## 1.7.0: server and web app (2026-12-18)

- **History** (server and web app): the server keeps the versions of every note, with the device that made them, and each device keeps a copy for offline use. The new History page shows the changes on a timeline, one dot per burst of edits, coloured by device; a dot shows the notes it changed with added text in green and removed text in red. A change can be undone on its own (later edits stay), a note can be restored as it was after a change, and deleted notes can be brought back. Each of these shows the result first. New settings: `History:KeepVersions` (1000) and `History:MergeWithinMinutes` (10).

## 1.6.0: server and web app (2026-12-16)

- **Sliders and calculations** in notes: `${slider:x/1/5/10}` draws a slider with −, + and reset buttons and a field for the value, and `${calc:200/5*x}` shows a result that follows it, for example to scale a recipe. Slider values are kept on each device. A slider's label can hold formats and calculations, such as its own value. The editor's Slider button creates one, and the Help dialog explains both.

## Android app 1.5.0 (2026-12-16)

- The widgets show calculations with the sliders' defaults, and leave the sliders out.

## 1.5.0: server and web app (2026-12-15)

- A **Filter** field in the notes toolbar: it shows the notes that contain every typed word, ignores case and accents, forgives small typing errors, and marks the matches on the cards.
- The **Notes view** select (Card or Continuous) moved from the notes toolbar to Settings → This device.
- The cards' **Edit** button is shown only while "Open notes only with Editor button" is on (the setting was "… with the Edit button"); otherwise a click on the card opens the note. A card without a title, pin or Edit button has no empty header row.

## 1.4.1: server and web app (2026-12-13)

- Checklist entries are one line of text apart on the cards and in the editor, like the lines of a text note (they were 40 px apart on touch screens and in the editor).

## Android app 1.4.1 (2026-12-13)

- Wrapped and multi-line checklist entries continue under the entry's text in the widgets, instead of under its box.
- Inline code and code blocks in the widgets: monospace and tinted.

## 1.4.0: server and web app (2026-12-13)

- **Code:** `${code}…${/code}` shows text as typed; with the tags on lines of their own it is a code block with a Copy button. The format bar has a Code button.
- Settings has a **This device** card with "Open notes only with the Edit button", which replaces the rule that only phones open notes with the Edit button.
- The Sync card shows the space the app uses on the device, with clearer texts about the local copy.

## Android app 1.4.0 (2026-12-12)

- The app **updates itself** from the GitHub Releases: it checks when it opens (at most every 6 hours) and offers a newer version. Settings has the switch and "Check now".

## 1.3.0: server, web app and Android app (2026-12-12)

- **Separator lines:** a line of three or more hyphens is drawn as a line across the note, on the cards, in the editor's preview and in the widgets.

## 1.2.0: server, web app and Android app (2026-12-12)

- **Text formatting** with tags: bold, italic, underline, colours, sizes, superscript and subscript. The editor has a format bar, a preview and a help page; the cards and the widgets show the formats.

## 1.1.1: server and web app (2026-12-12)

- Tooltips on the pin marker of a card and on the hidden-group mark in the menu.

## 1.1.0: server, web app and Android app (2026-12-11)

- **Pinned notes**, shown first in their own section.
- **Group order**, set by dragging in Settings, and groups hidden from the home page (and from the All notes widget).
- A click on a card opens the note (from 600 px wide; phones use the Edit button).
- In the editor, Tab and Shift+Tab move between the title and the body, and indent and outdent checklist entries. New notes start in the title.
- Pull down to sync on touch screens, and an always-visible scrollbar in the cards there.
- The widgets show a pin on pinned notes.
- Sync protocol 2: older cached web apps update themselves before they sync again.

## Android app 1.0.1 (2026-12-11)

- Asks for Android 17's local network permission when the server's address is on the local network, so the server can be reached at home.

## 1.0.0: server, web app and Android app (2026-12-11)

The first release:
- text and nested checklist notes, groups, manual order by dragging, the card and continuous views;
- a local-first PWA that works offline and merges concurrent edits, with conflict copies for text that can't be merged;
- users, sessions, admin pages and optional encryption of the database file;
- the Android app with the All notes, Group and Note widgets.
