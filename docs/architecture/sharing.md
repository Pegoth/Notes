# Sharing

Everyone who shares a note has a row of their own in `Notes`, tied to the owner's by a row in `Shares`. So for sync, history, groups, dashboards, widgets and AI apps a received note is an ordinary note of its user. `SharingService` decides who shares what, and `LinkedNotesService` does to the notes what follows from it.

## Shared notes

- **Copying:** when a push changes the type, title, text or entries of a note, `CopyContent` writes them to the linked notes in the same transaction, gives each user a revision and a version, and wakes their pages after the commit. Every change goes through `SyncService`, those of AI apps too, so this is the only place. The group, pin, order and the collapsed entries (`NoteContent.Copy`) stay with each side.
- **One user, one state:** `PushState` holds what a push does to one user's data (the revision, the version), and `Others` the same for the other users it touches. `VersionRecorder` writes versions for all of them.
- **Read-only:** a change of the content gets a Conflict with the stored note, and nothing of it is applied. A change of only the group, pin, order or collapsing is applied. This lasts after the end of the sharing, until the note is adopted.
- **Deletes win:** deleting a note that is shared or received skips the revision check, because someone who keeps typing could hold it up otherwise. Nothing is lost: the others keep theirs, and the user's is in their history. A note that comes back from there is no longer shared.
- **The end** (stopping, deleting the note or the account) sets the share to Ended and empties `NoteId`. Its row stays, because it marks the recipient's note, until that is adopted or deleted. A recipient who deletes the note just leaves.
- **Whether a name exists isn't told.** An invitation to an unknown name, or to someone who ignores the owner, is stored without a `RecipientId`: it looks like any other, ends like any other and never arrives. The answer, the owner's revision and the list are the same in every case, and the names shown are those that the owner typed until someone accepts. Errors name only what the owner can see anyway (their own name, a name in the list, a full list). Inviting is limited to 10 a minute per user. The ids of notices are random (`RandomIdGenerator`), because a gap between two of the owner's own would show that a notice was made for someone else in between. Changing one's own user name does tell whether a name is taken, since names are unique.
- **What the recipient learns:** the content from the moment they accept, the owner's name, and the names of others who change the note, as authors in the history. Never the owner's ids, groups, devices or earlier versions.
- The sharing state (`sharedBy`, `sharing` in the pull) belongs to the note, so each change of it gives the note a new revision. `IncludeSharing` loads what `SyncMaps.ToData` needs for it.
- **Invitations** arrive as notices. Dismissing one declines it. They end only when the owner set an end, which is checked wherever one is read; maintenance only cleans up.
- **Limits** (`SharingConfig`, read once at startup): `Sharing:MaxPeoplePerNote` counts open invitations too, `Sharing:MaxLinksPerNote` the links. A lower value ends nothing.
- A user who is renamed raises the revision of the notes that others got from them. Deleting a user ends their sharing on both sides first (`RemoveUser`), in the same transaction.

## Links

Links (`ShareLinks`) have a token like a session's, but stored readable, so the owner can copy it again. The address has it after a `#`, which browsers don't send, and the requests in their body, so it reaches no log. Every link that doesn't work (over, revoked, used up, of the other kind, a deleted note) gets the same 404 `ShareEnded`.
- **For users of the server:** accepting makes the same `Shares` row as an invitation, with the link's right and `DeviceTime`. It takes the place of the person's open invitation to that note, also of one that never reached them, or the owner would see the name twice and learn from it; of the two rights they get the wider one. Someone who has the note already gets that one, and the link isn't used up.
- **Public:** `OpenPublicLink` returns only the title and the content, without ids, because those contain a time. Opening counts without a new revision, so it doesn't wake the owner's pages.
- **Single use:** a public one first answers only that it is one, until the request says `useUp`, so nothing that merely looks at the address uses it up. The link is deleted in the immediate transaction that accepts or reads the note, so two people can't both get it, and the owner gets a `LinkOpened` notice for a public one.
- **Off** (`DISABLE_PUBLIC_SHARING`, read once at startup through `EnvironmentSwitch` like `DISABLE_PASSKEYS`): the rows stay, so they can still be revoked.

## In the web app

- **Shared notes:** `.shared-note` (`styles/site.css`) tints a received note's card and its editor, orange once it has ended (`--ended`), and `SharedByLabel` names the sender. An own note that others have gets a small icon.
- **Sharing** (`ShareDialog`, from `ShareButton` in the editor and from Settings): the invitation form and `ShareList`, the people with their right and the invitation's end (`ShareOptionsDialog` changes them). `useShares` loads them while the dialog is open, and again with every new notice, since the answers arrive as notices. A note that the server doesn't have yet is synced first. `utils/shareEnd.ts` turns the chosen end into a time. `SharedNoteBar` under the toolbar of a received note offers Adopt once the sharing has ended.
- **Links** are the dialog's second tab: `ShareLinkForm` makes one, `ShareLinkList` shows them with their address (`utils/shareLink.ts`). `/share#<token>` (`pages/share.vue`) opens without a login, and shows whose note it is only after it. `/public#<token>` is `pages/public.vue`.
