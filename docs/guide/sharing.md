# Sharing notes

Open a note and press **Share**. The dialog has two tabs: people, and links.

<p><a href="../public/images/settings-sharing.png"><img src="../public/images/settings-sharing.png" alt="Everything you share, in Settings" height="90"></a> <a href="../public/images/sharing-link-phone.png"><img src="../public/images/sharing-link-phone.png" alt="The page of a link on a phone, with the button for the app" height="140"></a></p>

## With a person

Enter their user name. They get an invitation in the [bell](web-app.md#notifications), and can accept it, decline it, or ignore you, which keeps further invitations of yours away from them.
- Once they accept, the note is among their notes too, tinted and with your name on it. What either of you changes in the title and the content shows on the other side.
- Each side has its own group, pin, order, collapsed entries, dashboard, slider values and history. In the history, the other person's changes show under their name.
- You choose whether they **can edit** or only **read**, and can change that later. The invitation can end after 1, 7 or 30 days, or after a time of your own; without an end it waits until you withdraw it.
- A user name that doesn't exist looks like someone who hasn't answered yet, and so does someone who ignores you. Otherwise anyone could try out who uses the server.

## When it ends

Nobody loses the note:
- When you stop sharing it, or delete it, the others keep it as it was. It turns orange, and they can **adopt** it as a note of their own, or delete it.
- When they delete it, yours stays, and a notification tells you.
- A received note can't be shared further until it is adopted.

## With a link

There are two kinds:

| | For users of this server | Public |
|---|---|---|
| Who can open it | Anyone with an account, after logging in | Anyone who has the link, without a login |
| What they get | The note itself, like with an invitation, to read or to edit | A page with only the note, as it is at that moment. They can collapse entries, move sliders and copy text; nothing is saved |
| What you see | Who accepted it | How often it was opened, and when last |

- A link can work **only once**, and can end like an invitation. A public one that works only once first asks, so that the preview in a chat app doesn't use it up.
- **Revoke** a link and it stops working at once. People who accepted a note with it keep it, until you stop sharing with them.
- **Anyone who has a public link can read the note** and pass the link on. The page doesn't say whose note it is. It follows the language and theme of the visitor's browser, and both can be changed at its top right.
- On a phone, the page of a link for users has a button that opens it in the [Android app](android-app.md).

## Everything you share

Settings → Sharing lists everything you share. The server's owner can turn public links off (`DISABLE_PUBLIC_SHARING`), and set how many people and links a note can have.
