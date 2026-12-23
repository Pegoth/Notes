# P28: Sharing notes, and the notification bell

The plan the user approved on 2026-12-23 ("you" is the user, "I" is Claude Code). A is the person who shares a note, B the one who receives it. Its decisions are folded into the other docs at the end; until then this file wins where they differ.

## Progress

| Step | State |
|---|---|
| P28.1 the bell and the language icon | done (2026-12-23) |
| P28.2 server: sharing with people | done (2026-12-23) |
| P28.3 web app: sharing with people | done (2026-12-23) |
| P28.4 links and the public page | done (2026-12-23) |
| P28.5 Android app: opening sharing links | done (2026-12-23) |
| P28.6 finish | done (2026-12-23); the release waits for the user |

## Context

You want to share notes with other users of your server, by user name or by link, and to show a note to anyone through a public link that needs no login. Today every note belongs to exactly one user, and the only thing the server can tell a user is the banner about new logins, passkeys and erased devices. So this also brings a notification bell.

You decided:
- **History:** A and B each have their own. B's starts when they accept, and the other person's changes show in it under their user name.
- **Banner:** its notices move into the bell, and the banner goes away.
- **Wrong names:** a name that doesn't exist looks like someone who hasn't answered yet.
- **Look:** a received note is tinted as a whole, so it's obvious.
- **How long:** links and invitations end after a time that A chooses, also a custom one, or never.
- **Server settings:** how many people a note can be shared with, and `DISABLE_PUBLIC_SHARING`.
- **Extras:** an overview in Settings, and a count of how often a public link was opened.
- **Language:** its choice in the top bar becomes an icon on every screen size.
- **Android:** sharing links can be opened in the app.

The result will be on `dev`, ready to release as server and web app 1.18.0 and Android app 1.8.0.

## How it will work

### Sharing with a person

| What happens | What A sees | What B sees |
|---|---|---|
| A shares a note with B's user name | "Waiting" in the note's Share dialog | A notification with Accept, Decline (your "deny") and Ignore, and until when if A set an end. Each button first opens a dialog that says what will happen. |
| B accepts | A notification, and B in the list | The note at the top of their notes, without a group. The whole note has a light teal tint, on its card and when it's open, with a coloured edge and "From A". |
| B declines | A notification; B leaves the list | Nothing is added |
| B ignores A | Still "Waiting" | No more invitations from A, until B undoes it in Settings |
| Either one changes the title or the content | The change, as if it came from another device of their own | The same |
| A switches B between "Can edit" and "Read only" | The new setting | It applies at once, also while the note is open |
| B deletes the note | A notification, nothing to do | The note is gone |
| A deletes the note or stops sharing it | – | A notification with Adopt and Delete. Until then the note stays, tinted orange and marked "No longer shared". |
| B adopts it | – | A normal note of their own, without the tint |

- **Each side has its own** group, pin, order, collapsed entries, place on the dashboard and slider values.
- **B can't share** a received note until it is adopted. A can share a note with several people.
- **Read only** still lets B move the note, collapse entries, use sliders and copy text.
- **A's own shared notes** only get a small icon on the card, a different one while a public link exists.
- **Settings → Sharing** (new) lists every note you share, with its people and links, and the people you ignore.

### Links

| | For users of this server | Public |
|---|---|---|
| Who can open it | Anyone with an account, after logging in | Anyone who has the link, without a login |
| What they see | A page with A's name, the note's title, what B may do, and Accept | Only the note, as a full-screen card: no top bar, no menu |
| What they can do | Read only or edit, as A chose; A can change it later | Read, copy, collapse entries, use sliders. Nothing is saved. |
| Single use | Used up by the first person who accepts | The page first says that it works once, and shows the note after a click. The open tab keeps it. |
| What A sees | Who accepted | How often it was opened, and when last |

- A can revoke a link at any time. A link that is revoked, used up or over disappears from A's list, and opening it only says that it doesn't work.
- **Anyone who has a public link can read the note** and pass the link on; the dialog says so before it makes one. The page shows the note as it is now, not a copy from the day of sharing, and no user name, group, date or id.
- The secret part of a link comes after a `#`, which browsers don't send to the server. So it isn't in SWAG's logs, and the preview that a chat app makes of a link neither shows the note nor uses up the link.

### How long links and invitations last

A chooses it in the Share dialog and can change it later: **never** ends (the default), **1, 7 or 30 days**, or **custom**, any number of hours or days.
- An invitation or a link for users can't be accepted after that. Whoever accepted before keeps the note until A stops sharing it.
- A public link no longer opens after that.
- Nothing ends earlier than A chose. What has no end stays until A withdraws it.

### Server settings

| Setting | Default | What it does |
|---|---|---|
| `Sharing__MaxPeoplePerNote` | 20 | How many people one note can be shared with, open invitations included |
| `Sharing__MaxLinksPerNote` | 20 | How many links one note can have |
| `DISABLE_PUBLIC_SHARING` | – | `true` turns public links off for everyone, like `DISABLE_PASSKEYS`. The dialog no longer offers them, and existing ones stop working until the variable is removed. |

The two limits can also be in `appsettings.json`, as `Sharing:MaxPeoplePerNote` and `Sharing:MaxLinksPerNote`. Lowering one ends nothing that is already shared.

### In the Android app

**A sharing link can't open the app directly.** Android gives a web link only to an app that was built with that site's name inside ([Android's rules](https://developer.android.com/training/app-links/deep-linking)), and this app learns your server's address only when you type it in. Building the address in would show it to everyone who downloads the APK, which app 1.5.1 put an end to.

So it takes one more tap:
1. B taps the link, and the phone's browser shows the page.
2. The page has the button **Open in the Notes app**, before any login.
3. The app shows the same page with A's name, the title and Accept. B is already logged in there.

- The app opens only links of its own server, and says so for others. Without a server yet, it asks for one first.
- If the app is missing or older than 1.8.0, the page says so after the tap, and B can go on in the browser.
- Some chat apps show links in a small browser of their own, where the button may do nothing. "Open in browser" in their menu helps then.
- Public links stay in the browser, because they need no login.

### The bell

- It sits left of the user menu, with the number of unread notifications in a red circle.
- A notification has a title, a text, the time and its buttons. **Mark as read** removes the highlight, **Dismiss** deletes it, and **Mark all as read** is at the top.
- Your open devices follow each other: what you read or dismiss on one changes on the others too.
- The login notices keep their buttons ("It was me", "Log it out") and their protection: a device that logged in after the notice can hide it only on itself, so a stranger can't remove the warning for you.
- Offline, the bell shows the last known list. Its buttons need a connection.

### What I added or decided

Say so if you want any of these differently.
1. A also gets a notification when B accepts or declines, and when a single-use public link was opened.
2. Deleting a shared note always works, even when the other person changes it at the same moment. Between your own devices an edit beats a delete; here nothing is lost, because the others keep the note and your History has it.
3. If B edited offline and A made the note read-only meanwhile, B's text becomes a "conflict copy" among B's own notes.
4. Dismissing an invitation counts as declining, so it asks first. Dismissing "No longer shared" only closes the notification: the note keeps its mark and both buttons.
5. A note that A deleted and restored from History isn't shared any more.
6. An invitation whose time is over disappears on both sides, without a message.
7. Revoking a link stops new people. Those who accepted through it stay in the list, where A can stop each of them.
8. "Log it out" on a login notice also ends whatever that device shared, so a stranger can't keep a public link to your notes.
9. AI apps can't share notes, and can't change read-only ones. They are told that a shared note holds another person's text.
10. The links of a note have a limit too, with a setting of its own.

## How it is built

### One linked copy per person

B gets a note row of their own, tied to A's by a row in the new table `Shares`. When someone changes the title, type, text or entries, the server copies them to every linked note in the same transaction, raises the revision of each user concerned, adds a version to their history and wakes their open pages. Groups, order, pins, dashboards, widgets, offline work and merging then need no change, because for sync B's note is an ordinary note of B. Every change of a note already goes through `SyncService.PushNote`, also from AI apps, so the copying has one place.

### Database

One migration in `Notes.Persistence`, which only adds:

| Table | Columns |
|---|---|
| `Shares` (new) | Id, NoteId?, OwnerId?, OwnerName, RecipientId?, RecipientName (as typed), RecipientNoteId?, CanEdit, State (Waiting, Accepted, Ended), EndReason? (Stopped, Deleted, AccountDeleted), DeviceTime, CreatedAt, ExpiresAt? (of the invitation), AcceptedAt? |
| `ShareLinks` (new) | Id, NoteId, Token (unique), IsPublic, CanEdit, SingleUse, DeviceTime, CreatedAt, ExpiresAt?, OpenCount, LastOpenedAt? |
| `IgnoredUsers` (new) | Id, UserId, IgnoredUserId, CreatedAt |
| `Notices` | + ReadAt?, ShareId?, NoteId?, UserName?, NoteTitle?; new kinds: ShareInvited, ShareAccepted, ShareDeclined, ShareLeft, ShareEnded, LinkOpened |
| `Versions` | + AuthorId?, AuthorName? for changes made by another user |

- `RecipientId` is empty for a name that doesn't exist and for someone who ignores A. Such an invitation looks like any other, ends like any other, and never arrives, also not when a user with that name is created later.
- An ended share keeps its row until B adopts or deletes the note. `NoteId` and `OwnerId` become empty when A's note or account is gone.
- `DeviceTime` works as in `Passkeys` (`SessionDbo.GetDeviceTime`).
- Columns that refer to another table are added in SQL (`ALTER TABLE … ADD COLUMN`), because EF would rebuild the table.

### Server (`Notes.API`)

**Saving notes** (`Services/SyncService.cs`):
- `PushState`, `FindVersion`, `Record` and `TouchVersion` move into a class of their own, because accepting a note and copying a change write versions too. One author's changes within 10 minutes make one version, as a session's do.
- A new class copies a content change to the linked notes, with the row handling of `SetEntries`. Each note keeps its own `Collapsed`.
- A content change of a read-only note gets a Conflict with the stored note. Its group, pin, order and collapsing are applied.
- Deleting a shared or received note skips the revision check and ends the sharing.

**Sharing** (new: `Services/SharingService.cs`, `Controllers/SharesController.cs`, `Controllers/PublicController.cs`, `Models/Configs/SharingConfig.cs`):

| Endpoint | What it does |
|---|---|
| `GET /api/Shares` | What the user shares, the ignored people, and whether public links are on |
| `POST /api/Shares/People`; `PUT`, `DELETE …/{id}` | Share with a name; change the right or the end, stop |
| `POST /api/Shares/Links`; `PUT`, `DELETE …/{id}` | Make a link; change the right or the end, revoke |
| `POST /api/Shares/Invitations/{id}/Accept`, `Decline`, `Ignore` | B's answer |
| `POST /api/Shares/Link`, `POST /api/Shares/Link/Accept` | What a link offers, and accepting it |
| `POST /api/Shares/Received/{noteId}/Adopt` | Makes an ended note B's own |
| `DELETE /api/Shares/Ignored/{id}` | Stops ignoring someone |
| `POST /api/Public/Note` | The note of a public link, without a login |
| `POST /api/Account/Notices/Read` | Marks the given notices as read. The existing `Seen` is "Dismiss". |

- `SharingConfig` holds the two limits (1 or more). `DISABLE_PUBLIC_SHARING` is read like `DISABLE_PASSKEYS` (`PasskeysConfig.ReadDisabled`), so an unknown value stops the start.
- Sharing by name always gets the same answer and is limited to 10 a minute per user. Only the user's own name, a name already in the list, and a full list are errors.
- Link tokens are made like session tokens (`SessionService`), but stored readable, so A can copy a link again. They travel only in request bodies and are never logged.
- The public endpoint answers with `Cache-Control: no-store`, and with the same 404 for every link that doesn't work. Using up a single-use link is one conditional update, so two visitors can't both get the note.

**Around it:**
- `NoticeService`: creating, reading and dismissing raise the user's `SyncRevision` and call `SyncNotifier.Notify`, which makes the open pages follow. Account notices are never crowded out by the others.
- `SessionService.CreateLogin` treats an account as unused while its `SyncRevision` is 0. An invitation would raise it, so the rule will look for notes and versions instead.
- `AdminController.DeleteUser` first ends the user's sharing on both sides. Renaming a user raises the revision of the received notes that show the name.
- `ConnectorStore` tells content edits from moving and pinning, for the read-only rule. `McpSetup.Instructions` gets a sentence and stays under 2000 characters.
- `MaintenanceService` removes links and invitations only when their own time is over. The cleanup of old notifications (90 days) leaves open invitations alone.
- The pull's `NoteData` gets `sharedBy` (`userName`, `canEdit`, `ended`) for B, and `sharing` (`People` or `Public`) for A's icon on the card.
- The protocol becomes 7 on both sides. A page still open from 1.17 updates itself at its next sync.

### Web app (`Notes.Client/src`)

- **Local data:** `db/database.ts` gets version 8, with the sharing state on the notes and the last notifications in `meta`. `editNote` refuses content changes of read-only notes, whichever part of the app asks.
- **Sync:** `sync/engine.ts` takes the sharing state from every server version. `sync/merge.ts` gets two rules: the delete of a shared note wins, and in a read-only note the server's content wins, with a conflict copy of unsent text.
- **Bell:** `components/NotificationBell.vue` in `Menu.vue`; `utils/notices.ts` makes the title, text, icon and buttons of each kind. `NoticeBanner.vue` is deleted, and its "change your password now" step becomes a dialog after "Log it out".
- **Language icon:** `components/LanguageMenu.vue` replaces the field in `Menu.vue`, built like `UserMenu.vue`.
- **Notes:** `NoteCard.vue` and `NoteEditorDialog.vue` get the tint, made like the red one of deleted notes in `HistoryCard.vue` but stronger. The editor also gets the Share button, a line with the sender, and a read-only mode. `ChecklistPreview.vue` gets a mode without ticking, which the public page uses too.
- **Sharing:** `components/ShareDialog.vue`, `components/SettingsSharing.vue`, a new entry in `utils/settingsSections.ts`, and `ConfirmDialog.vue` for every question.
- **`pages/share.vue`** (accepting a link) follows `pages/connect.vue`, but opens without a login, so the button for the Android app comes first. Before the login it shows no name and no title.
- **`pages/public.vue`** has a new route flag that makes `App.vue` leave out `Menu`. The code that applies the language moves from `Menu.vue` to `App.vue`. Language and theme come from the visitor's browser, visitors get no service worker (`main.ts`), and `index.html` asks search engines not to index the app.
- **Login:** `router/index.ts` and `services/api.ts` put the whole address into the login page's query today, the part after `#` included. That part will stay behind a `#`, so a link's secret never reaches a log.
- **History:** `pages/history.vue` labels versions with the author's name, and `utils/historyRestore.ts` blocks the title and content of read-only notes.
- Every text in English and Hungarian, and `models/api.ts` generated again.

### Android app (`Notes.Droid`)

- `MainActivity.cs` gets an intent filter for a scheme of the app's own, `link.pegoth.notes`. The button on the page is an `intent:` link that names the app's package, so no other app can take it ([Chrome's rules](https://developer.chrome.com/docs/android/intents)). Its fallback is the same page, which then says that the app didn't open.
- The link travels as an extra, like the note and group of a widget tap (`MainActivity.GetWidgetTarget`). The new `ShareLink.cs` accepts only an address of the app's own server (`AppSettings.ServerUrl`) with the path `/share` and a well-formed token.
- If the app is closed, the link becomes the first page it loads. Otherwise it goes over the bridge as the new message `openShare` (`Bridge/BridgeMessages.cs`, `services/native.ts`).
- Any website could send the app such a request. All it can do is show the page with the Accept button.

## Steps

Each step ends with passing tests and commits on `dev`.
1. **P28.1, the bell** (server and web app): the banner's notices in it, reading and dismissing on all devices, and the language icon.
2. **P28.2, sharing with people: the server**, with the migration, how long invitations last, history, AI apps, deleted and renamed users, and maintenance.
3. **P28.3, sharing with people: the web app**, with Settings → Sharing.
4. **P28.4, links** (server and web app): both kinds, the public page, single use, how long they last, the count and `DISABLE_PUBLIC_SHARING`.
5. **P28.5, the Android app:** opening sharing links.
6. **P28.6, finish:**
   - Docs: README (the features, how to use them, the settings), ARCHITECTURE, DEVELOPMENT, CHANGELOG and CLAUDE.md.
   - Images: new ones for sharing, the bell, the public page and opening a link on a phone. Nearly every full-page image shows the top bar, so those are all taken again, `android-app.png` on the emulator included.
   - A security review of the whole change, then the formatting pass, build, type-check and all tests.

After approval this plan goes into the repo as `docs/sharing-plan.md` with a Progress section. At the end its decisions are folded into the docs, and I ask whether to delete it. Nothing is merged or released until you say so.

## How it is checked

- **The existing sync tests must pass unchanged**, because this touches the code that saves every note.
- **Server tests** (`SharingTests.cs`, `ShareLinkTests.cs`, and more in the notice, history, AI app, admin and maintenance tests):
  - every row of the tables above, and equal content on all sides after mixed edits of three users;
  - unknown and ignoring users give A exactly the same answers as waiting ones;
  - B never gets A's groups, devices, earlier versions or ids, and a public link gives only the title and content;
  - a single-use link opened twice at once works once; links that are over, revoked, or turned off by the server don't work;
  - links and invitations without an end are still there after a year, and both limits hold.
- **Client tests:** the two merge rules, a read-only switch with unsent edits, the update of the local database, the texts of every notification, and the login page keeping the `#` part. `src/test/fakeSyncServer.ts` learns the new rules.
- **Browser:** Playwright, headless, with two users and a visitor without a login, at 1280×860 and 375×812 in both languages:
  - both sides open while the other edits, ticks, deletes, stops sharing and switches to read only, also with the editor open and after being offline;
  - the tint in both themes, on cards, on the dashboard and in the editor;
  - the public page never shows the top bar, not even while loading, and installs no service worker;
  - the top bar at 320 and 360 px, and the `publish:local` build without a violation of the content security policy.
- **Android app:** `Notes.API.Tests/Droid` tests which addresses `ShareLink.cs` accepts. On the emulator:
  - a link with the app closed, running, logged out, without a server, and set to another server; Recents must not open it again;
  - the same in a Release build, which is trimmed;
  - the bell and a received note in the app and its widgets.

## Not included

- Messages from the phone's or PC's own notification system while Notes is closed. The bell shows only inside Notes.
- Sharing whole groups, and a mark for shared notes in the Android widgets.

## What I need from you

1. **Now:** your approval, or what you'd change.
2. **During step 5:** whether I may accept the terms that Chrome shows at its first start on the emulator. Without that I send the app the same request by command, and the first real tap on the button is yours, on your phone.
3. **At the end:** the go-ahead for the release, and updating the container. Back up `/data` first, with the container stopped, so you can go back to 1.17 if something is wrong.
4. **After the update:** a try with two real users, a sharing link opened in the app on your phone, and a public link opened from outside your network.
