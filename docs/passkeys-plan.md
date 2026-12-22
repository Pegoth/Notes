# P26: Passkeys (log in with fingerprint, face or screen lock)

The plan the user approved on 2026-12-22 ("you" is the user, "I" is Claude Code). Its decisions are folded into the other docs at the end; until then this file wins where they differ.

## Progress

| Step | State |
|---|---|
| P26.0 the check on the phone | done (2026-12-22): it works, without Google's libraries |
| P26.1 server: `RESET_PASSWORD` | done (`PasswordResetService`, documented) |
| P26.1 server: passkeys | done |
| P26.2 web app | done |
| P26.3 Android app | done |
| P26.4 finish | done: docs, images, security review, formatting pass, all tests |

Released on 2026-12-22 as server and web app 1.16.0 and Android app 1.7.0. Left for the user: updating the container, and trying the real app on the phone.

**Known so far:**
- The phone check: Android 17, Pixel 7 Pro, WebView 159. Google's checker linked the test app to the server, and creating and using a passkey worked in an app that learned the server's address at run time. Bitwarden kept the passkey. The answers named the app's certificate as the origin, and the screen lock was checked.
- A prompt closed in Bitwarden reaches the page as `NotReadableError`, not as `NotAllowedError`. A failed check of `assetlinks.json` does too, so the app's message names both.
- The test app (`link.pegoth.passkeytest`, outside the repo) on the emulator: with `WebAuthenticationSupportForApp` the WebView opens Android's own passkey dialog, with `Xamarin.AndroidX.WebKit` alone and no `androidx.credentials`. A cancelled dialog reaches the page as `NotAllowedError`. Nothing can succeed there without a Google account.
- Google keeps a failed read of `assetlinks.json` for about 10 minutes (`maxAge` of its checker), so the file must be there before the first try.
- The release certificate's SHA-256 fingerprint, read from `notes-1.6.0.apk`: `31:D1:BC:23:6F:BC:DA:C3:39:FB:56:A6:20:92:D5:53:F8:7C:10:28:C3:C9:0F:63:F6:AD:5D:B0:0F:56:2F:EC`.

## Context

You want to log in with your fingerprint, face or whatever else unlocks the phone instead of the password, and to use the same instead of the 2FA code when Notes asks you to confirm. You decided:
- a server's owner can turn the whole feature off with the environment variable `DISABLE_PASSKEYS`, because Google has to read a small file from the server;
- logging in with a passkey still asks for the 2FA code, unless the user turns that off in Settings;
- it is fine that someone with your phone and its PIN gets into the Admin page;
- an environment variable is the way back after a forgotten password;
- no app lock (asking for the fingerprint every time the app opens).

A passkey is a key that the phone or PC keeps for one website and uses only after you unlock it. The server stores only the public half, which is of no use to a thief. My trial outside the repo showed that .NET 11's own passkey code works without the rest of ASP.NET's user system, so the server needs no new package.

The result will be on `dev`, ready to release as server and web app 1.16.0 and Android app 1.7.0. Passwords and codes keep working as before.

## How it will work

| Where | What it asks for |
|---|---|
| Logging in | The password as today, or the new button "Log in with a passkey". With 2FA on, both then ask for the code. |
| Admin page, connecting or changing AI apps | The password or the code as today, or the new button "Use a passkey". |
| Adding a passkey | The password, and a code with 2FA on. |
| Turning the 2FA question for passkey logins off or on | The password and a code. |
| Turning 2FA on | The password, always. Today a recent login is enough, and a passkey login would count as one. |
| Changing the password or user name, turning 2FA off, new recovery codes | As today. A passkey never replaces the password here. |

- **Settings → Account** gets a Passkeys card: the list (name, added, last used), Add, Delete, and with 2FA on the switch "Ask for a two-factor code too", which is on by default.
- **One passkey is enough for the phone:** it works in the app and in the phone's browser, and Google syncs it to your other Android devices.
- **Your other devices show a notice** when a passkey is added, like the one for new logins.
- **Passkeys are removed for you in three cases.** "Log it out" on a login notice removes those added on that device. Logging out a lost device with "Also delete the notes stored on it" does the same. A password reset, by an admin or with `RESET_PASSWORD`, removes all of that user's. Changing your own password keeps them, and the dialog says so.
- **A server that isn't reachable from the internet** can use passkeys in browsers, but not in the Android app, whose error message says why. Everywhere they need https and a host name: a server opened by its IP address shows no passkey button.

## The two environment variables

- **`DISABLE_PASSKEYS=true`** turns passkeys off for the whole server: the button, the card and the file for Google are gone. Stored passkeys are kept, and work again once the variable is removed. Without it passkeys are on.
- **`RESET_PASSWORD=<user name>`** is for an only admin who forgot the password. It is used like `RESET_TWO_FACTOR`: set it, recreate the container, log in, remove it.
  - The new password is the one in `DEFAULT_PASS`, so no second variable is needed. This is my choice, so say if you'd rather have a separate one. Here it must have 8 to 256 characters, like every new password.
  - It logs the user out everywhere and removes their passkeys, as an admin's reset does. 2FA stays on.
  - It works once. If you forget to remove it, a later restart doesn't reset the password again.

README will also name the ways without a variable: another admin resets the password, or an only admin who still has a passkey adds a second admin and resets it from there.

## Steps

### P26.0: a check on your phone, before anything is built

The one thing I can't test here is whether Google accepts passkeys in an app that learns the server's address only after it was built. [Google's guide](https://developer.android.com/identity/credential-manager/prerequisites) puts the address into the app. [Another self-hosted app](https://github.com/fiddur/aurboda/blob/develop/docs/passkeys.md) does without that and says passkeys work in it, but it isn't built around a web page like Notes.

1. I build a small test app outside the repo. It has its own name, so it sits next to Notes and changes nothing in it. You type your server's address into it, it opens the login page, and it has two buttons: create a test passkey, and use it.
2. You add a few lines to SWAG that serve the small file for the test app (I'll give you the lines), and install the app.
3. You press both buttons and send me the text it shows. Then you remove the lines, the app and the test passkey.

If it fails, I try once more with Google's two passkey libraries in the app (`androidx.credentials`). If that fails too, I stop, and we decide whether passkeys in browsers alone are worth it.

### P26.1: server

**`RESET_PASSWORD`** comes first, in a commit of its own, because it also works without passkeys. It is a block in `Notes.API/Program.cs` after the one of `RESET_TWO_FACTOR`.
- One new method sets the password and ends all sessions (later it also removes the passkeys). `AdminController.ResetPassword` uses it too.
- To work only once, the server keeps the user's id and the new password's hash in `StateStorage` (a new key in `Notes.Persistence/Constants/StateKeys.cs`). It skips the same user with the same password, and a start without the variable forgets them.
- The log says what was done, or why nothing was: no such user, or `DEFAULT_PASS` missing, too short or too long. For an unknown user it doesn't show the variable's value, which may be a password entered in the wrong place.

**Turning passkeys off, and own builds of the app:**
- `DISABLE_PASSKEYS` is read in `Program.cs`, like `DATABASE_KEY`. `true` or `1` turns passkeys off, `false`, `0` or nothing leaves them on, and anything else stops the start with a message. Turned off, a `PasskeysOnly` filter (the same idea as `Utils/McpOnlyAttribute.cs`) answers 404 on the passkey endpoints, `/.well-known/assetlinks.json` isn't served, and `GET /api/Info` and the passkey list say that the feature is off.
- `Passkeys:AndroidCertificates` (a list, empty by default) is a normal setting, in `Models/Configs/PasskeysConfig.cs` and checked at startup like `McpConfig.cs`: SHA-256 fingerprints of apps that people build and sign themselves. The release certificate's fingerprint is a constant in the code. It is public, because every APK contains it.

**Database:** one migration in `Notes.Persistence`, configured like `TwoFactorConfiguration.cs`.
- `Passkeys`: Id, UserId (cascade), CredentialId (unique), PublicKey, SignCount, Transports, IsBackupEligible, Name, CreatedAt, LastUsedAt?, DeviceKnownSince?. The last one ties a passkey to the device that added it, the way login notices do.
- `TwoFactors.PasskeysSkipCode` (false). It goes away with the row when 2FA is turned off, so the question is back when 2FA is turned on again.
- `NoticeKind.PasskeyAdded`.

**Checking passkeys:** `Notes.API/Services/PasskeyService.cs`.
- .NET's `PasskeyHandler<UserDbo>` does the cryptography. It needs `AddIdentityCore<UserDbo>()` and a small `IUserPasskeyStore<UserDbo>` over `NotesDbContext`, but no Identity tables or cookies.
- The screen lock is required (`UserVerificationRequirement`), and so is a passkey that is found without typing a user name (`ResidentKeyRequirement`). The user's id inside the passkey is `notes-user-<id>`.
- The passkey belongs to the host name of the request, so a proxy must pass `Host`, which README already asks for.
- Answers are accepted only from a page on that host (https, or localhost in development, on any port), or from an app signed with a listed certificate (`android:apk-key-hash:…`).
- The random challenge of each request is kept in memory for 10 minutes, the way `Services/ConnectionService.cs` keeps its `Models/Connections/ConnectionTicket.cs`, for one purpose and one session. Only a success uses it up, so the login page can send the same answer again with the 2FA code.

| Endpoint | Needs | What it does |
|---|---|---|
| `POST /api/Auth/Passkey/Options`, `POST /api/Auth/Passkey` | nothing (`login` rate limit) | Start and finish a login. With 2FA on it answers 403 `TwoFactorRequired`, like the password login. |
| `POST /api/Auth/Reauthenticate/Options` | session | Starts confirming; `Reauthenticate` then also takes a passkey's answer. |
| `GET /api/Account/Passkeys`, `DELETE …/{id}` | session | The list with the 2FA setting; removing one. |
| `POST /api/Account/Passkeys/Options`, `POST /api/Account/Passkeys` | session, password (and code) | Start and finish adding one. |
| `PUT /api/Account/Passkeys/AskForCode` | session, password and code | The 2FA question at passkey logins. |

- The new errors are 400 (`InvalidPasskey`, `UnknownPasskey`, `PasskeyExpired`), because the web app takes a 401 for an ended session.
- The sync protocol stays at 6: a page that isn't updated yet shows the new notice as a login with an OK button.

**Existing code that changes:**
- `AuthController.Login`: everything after the password check becomes a method that both logins use.
- `TwoFactorController.Confirm` (password, then code) is shared with adding a passkey. `Setup` takes the password instead of relying on a recent login, and the web app's setup dialog gets the password field in the same commit.
- `NoticeService.Answer`, `SessionService.RequestErase` and the shared password reset remove passkeys as described above.
- `Program.cs` serves `/.well-known/assetlinks.json` for the package `link.pegoth.notes`.

### P26.2: web app (`Notes.Client/src`)

- `services/passkeys.ts` (new): whether passkeys can be used here (https and a host name, a browser that supports them, in the Android app only when the app says so), the two browser calls, and a clear message for each way they fail.
- `pages/login.vue`: the button, the 2FA step after it, and a hint there that Settings can turn the question off. The page asks `GET /api/Info` whether the server has passkeys, and `stores/app.ts` keeps the last answer, like `connectionsEnabled`.
- `components/SettingsPasskeys.vue` and `PasskeyAddDialog.vue` (new), between the Account and Sessions cards in `SettingsSection.vue`. The name is filled in from the device. After a cancelled phone prompt, "Try again" doesn't ask for the password and code again.
- `ReauthDialog.vue`: the button "Use a passkey", when the user has one.
- `TwoFactorConfirmDialog.vue` gets the 2FA question as a third action, and `NoticeBanner.vue` the new notice with a link to the passkeys. `ChangePasswordDialog.vue`, `ResetPasswordDialog.vue` and `EraseDeviceOption.vue` get a sentence each.
- Every text in English and Hungarian ("azonosítókulcs"), and `models/api.ts` generated again.

### P26.3: Android app (`Notes.Droid`)

- `MainActivity.ConfigureWebView` calls `WebSettingsCompat.SetWebAuthenticationSupport(…, WebAuthenticationSupportForApp)` when `WebViewFeature` supports it. The package it needs is already there.
- `HelloMessage` in `Bridge/BridgeMessages.cs` gets `SupportsPasskeys`, like `OpensLinks`, so older apps show no button.

### P26.4: finish

- **Docs**, each in the commit of the step it describes: README (the feature, how to use it, the two variables and the setting, what to do after a forgotten password, what a proxy must pass on, and that passkeys must be added again if the server's address changes), ARCHITECTURE, DEVELOPMENT, CHANGELOG and CLAUDE.md.
- **Images:** new ones of the card and the login button. Every image that shows the login page or the Account section is taken again.
- **A security review of the whole change**, because this is login code. Then the formatting pass, build, type-check and all tests.
- **Commits** go to `dev`, one or more per step. After approval this plan goes into the repo as `docs/passkeys-plan.md` with a Progress section, and at the end I ask whether to delete it. Nothing is merged or released until you say so.

## How it is checked

- **Server tests:** `Notes.API.Tests/PasskeyTests.cs`, with a small software authenticator in `Infrastructure/`.
  - Adding, logging in and confirming work. Answers from a wrong site, app or user, without the screen lock, too late or sent twice are refused.
  - The 2FA question: its default, its switch, the lockout after wrong codes, and its return after 2FA was off.
  - The removals and notices, and 2FA setup refused without the password.
  - With `DISABLE_PASSKEYS` everything is gone, and it is back once the variable is removed. A wrong value stops the start.
  - `RESET_PASSWORD` (in `AdminTests.cs`) works once, and again after a start without it. It ends all sessions and keeps 2FA on. An unknown name, or a missing or short `DEFAULT_PASS`, changes nothing.
- **Browser:** Playwright, headless, with Chromium's virtual authenticator, at 1280×860 and 375×812 in both languages. Every row of the first table, a cancelled prompt, a removed passkey, the notice in a second session, a server with `DISABLE_PASSKEYS`, a login after `RESET_PASSWORD`, and the `publish:local` build without a violation of the content security policy.
- **Emulator:** the password login still works, the button and the card show, and a failed passkey gives a readable message. A passkey can't succeed there, because Google can't check `localhost`.
- **Your phone and server:** add a passkey, log in with it in the app and in the phone's browser, try the 2FA switch and the Admin page. This can be before the release, with a manual run of both workflows on `dev`, or right after it.

## What I need from you

1. **The check in P26.0**, about 10 minutes. If you'd rather skip it, say so: then I build everything first, and we find out at the end whether it works in the app.
2. **The fingerprint of the certificate that signs the app.** The file that Google reads has to name the one app that may use your site's passkeys, by its package name and this fingerprint. The server compares the same fingerprint at each login from the app. Without it passkeys work only in browsers.
   - The certificate comes from your `notes.keystore`, which I don't have and don't need, because every released APK contains its public half. I found none in your Downloads, Desktop and Documents folders, and the ones built in the repo are signed with a debug key.
   - So I'd download `notes-1.6.0.apk` (21.6 MB) from this repo's GitHub Release, read the fingerprint, and delete the file. It isn't installed or run. Approving the plan allows this.
   - If you'd rather do it yourself, run this in the folder with the keystore and send me only the line that starts with `SHA256:`. It asks for the keystore's password, which I don't need.
     ```powershell
     & "C:\Program Files\Android\openjdk\jdk-21.0.13.1\bin\keytool.exe" -list -v -keystore notes.keystore -alias notes
     ```
3. **At the end:** the go-ahead for the release, updating the container (copy `notes.db` first), and the check on your phone.
