# Account security

How accounts are protected, and what to do when a device is lost. Each user sets this up in Settings → Account.

## Two-factor authentication

It is off until a user turns it on for their own account, in Settings → Account:
1. **Turn on** asks for your password, then shows a QR code to scan with an authenticator app (any that supports time-based codes, such as Google Authenticator, Ente Auth or Aegis), and the same key as text for an app on the same device. The QR code is drawn in the browser; the key goes to no other service.
2. Enter the code that the app shows. You can also log out your other devices and connected AI apps here; otherwise they stay logged in.
3. Save the ten recovery codes: they are shown only once, and each works once in place of a code.

From then on:
- Logging in asks for a code after the password. Each code works once, and the code before and after the current one are accepted too, for a phone whose clock is a little off.
- The later prompts (for the Admin page and for connecting an AI app) ask for a code instead of the password, or for a [passkey](#passkeys). Changing the user name or password still needs the current password.
- Devices that are already logged in, the widgets and connected AI apps keep working without a code.
- **Turn off** and **New recovery codes** in Settings need the password and a code.

If you lose the authenticator app, log in with a recovery code, turn two-factor authentication off with another one, and turn it on again with the new app. Without recovery codes, an admin can turn it off for you on the Admin page (the shield with a key in your row). An only admin who lost both sets `RESET_TWO_FACTOR` to their user name in the container's environment, recreates the container, logs in with the password alone, and removes the variable again.

How the key is stored, and why encrypting the database matters for it, is in [Encrypting the database](server.md#encrypting-the-database).

## Passkeys

A passkey lets you log in with what unlocks your phone or computer: a fingerprint, your face, or the PIN. Your device or password manager keeps the key and uses it only after you unlock it. The server stores only a public half, which is of no use to someone who steals it, and a fake site can't use your passkey, because it works only for the address it was made on.

**To add one,** open Settings → Account → **Add a passkey** and enter your password (and a code, with two-factor authentication). The device then asks where to keep it, such as Google Password Manager, Bitwarden or Windows Hello. One passkey is enough for every device that shares the password manager, for example for the Android app and the phone's browser.

**Log in with a passkey** is then a button on the login page, without typing a user name.
- With [two-factor authentication](#two-factor-authentication) on, the login still asks for a code afterwards. **Ask for a two-factor code after a passkey when logging in** in Settings turns that off, and needs the password and a code.
- The later prompts (for the Admin page and for connecting an AI app) have a **Use a passkey** button, which replaces the password or the code.
- The password stays: you need it to change it or the user name, to add a passkey, and to turn two-factor authentication on or off.
- Anyone who can unlock the device can use its passkeys, so someone who knows your phone's PIN can log in as you.

**Your other devices get a [notification](web-app.md#notifications)** when a passkey is added. If it wasn't you, delete the passkey and change your password.

**Passkeys are deleted** with the bin next to them, and by these:
- a password reset by an admin or with `RESET_PASSWORD` deletes all of the user's;
- **Log it out** on the notification about a new device, and logging out a [lost device](#lost-devices-and-new-logins) with **Also delete the notes stored on it**, delete those that were added on that device.

Changing your own password keeps them. Your password manager may still offer a deleted passkey until you delete it there too.

**If there is no button,** the server has passkeys turned off, the page isn't opened over https by a name, the browser is too old, or the Android app is older than 1.7.0. If the app says that it can use passkeys only when your server can be reached from the internet, see [Passkeys on your server](server.md#passkeys-on-your-server).

## Lost devices and new logins

**If you lose a device,** log it out in Settings → Account → Sessions, and tick **Also delete the notes stored on it**. The device is logged out at once, and stays in the list as "Waiting to be erased" until it has deleted its notes; your other devices then say so. **Stop waiting for this device** ends the wait, and leaves the notes on it. The [passkeys](#passkeys) that were added on the device are deleted at once, and the [AI apps](ai-apps.md) that were connected on it are disconnected.
- **A browser** deletes its notes the next time Notes is opened there with a connection.
- **The Android app** does it also without being opened, when a widget refreshes in the background. It resets itself completely, the server's address included, and its widgets show that they are signed out. This needs version 1.6.0 of the app, with a widget placed and the refresh turned on.
- **It can't reach everything:** a device that never goes online keeps its notes, and so does a browser where Notes wasn't opened for 30 days (`Auth:WebSessionDays`), because it has forgotten its login by then. The server waits for a year. Changes that the device hadn't synced are lost.

A password change logs out all other devices too, but doesn't delete anything on them.

**When someone logs in on a new device,** your other devices get a [notification](web-app.md#notifications) with the browser or the phone's name, its address and the time, at once while Notes is open.
- **It was me** closes the notification on all your devices.
- **Log it out** ends that device's sessions, deletes the passkeys that it added, disconnects the AI apps that it connected, stops what it shared and offers to change your password. It asks first, because this can't be undone. If the device logs in again, the notification comes back.
- The new device never sees the notification about itself, and can't close it for the others.
- A device counts as new when it doesn't have the cookie of an earlier login, so clearing the cookies or using a private window makes one. The first login of an account gives no notification.

**When an AI app is connected or an access token is created,** your other devices get a notification too, with the app's name and the device it was done on.
- **It was me** closes it on all your devices.
- **Disconnect** ends the app's access at once, after asking, and offers to change your password: someone who could connect an app knows it, or can use one of your passkeys. The device itself stays logged in; changing the password logs it out.
- The notification stays when the app is disconnected some other way, so you still learn about it.

Notes doesn't know on which device an app was connected before version 1.20. Logging a device out doesn't disconnect those, so look through Settings → Connected apps yourself if you lost one.
