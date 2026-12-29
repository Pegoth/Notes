# The web app

Open the server's address in a browser and log in. The page is a progressive web app: the browser can install it, and once it has loaded it also starts without a network. Notes are kept in the browser's IndexedDB, per user, and synced shortly after each edit, as soon as something changes on another device while the page is visible, and whenever the page comes back online or into view. Logging out deletes the local copy (after a last sync).

## History

History shows what changed: a timeline of dots at the top, one for each version, coloured by device, with the newest on the right. A version holds everything a device changed in one go, in any number of notes and groups: changes less than 10 minutes apart belong together (`History:MergeWithinMinutes`), until another device changes something or you delete what you just edited. Creating, editing, ticking, moving to another group, pinning, renaming, hiding and deleting all count; the order of notes and groups, and collapsed entries, don't.

Selecting a dot shows the notes and groups it changed, added text in green and removed text in red.
- **Undo this change** takes back only what that version did and keeps later edits. What a later edit changed again can't be undone on its own; it says so, and the rest still can.
- **Restore this version** puts the note or group back as it was right after the version.
- **Restore note** and **Restore group** bring back something deleted, for as long as the server keeps the version with the delete (`History:KeepVersions`). A group gets its notes back too, except those that are in another group by then.

Each of them first asks what to take: the title, the body, the pin and the group of a note, or the name and the home page setting of a group. Only what differs is listed, and a preview shows the result. The result is a new change, which syncs and can itself be undone. On phones the buttons are icons; a long press shows their names.

## Settings

Settings has a section for each topic, listed beside the open one, or on phones as the first page:
- **Groups:** add, rename, reorder and delete groups, and hide them from the home page.
- **Dashboards:** add, edit (the name, the columns and the rows), reorder and delete dashboards. A new size scales the layouts with it.
- **Sharing:** the notes you share, with whom and by which links, and the people whose invitations you ignore (see [Sharing notes](sharing.md)).
- **This device:** the card, continuous or dashboard view, the dashboard this device shows, the cards' width and height (the width is the least: cards widen to fill the row), whether a click on a card opens the note or only its Edit button does, and whether [ticked entries move to the bottom](features.md#ticked-entries-at-the-bottom), with the seconds they wait first (ticking another entry of the note starts the wait again; 0 moves them at once), and whether [tables are edited as a grid](text-formatting.md#editing-a-table) in the text, which is on at first. In the Android app also its server and the widgets' refresh, and the widgets follow the view: they show whole notes in the continuous one.
- **Account:** the user name, the password, [two-factor authentication](account-security.md#two-factor-authentication), the [passkeys](account-security.md#passkeys) and the sessions, where a [lost device](account-security.md#lost-devices-and-new-logins) is logged out.
- **Connected apps:** the AI apps that can use your notes, when the server allows them (see [Connecting an AI app](ai-apps.md)).
- **Sync:** the sync status, and the space the notes use on the device.
- **About:** the versions of the server and the app.

Admins also get the Admin page for users.

<p><a href="../public/images/settings.png"><img src="../public/images/settings.png" alt="The Account section of Settings" height="140"></a> <a href="../public/images/settings-phone.png"><img src="../public/images/settings-phone.png" alt="The sections of Settings on a phone" height="140"></a></p>

## Notifications

The bell in the top bar holds the notifications, the newest first; the red number says how many are unread.
- **Mark as read** (the check mark) takes the highlight away, **Dismiss** (the cross) deletes the notification. Dismissing an invitation declines it, so that asks first.
- What asks for an answer has its buttons in the notification, and says what will happen before it does it.
- Without a connection the bell shows the last known list, and the buttons wait until you are online.
- Notifications are deleted after 90 days (`Maintenance:KeepDeletedForDays`). Invitations stay until they are answered or end, and notifications about a login for a year.

They show only inside Notes; it doesn't send messages to your phone or computer.
