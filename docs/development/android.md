# Android development

## Toolchain

Install it with the Visual Studio Installer (Visual Studio 2026 → Modify → ".NET Multi-platform App UI development"), not with `dotnet workload install`:

| Component | Brings |
|---|---|
| .NET MAUI for Android | the .NET Android workload, and Visual Studio's Android SDK Manager, Device Manager and debugger |
| Android SDK setup | the platforms, build-tools, platform-tools and cmdline-tools in `C:\Program Files (x86)\Android\android-sdk` |
| OpenJDK | Microsoft OpenJDK 21 in `C:\Program Files\Android\openjdk\jdk-21.0.13.1` |

- `dotnet build` finds the SDK and the JDK through the registry, so neither `ANDROID_HOME` nor `JAVA_HOME` is needed. The SDK's own `sdkmanager` and `avdmanager` do need `JAVA_HOME`, and `sdkmanager` needs an elevated shell.
- Keep a single `adb` on `PATH` (the SDK's `platform-tools`, which also has `sqlite3`): two versions keep restarting each other's server.
- Use a phone with USB or Wi-Fi debugging, or an emulator from Visual Studio's Device Manager (an API 35+ x86_64 image). If the emulator fails in its default GPU mode, start it with `emulator -avd <name> -gpu swiftshader_indirect`.
- The .NET MAUI extension may warn that `platforms;android-37.0` is missing, because the installer leaves out its `package.xml`. The build uses it anyway.

## Running and debugging

- Debug builds load the Vite dev server (`http://localhost:9853`), so run the API and `bun dev`, and forward the ports to the device: `adb reverse tcp:9853 tcp:9853` and `adb reverse tcp:9851 tcp:9851` (the VS Code task `android: reverse`; again after the emulator restarts).
- Build, install and start: `dotnet build Notes.Droid/Notes.Droid.csproj -t:Run -f net11.0-android` (task `android: run`). Add `-p:NotesServerUrl=http://localhost:9851` to load the `publish:local` build instead, or change the server in the app's Settings.
- Native breakpoints: the launch configuration "Android app" (.NET MAUI extension). Pick the device first with ".NET MAUI: Select Android Device".
- Logs: `adb logcat -s Notes:V WebConsole:V AndroidRuntime:E` (task `android: logcat`). The page's JavaScript: `chrome://inspect` (Debug builds only; the app must be in the foreground).
- Widgets: `adb shell dumpsys appwidget` lists the placed ones, and `adb shell dumpsys jobscheduler link.pegoth.notes` shows job 1 (the periodic refresh) and job 2 (the refresh button). `adb shell cmd jobscheduler run -f link.pegoth.notes 1` runs the refresh now.
- `-t:Install` and `-t:Run` force-stop the app after installing, which cancels its jobs until a widget updates. To test what an update does, install a Release APK with `adb install -r` instead (a Debug APK keeps its assemblies outside the APK and crashes when installed that way).
- A sharing link as the browser hands it over: `adb shell "am start -a android.intent.action.VIEW -c android.intent.category.BROWSABLE -d link.pegoth.notes://open --es link 'http://localhost:9853/share#<token>'"`.
- Erasing the device (Settings → Sessions on another device) also deletes the assemblies of a Debug build, which live outside its APK, so the app no longer starts, and so does `adb shell pm clear`: uninstall it, then install it again (without the uninstall, the build believes they are still there). A Release build starts as after a fresh install.
- An APK signed with another key can't update the installed one: Android uninstalls first, which removes the login and the placed widgets. Debug builds are signed with the machine's debug keystore, CI builds with the release keystore.
- Release builds (`dotnet publish Notes.Droid/Notes.Droid.csproj -c Release -f net11.0-android`, with the signing properties of `android.yml` for a signed APK) are trimmed and not debuggable: use logcat and screenshots. They have no server unless built with `-p:NotesServerUrl=...`, so a fresh install asks for one.
- Airplane mode doesn't cut an emulator off from the PC, because `adb reverse` runs over adb. To make the server unreachable, remove the reverse (`adb reverse --remove tcp:9851`).

## Testing the self-update locally

The updater can be pointed at a fake GitHub: build Release APKs with `-p:UpdaterToken=test-token -p:UpdateApiUrl=http://localhost:9860` and rising `-p:ApplicationVersion` and `-p:ApplicationDisplayVersion`, serve `/repos/Pegoth/Notes/releases`, `/releases/assets/{id}` (a 302 redirect) and the APK from a small local server, and `adb reverse tcp:9860 tcp:9860`. A Release build can't reset its 6-hour check interval, so use Settings → Check now.
