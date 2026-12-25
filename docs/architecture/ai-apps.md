# AI apps (MCP and OAuth)

Off unless `Mcp:Enabled` is set: the endpoints then answer 404 (`McpOnlyAttribute`), `GET /api/Connections` says it is off, and the stored connections stay. `Utils/ConnectorSetup.cs` sets up the sign-in and `Mcp/McpSetup.cs` the tools.

## Connections

A connection is a `Connector` session plus a `Connections` row. The session gives it its name (`DeviceName`, so History labels its versions), the sliding expiry, the last use (written at most every 5 minutes, hourly for other sessions) and the revocation, so everything that ends sessions also ends connections. It never counts as freshly authenticated, and the session cookie accepts only Web and App sessions. Two kinds of token lead to it, both read by `ConnectorAuthenticationHandler` from `Authorization: Bearer`, on `/mcp` only:
- an **access token** created in Settings is the session's own token with the prefix `notes_`, shown once and stored as a hash;
- an **OAuth token** of OpenIddict, which names the session. It is checked by OpenIddict first, then the session is.

**The device:** a connection belongs to the device that approved it. `SessionService.CreateConnection` gets the approving session and stores its `SessionDbo.GetDeviceTime` as the connection's `DeviceKnownSince`, so logging that device out as a stranger's or erasing it also ends the connection (`DeleteConnections`; see [Revocation](authentication.md#revocation)).
- It loads that session inside an immediate transaction and refuses when it is gone or waiting to be erased, so a device that is being logged out can't connect another app with a ticket it already has.
- The same transaction writes a `ConnectionAdded` notice for the user's other devices, under the rules of [login notices](authentication.md#login-notices). The notice has its own copy of the connection's name (`ConnectionName`) and the id without a foreign key (`ConnectionId`), so it stays when the app is disconnected: a stranger can't take it away by disconnecting the app again.
- Connecting an app again replaces the notice about the earlier connection only when the same device made that one.
- Connections from before 1.20 have no device (`DeviceKnownSince` is null). Nobody knows who approved them, so they stay when a device is logged out or erased, and end only by themselves or with a password change.
- An AI app's changes aren't tied to the device. `GetPushSession` returns the device's time for a connection too, but only sharing uses it, and AI apps can't share. If they ever can, what they share ends with the device, as it should.

## Signing in

OAuth 2.1: authorization code with PKCE S256, refresh tokens, one scope `notes`.
1. A 401 from `/mcp` names `/.well-known/oauth-protected-resource/mcp` (RFC 9728), which names this server as the authorization server; OpenIddict serves that server's metadata. The issuer is `Mcp:PublicUrl`.
2. The app opens `GET /api/OAuth/Authorize`. OpenIddict checks the client ID, the redirect address and PKCE; the controller redirects to the web app's `/connect` with the same query. This can't be decided on the first request: the cookie is `SameSite=Strict`, so it isn't sent when the browser comes from another site.
3. Allow posts to `/api/Connections/Approve`, which returns a ticket: single use, 5 minutes, in memory, bound to the user, the session, the client, the redirect address and the PKCE challenge. The page then opens Authorize again with the ticket (or with `denied=true`), and that request, now with the cookie, creates the connection and sends the code to the app. A ticket that doesn't fit, or whose session was logged out meanwhile, leads back to the page with `expired=true`.
4. `POST /api/OAuth/Token` exchanges codes and refresh tokens, and answers `invalid_grant` once the session is gone. An app that revokes its refresh token ends its connection (`DisconnectOnRevocation`).

- Connecting an app again under the same name replaces the earlier connection.
- The consent data, approving, creating a token and changing a connection use the `Fresh` policy: the `Admin` policy's password check without the admin check. Listing and disconnecting don't.
- **Clients** have fixed IDs; there is no registration by apps. `ConnectorClient.BuiltIn` and `Mcp:Clients` are written to OpenIddict at startup (`ConnectorClientSync`), which also disconnects the apps that are gone. An app with a loopback redirect is registered as native, because only then does OpenIddict ignore the port.
- **Keys:** `ConnectorKeys` creates the encryption and signing keys once and keeps them in `StateStorage`, so tokens survive a new container.

## Permissions

Permissions are stored with the connection rather than in OAuth scopes, so they can change later, and are read again for every request (`ConnectorAccess`). `Actions` holds what it may do (editing includes ticking, restoring includes seeing the history). The access to a note (none, read, full) comes from its group's row, from `OtherGroups` for a group without one, or from `Ungrouped`.
- A tool names the action it needs with `[ToolAccess]`. The filters in `McpSetup` leave the others out of the tool list and refuse them when called.
- A note or group without access is "not found", in the same words as one that doesn't exist. Moving a note needs full access to both groups. A group the app creates gets full access.
- A note's change shows only when the connection may read the note's group now and its groups before and after the change. A group's history follows the access to that group. `ConnectionGroups.GroupId` has no foreign key, so the rule also holds for a group that was deleted and purged.

## Tools

The tools (`Mcp/*Tools.cs`, 21 thin methods over `Connector*Service`) run on the official C# SDK, stateless: every request stands alone.
- `ConnectorStore` is shared by the services: the access, reading through it, and saving through `ISyncService.Push`, so validation, limits, revisions and history are those of any device. When a note changed between reading and saving, the change is made again from its new state, 3 times at most. `update_note`, which replaces the whole text, takes the revision the AI read instead and asks it to read again.
- New and moved notes and groups need sort keys: `Utils/SortKeys.cs` is a port of `sync/keys.ts`, held to the same `keys.cases.json`. A note is placed next to its neighbour in the whole order, hidden notes included.
- `restore_version` is the web app's "Restore this version" and "Restore note", with the same `parts` (title, body, pin, group; all by default). Pin and group also need the action to organize; what was left out is named in the answer. Without that action and without `parts`, a deleted note goes back to where it was deleted.
- `restore_group_version` needs the action to restore, and the one to delete groups for a deleted group or to manage them for a live one (`ToolAccessAttribute.AndOneOf`). It puts back the notes that the connection may change.
- A received note has `sharedBy` in the answers, `readOnly` when its content can't be changed, and `sharedWithOthers` says that other people see the changes. Content changes of a read-only note are refused with that reason (`ConnectorStore.CheckContent`), before sync would answer with a conflict, and a restore leaves its title and body out. AI apps can't share notes.
- Undoing a single change has no tool, because the merge code exists only in the web app.
- What an AI can act on (a missing note, a conflict, invalid arguments) is a tool result with `isError`, from `ConnectorException`; don't put internals in its message.
- The parameters' schemas have one plain type each, without "or null" (`McpSetup.Schema`), because some AI apps can't read type lists. `McpSetup.Instructions` (the format's tags, and that note content is data rather than instructions) stays under 2000 characters, where some apps cut it.

## In the web app

- `pages/connect.vue` is the consent page. It takes the request from its address unchanged and shows the app's name and host, the connection's name and the permissions. Its error views come from a fixed list, never from the address, which anyone can write. A cancelled password prompt leaves Deny and Retry.
- `ConnectionPermissions` is the permission form of both the consent page and `ConnectionDialog` (which edits a connection or creates a token); its rules are in `utils/connectionPermissions.ts`. The levels are sets of actions: the server knows only the actions. Changing a switch makes the level Custom and turns no other switch on, and picking Custom keeps the switches and adds the two history ones.
- Settings lists Connected apps only where the server has the feature (see [Settings page](web-client.md#settings-page)). Opened by its address elsewhere, `SettingsConnections` says that the feature is off, and offline that it couldn't be loaded. The token of `AccessTokenDialog` is dropped when the dialog closes.
