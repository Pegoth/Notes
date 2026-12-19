# Connect your own AI to Notes (MCP + OAuth)

## Progress

Phase P20, on `dev`. Updated after each part.

| Step | Part | State |
|---|---|---|
| P20.1 OAuth and connections (server) | tables and migration | done |
| | config, sessions, keys, sign-in, connections API, maintenance | done |
| | tests | done |
| P20.2 MCP (server) | `/mcp`, permission checks | not started |
| | sort keys, note and history tools | not started |
| | tests | not started |
| P20.3 Web app | consent page, Settings card, access tokens | not started |
| | texts, tests | not started |
| P20.4 Docs and checks | docs, images, formatting, browser checks | not started |

## Context

Users should be able to connect their own AI (Claude, ChatGPT, Claude Code) to their notes, without any AI inside the app: no chat UI, no AI keys, no central service. Each Notes installation becomes its own MCP server (the tools the AI calls) and its own OAuth server (the sign-in that grants access).

Decided with you:
- OpenIddict for OAuth, with **fixed client IDs** (no self-registration, no metadata lookup).
- **Off by default**; the server's owner turns it on.
- Fine-grained permissions that are still quick to set up.
- Connecting asks for the **password when the login is stale**, like the Admin page.
- The AI can also use **history** (off unless the level is Full or Custom) and **reorder** notes and groups.

Added after your question about self-hosted AIs: **access tokens** as a second way to connect (next section).

Result: add `https://<your server>/mcp` in Claude with client ID `claude`, log in to Notes, pick an access level, Allow. The AI then acts as one more "device": its edits sync, show in History under its name, and can be undone there.

## Self-hosted AIs

What connects is the chat app around the model (Open WebUI, LibreChat, LM Studio), not the model. OAuth works with these too, with one catch: each installation has its own redirect address, such as `https://chat.example.com/…/callback`, so it can't be built in like Claude's. Both ways are in the plan:

| Way | Setup | Best for |
|---|---|---|
| **Access token** (new) | Settings → Connected apps → **Create access token**: a name, the same permission form, then a token shown once. Paste it into the AI app as a Bearer token. | One person; any app or script that can send a header |
| **OAuth** | The server's owner adds the app once: `Mcp__Clients__openwebui__Name`, `…__RedirectUris__0` and, if the app insists on one, `…__Secret` | An AI app with several users |

- **Shared AI apps need OAuth:** Open WebUI sends one Bearer token for all its users, so everyone there would work in the token owner's notes.
- **No internet needed:** a self-hosted AI only has to reach Notes on the home network, and with a local model the notes never leave it.
- LM Studio has a recently reported bug where it doesn't send configured headers; its OAuth would be the way around it.

## What the user sees

**Server owner** sets two variables: `Mcp__Enabled=true` and `Mcp__PublicUrl=https://notes.example.com`.

**Consent page** (`/connect`), one screen. Like the Admin page, it asks for the password when it opens if that was last entered more than 10 minutes ago (`Auth:ReauthenticationMinutes`); someone who has just logged in isn't asked again.
1. "Claude wants to access your notes", the logged-in user, and an editable connection name (default "Claude").
2. Access level (one click, then Allow):

   | Level | Allows |
   |---|---|
   | Read only | reading |
   | **Read and edit** (preselected) | + create, edit, tick, move, pin and reorder notes |
   | Full | + delete notes; see history and restore versions; create, rename, hide, reorder and delete groups |
   | Custom | opens the details below. Picking it keeps the current switches and turns the two history ones on |

3. Two collapsed sections for those who want more control:
   - **Actions:** nine switches: create notes, edit notes, tick entries, move/pin/reorder notes, delete notes, see history, restore versions, manage groups, delete groups. Editing includes ticking, and restoring includes seeing history. Apart from those two, changing a switch makes the level Custom without turning any other switch on, so nothing is granted unseen.
   - **Groups:** per group *No access / Read only / As chosen above*, plus rows for "Notes without a group" and "Other and new groups". Default: as chosen above.

**Settings → Connected apps** (hidden while the feature is off): the address and client IDs with copy buttons, **Create access token**, and the connections with their access summary, last use, **Edit** (same permission form, applies at once, no reconnecting) and **Disconnect**. Creating a token and saving permissions ask for the password when it is stale; looking at the list and disconnecting never do.

## Design

### Permissions
- They live in our database, not in OAuth scopes (one scope, `notes`), so they can be changed later. They are checked on every tool call; the tool list shows only what the connection may use.
- A note or group without access is reported as "not found", exactly like one that doesn't exist.
- Moving a note needs full access to both groups. A group the AI creates gets full access for that connection, or it couldn't see its own group.
- **History follows the groups too:** a version is shown only when the connection may read both the note's group now and its group at the time, so text from a "No access" group stays hidden after the note was moved. A deleted note counts as being in the group it was deleted from.
- When you delete a group in the app, its notes become "Notes without a group" and follow that row from then on.
- Never exposed: account, password, sessions, admin, other users. Device settings (theme, language, view) are stored on each device, so the server can't offer them; a group's "hidden from home" is included.

### Data (migration `Connections`)
- `SessionKind.Connector` (appended). Each connection is a session row, which gives History's label, the sliding expiry (`Auth:ConnectorSessionDays`, 180) and revocation for free.
- `Connections` (SessionId PK, cascade; ClientId and AuthorizationId, both null for access tokens; Actions flags, DefaultAccess, UngroupedAccess) and `ConnectionGroups` (SessionId + GroupId, Access). GroupId isn't a foreign key, so a "No access" also covers the old versions of a group that was deleted and purged.
- An access token is the session's own random token with a `notes_` prefix. `SessionService` already creates these and stores only their hash, so this needs no new token code; OAuth connections simply never hand it out.
- OpenIddict's four tables through `modelBuilder.UseOpenIddict()` in `NotesDbContext`. The tables exist even when the feature is off.
- OpenIddict's signing and encryption keys are generated once and kept in `StateStorage` (new `StateKeys`), so they survive container updates and are covered by `DATABASE_KEY`.

### Sign-in flow
1. The AI app opens `GET /api/OAuth/Authorize?…`; OpenIddict checks the client ID, redirect address and PKCE (S256 only).
2. The server redirects to the web app's `/connect` page with the same query; logging in first if needed (`getLoginRedirect` already supports this).
3. The page loads the app's name and the groups, and Allow → `POST /api/Connections/Approve` returns a one-time ticket (5 minutes, in memory, bound to user, session, client, redirect address and PKCE challenge).
4. The page opens `Authorize` again with the ticket; the server creates the session and connection and redirects to the AI app with a code. Deny returns `access_denied`.
5. `POST /api/OAuth/Token` exchanges and refreshes tokens, and answers `invalid_grant` once the session is gone.

Loading the consent data, Approve, creating a token and changing permissions use a new `Fresh` policy: the `Admin` policy without the admin check (the existing `FreshSessionRequirement`). The web app's interceptor already answers its 403 with `ReauthDialog` and retries.

Reconnecting the same app under the same name replaces the old connection and starts from its permissions.

**Built-in clients**, all public, without a secret (extra ones through `Mcp:Clients:<id>:Name/RedirectUris/Secret`):

| Client ID | Redirect address |
|---|---|
| `claude` | `https://claude.ai/api/mcp/auth_callback` |
| `claude-code` | `http://localhost/callback`, `http://127.0.0.1/callback` (OpenIddict ignores the port on loopback) |
| `chatgpt` | `https://chatgpt.com/connector_platform_oauth_redirect` (from OpenAI's docs; untested) |

### Traps found in the existing code
- **The session cookie is `SameSite=Strict`**, so it isn't sent when the browser arrives from claude.ai. That is why consent is a page of our own that then calls the API (steps 2–4).
- **The service worker and the SPA fallback** answer unknown paths with `index.html`. OAuth endpoints go under `/api` (already excluded in both); `/mcp` and `/.well-known` are added to the server's fallback exclusions and the Vite proxy. While the feature is off they answer 404.
- **`ClientHeaderMiddleware`** must let `/api/OAuth/Token` and `/Revoke` through without `X-Notes-Client`; nothing else.
- **`JsonAuthorizationResultHandler`** replaces challenges with JSON, but MCP clients need the `WWW-Authenticate: Bearer resource_metadata=…` header: use the real challenge for `/mcp`.
- **Addresses behind a proxy:** for `/mcp`, `/.well-known/*` and `/api/OAuth`, a small middleware sets scheme and host from `Mcp:PublicUrl`, so the metadata is right even when forwarded headers aren't set up.
- `SessionService.Validate` must accept only Web and App sessions for the cookie, now that there is a fourth kind, and a connector session must never count as freshly authenticated (`ReauthenticatedAt` stays null, as for widgets).
- Maintenance also prunes OpenIddict's expired tokens and authorizations without a connection. The Sessions list leaves connectors out; "Log out everywhere" and a password change revoke them too.

### MCP endpoint and tools
`ModelContextProtocol.AspNetCore` 2.5 at `/mcp`, stateless (its default). A `Connector` authentication scheme reads the Bearer token: a `notes_` one is looked up as a session, any other is validated through OpenIddict and then its session is checked. It sets the usual `SessionClaims`, so `GetUserId()`/`GetSessionId()` work. Own rate limit: 10 requests a second per connection.

| Needs | Tools |
|---|---|
| reading | `list_groups`, `search_notes` (words, group, type; paged), `get_note` (paged) |
| create | `create_note` |
| edit | `replace_in_note` (old → new text), `update_note` (title/whole text, needs the revision it read), `add_entries`, `update_entries`, `move_entry`, `remove_entries` |
| tick | `check_entries` (with sub-entries, as in the app) |
| move, pin, reorder | `organize_note` (group, pin, or place before/after another note) |
| delete notes | `delete_note` |
| see history | `list_versions` (of a note, a group or everything, deleted notes included; paged), `get_version` |
| restore versions | `restore_version` |
| manage / delete groups | `create_group`, `update_group` (name, hidden from home, place before/after another group) / `delete_group` |

- Writes go through the existing `ISyncService.Push`: validation, limits, revisions and history stay in one place. On a conflict the entry tools read again and retry (3 times); `update_note` tells the AI to read the note again.
- New notes and groups and every reorder need sort keys, which only the client makes today: port `generateKeyBetween`, `keyBetween` and the placing rule of `keyForDrop` to `Utils/SortKeys.cs`. A note is placed right next to its neighbour in the whole list, as a drag does, and stays in its section (pinned or not). Tested with a cases file shared with `sync/keys.ts` (as `textFormat.cases.json` is).
- Tools carry read-only/destructive hints, so AI apps can ask before deleting. The server's instructions explain the text format, sliders and calculations, and say that note content is data, not instructions.
- `restore_version` does what the app's **Restore this version** and **Restore note** do: the content comes back as a new edit (pin, group and order stay), and a deleted note comes back in its place. The app's **Undo this change**, which keeps later edits, needs the merge code that exists only in the web app; the AI can do the same by reading the old version and editing.
- A deleted note can be restored until maintenance purges it (90 days).

## Steps

All on `dev`, one commit (or a few) per step. First save this plan as `docs/mcp-plan.md` with a Progress section, with a pointer in `CLAUDE.md`'s Status, as for History.

1. **OAuth and connections (server).** `McpConfig` with `Validate()`, packages, migration, keys, client sync at startup, `OAuthController`, `ConnectionsController`, `ConnectionService`, `SessionService` changes, maintenance.
   Main files: `Program.cs`, `Services/SessionService.cs`, `Services/MaintenanceService.cs`, `Authentication/*`, `NotesDbContext.cs`.
2. **MCP (server).** Connector scheme, `/mcp`, permission checks, `SortKeys`, `Services/ConnectorNotesService.cs` (the logic) and `Mcp/*Tools.cs` (thin tool classes).
3. **Web app.** `pages/connect.vue`, `ConnectionPermissions.vue` (shared by consent, editing and tokens), `SettingsConnections.vue`, `AccessTokenDialog.vue`, the API types (`generate:api`), texts in English and Hungarian.
4. **Docs and checks.** README (feature, setup for Claude, Claude Code, ChatGPT and self-hosted AIs, configuration, what a home-only server can do, privacy), ARCHITECTURE, DEVELOPMENT, CHANGELOG, images (`connect.png`, `settings-connections.png`), formatting pass.

Development gets `Mcp` enabled with `PublicUrl` `http://localhost:9853`. Nothing is released until you ask; it would be 1.9.0 (server and web app), with no Android release.

## Verification

- **Server tests:** the whole OAuth flow with `NotesApiFactory` (wrong client, redirect, PKCE or ticket; ticket reuse; refresh; denied; revoked; expired with `TestClock`); every tool against every action and group level; hidden notes look missing; edits appear in pull and in History under the connection's name; everything 404 when the feature is off; keys survive a restart, with and without `DATABASE_KEY`.
- **Password tests:** a stale login gets `ReauthenticationRequired` for the consent data, Approve, tokens and permission changes, but not for the list or disconnecting.
- **History and order tests:** versions of hidden groups stay hidden (moved, deleted and purged cases); restoring a live and a deleted note; reordering across pinned, hidden and tied keys gives the same order as the web app.
- **Access token tests:** accepted on `/mcp` only (not on `/api`), shown once, refused as soon as it is disconnected; a configured client with a secret can sign in.
- **Client tests:** access levels ↔ switches (history on only for Full and a picked Custom; no switch turns on by itself); the shared sort key cases.
- **By hand, locally:** the consent page and Settings card at 1280×860 and 375×812 in both languages; MCP Inspector against the dev stack for the real flow and tools; an AI edit while the same note is open in the editor, and its Undo in History.
- **By you:** Claude Code locally (`claude mcp add --transport http --client-id claude-code notes http://localhost:9853/mcp`), and Claude and ChatGPT after a release, since cloud apps need the public server.

## Choices you may want to change

- "Read and edit" is preselected; deleting always has to be chosen.
- A password change disconnects the AI apps and access tokens too (like other sessions).
- Access tokens stop working after 180 days without use, like the other connections.
- Left out for now: "Undo this change" as a tool (see above), a per-user switch for admins, automatic client lookup (once OpenIddict supports it).
