# Connecting an AI app

An AI app that supports remote MCP servers ("connectors") can work with your notes. You add your Notes server to the app once; the app then opens a page of your server, where you choose what it may do. This needs a server that [allows it](server.md#letting-users-connect-ai-apps): Settings then has a **Connected apps** section with the address and the client IDs to copy.

| App | How to connect |
|---|---|
| **Claude** (web, desktop, phone) | On [claude.ai/customize/connectors](https://claude.ai/customize/connectors): **Add** → **Add custom connector**, and enter `https://notes.example.com/mcp`. As the sign-in method choose OAuth with **your own OAuth client**, with the client ID `claude` and no secret. In Team and Enterprise plans an owner adds it once for the organization, and then everyone signs in to Notes with their own user. |
| **Claude Code** | `claude mcp add --transport http --client-id claude-code notes https://notes.example.com/mcp`, then `/mcp` in Claude Code to sign in. |
| **ChatGPT** | On [chatgpt.com/plugins](https://chatgpt.com/plugins): **+** → **Add custom MCP server**, with the address above and the client ID `chatgpt`. Needs a Business, Enterprise or Edu plan. Not tested yet: OpenAI's help doesn't say where to enter a client ID. |
| **A self-hosted AI app or a script** | **Create access token** in Settings → Connected apps, and enter the token in the app as a Bearer token or API key, or send it as the header `Authorization: Bearer notes_…`. Apps with OAuth can also sign in like the ones above, once the server's owner has [added them](server.md#letting-users-connect-ai-apps). |

An AI app with several users should use OAuth: with one token, everyone there would work in the notes of the token's owner.

## What it may do

You choose this when connecting:

| Level | Allows |
|---|---|
| Read only | searching and reading notes |
| Read and edit | also creating, editing, ticking, moving, pinning and reordering notes |
| Full | also deleting notes, seeing the history of notes and groups and restoring from it, and creating, changing and deleting groups |
| Custom | any selection of these actions |

- For each group, the app has the access chosen above, can only read, or has no access. Notes without access are invisible to it, as if they didn't exist, and so are the versions from when a note was in such a group. Notes without a group, and groups you create later, have a setting of their own.
- It never gets to your account, password, sessions or the Admin page.
- Connecting an app and changing its access ask for your password (or a passkey or two-factor code), unless you entered it in the last 10 minutes.
- Your other devices get a [notification](account-security.md#lost-devices-and-new-logins) about every app you connect and every access token you create, with a button to disconnect it.
- **Edit** in Settings changes the access, which applies at once; **Disconnect** ends it at once. Changing your password and "Log out everywhere" disconnect every app. **Log it out** on the notification about a new device, and logging out a lost one with **Also delete the notes stored on it**, disconnect the apps that were connected on that device. An app that isn't used for 180 days is disconnected too.
- Its edits show in History under the name you gave the connection. A note or group it deleted can be restored there like any other.

## Before you connect one

The AI reads your notes to answer you, so what it reads goes to the company that runs it and is handled under its terms. With a model on your own hardware, it stays with you. An AI can also make mistakes, or be misled by text in a note that came from someone else. Give it no more access than it needs, and leave out the groups that it shouldn't see.
