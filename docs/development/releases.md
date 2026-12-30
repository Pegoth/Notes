# Releases

## Versions

The version is set by hand in three places:
- the server: `<Version>` in `Notes.API/Notes.API.csproj` (reported by `GET /api/Info`);
- the web app: `version` in `Notes.Client/package.json`;
- the Android app: `ApplicationDisplayVersion` in `Notes.Droid/Notes.Droid.csproj`. Its version code comes from this version (1.11.2 → 1011002), so that the APKs of GitHub and Gitea can replace each other.

A release raises only the versions of the parts it changes. The Docker image carries the web app, so a web app change raises the server's version too: the server and the web app always share one (`v*` tags). The app has its own (`android-v*` tags).

Every change users would notice adds a line under `## Unreleased` in the [changelog](../changelog.md), in the same commit, saying which parts it changes (server, web app, Android app). Docs, CI and refactoring need none.

## Making a release

Features are committed to `dev`; a release takes everything on it to `master`.
1. On `dev`, run the formatting pass on the whole solution (see [Formatting](conventions.md#formatting)), raise the versions of the parts that changed, and turn `## Unreleased` into the release's entry: `## 1.6.0: server and web app (<date>)`, `## Android app 1.6.0 (<date>)`, or one entry when both have the same version. Leave an empty `## Unreleased` above it. Run `bun audit` in `docs`, which GitHub's alerts don't cover (see [The site](documentation.md#the-site)). Commit and push `dev`.
2. Merge `dev` into `master` with a merge commit (`git checkout master`, `git merge --no-ff dev`).
3. Tag the merge commit, `vX.Y.Z` and/or `android-vX.Y.Z`, and push `master` and the tags (`git push origin master vX.Y.Z`). The tags start the workflows below.
4. Update the Status section of `CLAUDE.md` (what is released) and `docs/internal/release-checks.md` (what was checked, and what wasn't) in a commit on `master`, push it, then fast-forward `dev` to `master` and push `dev`.
5. Once `build_deploy.yml` is done, pull the new image and recreate the container. Phones get the new app from its own update check once `android.yml` is done.

## Tags and workflows

- `vX.Y.Z` runs `build_deploy.yml`: the server's and the client's tests side by side, then the image `ghcr.io/pegoth/notes:X.Y.Z` and `:latest`. A manual run tags the image with the branch name instead (never `latest`).
- `android-vX.Y.Z` runs `android.yml`: the signed `notes-X.Y.Z.apk`, uploaded as an artifact and attached to a GitHub Release. A manual run builds `notes-<csproj version>-<run>.apk` as an artifact only.
- Pushing a branch builds nothing, except that a push to `master` with changes in `docs/` publishes the documentation (`docs.yml`, see [The site](documentation.md#the-site)).
- Actions of others than GitHub are pinned to a commit, with the version in a comment, because a tag can be moved to other code and these jobs hold tokens. To update one, take the commit of the new version's tag (`git ls-remote https://github.com/<owner>/<repo> 'refs/tags/v1.2.3*'`; the `^{}` line, if there is one).
- The self-update offers only tagged releases with an asset named `notes-<version>.apk`, so keep that name.

## GitHub and Gitea

The repository is on GitHub and on a private Gitea server, and each builds every release by itself, without the other:
- `git push origin` pushes to both, because `origin` has two push addresses (`git remote -v`). Fetching asks GitHub; the remote `gitea` is for fetching from Gitea.
- GitHub runs the workflows in `.github/workflows`, Gitea only those in `.gitea/workflows`. **Change both together.** The ones for Gitea have the same names and do the same, but use no actions (`uses:`), because those would come from GitHub. There is none for the documentation, since Gitea has no Pages.
- The APK of a tag is attached to a Gitea release, that of a manual run is put into Gitea's packages (`notes-android`). `android.yml` needs the secrets [below](#android-releases) on Gitea too. The app looks for updates on GitHub, whichever of the two built it.
- On Gitea the image is `<Gitea's host>/pegoth/notes`, with the same tags. `LogWrapper` comes from Gitea's own packages there (`NUGET_SOURCE` in the `Dockerfile`).
- Gitea needs the secret `PACKAGE_TOKEN`, a Gitea token that can read and write packages, because a workflow's own token can only read them. It is set once for the whole account.

## Docker image

The image build restores `LogWrapper` with the workflow's `GITHUB_TOKEN`, so the GitHub repo must be allowed to read that package (the package's settings → "Manage Actions access"). The token is passed as a build secret (`nuget_pass`), never as a build argument, which the image's history would show. To build the image locally, pass a GitHub user, and a token that can read the package in an environment variable:
```powershell
$env:NUGET_PASS = "<token>"; docker build --build-arg NUGET_USER=<github user> --secret id=nuget_pass,env=NUGET_PASS -t notes .
```

## Android releases

`android.yml` needs these repository secrets (Settings → Secrets and variables → Actions):

| Secret or variable | What it is |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | The release keystore, base64-encoded. Without it the run fails. |
| `ANDROID_STORE_PASS`, `ANDROID_KEY_PASS` | The keystore's password (a PKCS12 store has one, so both are the same). |
| `UPDATER_TOKEN` | The GitHub token the app reads its releases with. Without it the run warns, and the APK has no updater. |
| `NOTES_SERVER_URL` (a variable, optional) | The server the app opens by default. Without it the app asks for a server on its first start. The address ends up in the APK, which anyone who can download the release can read. |

**The release keystore** is created once, outside the repo (`*.keystore` and `*.jks` are git-ignored):
1. ```powershell
   & "C:\Program Files\Android\openjdk\jdk-21.0.13.1\bin\keytool.exe" -genkeypair -v -keystore notes.keystore -alias notes -keyalg RSA -keysize 4096 -validity 36500 -storetype PKCS12
   ```
   The alias must be `notes`.
2. Keep `notes.keystore` and its password in a password manager, with a backup elsewhere. Losing either means a new signing key, and every phone must then uninstall the app, which removes its widgets.
3. Copy it as base64 into the `ANDROID_KEYSTORE_BASE64` secret:
   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("notes.keystore")) | Set-Clipboard
   ```

**The updater token** is a fine-grained personal access token with access to this repository only and the single permission *Contents: Read-only*. CI passes it to MSBuild as the environment variable `UpdaterToken`, so it never appears on a command line, and it ends up inside the APK, where anyone with the file can read it. When it expires or is revoked, the app can't update itself: create a new token, replace the secret, and install the next APK by hand once.
