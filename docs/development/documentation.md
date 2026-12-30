# Documentation

The documentation is Markdown in `docs/`, one page per topic. It can be read on GitHub, and as a site with a menu and a search at https://pegoth.github.io/Notes/. `README.md` in the repo's root is only the front page: what Notes is, how to start it, and where to read on.

| In `docs/` | What it holds |
|---|---|
| `guide/` | For users and server owners: the features, running the server and its settings, the apps, the text format. |
| `development/` | Setting up, tests, conventions, Android, releases, and this page. |
| `architecture/` | How the pieces work, one page per area. |
| `changelog.md` | One entry per release. |
| `internal/` | Working notes: what was checked for each release, and what was learned on the way. They are in the repo, but not on the site. |
| `public/` | The images, and the icon of the site. |
| `.vitepress/` | The site's menu and settings (`config.mts`), and its styles and the popup for the images (`theme/`). |

- **Keep pages small:** a page that covers two topics, or grows well past 20 KB, is split.
- **A new page** goes into the menu in `config.mts`, too.
- **Links between pages** are relative and keep the `.md`, such as `../guide/server.md#encrypting-the-database`, so they work on GitHub and on the site. Headings have the same anchors in both. Building the site fails when a linked page doesn't exist, but it doesn't check anchors or images.
- **Plans** of features that are being worked on aren't documentation: they go in `plans/` in the repo's root, and are deleted once their decisions are in these pages.

## The site

[VitePress](https://vitepress.dev) makes the site. In `docs`:
- `bun install` once, then `bun run docs:dev` shows the site at http://localhost:5173/Notes/ and follows every change.
- `bun run docs:build` builds it into `.vitepress/dist`, and `bun run docs:preview` shows that build at http://localhost:4173/Notes/.

This is the alpha of VitePress 2 (`vitepress@next`, for Node 22 or later), which VitePress's own guide installs: version 1 needs Vite 5, which gets no security fixes any more. `bun.lock` keeps the exact version. A newer alpha can change how the pages look, so check them after an update.

`docs.yml` publishes it on GitHub Pages when a push to `master` changes something in `docs/` (other than `internal/`), so the site describes the released version. It can also be started by hand on GitHub's Actions page. The repo needs one setting for it: Settings → Pages → Source → "GitHub Actions".

VitePress reads the pages as Vue templates, so an HTML tag or double braces in a text need backticks. `config.mts` turns the paths and heights of the images into the site's.

[PhotoSwipe](https://photoswipe.com) shows the images in a popup (`theme/imagePopup.ts`). It is loaded on the first click on an image. When that fails, the click opens the image itself. PhotoSwipe takes texts as HTML, so give it the descriptions only as `textContent`.

GitHub doesn't see the packages of the docs, so it doesn't warn about vulnerabilities in them: `bun audit` in `docs` does. It is part of [making a release](releases.md#making-a-release).

## Images

The screenshots in `docs/public/images/` show the features in the [guide](../guide/features.md), each under the feature it shows. A new feature gets an image, and a change to a feature's look replaces the images that show it.
- **Names:** `<feature>[-<detail>][-phone].png`, such as `history.png`, `history-undo.png`, `checklist-editor-phone.png`. Settings cards are `settings-<card>.png`. Keep a name when its image is replaced, so the pages need no change.
- **Data:** a database of its own, so `dev.db` keeps the test data: start the API with the `Database` setting pointing elsewhere (`$env:Database = "C:/temp/demo.db"`) and `bun dev`, log in as `admin`, and paste `docs/development/demo-data.js` into the page's console. Its comments list the edits the History and Admin images need. Use that data (and add to it) rather than test notes, so the images look alike.
- **Shots:** the web app at 1280×860 (Playwright, headless, or the built-in browser), English and the light theme unless the image is about the theme or the language, no mouse hover or tooltip, and the sync status green. Phone shots are 375×812 at a device scale factor of 2, in a mobile context. A single card is an element screenshot of it.
- **The bell** is empty in every image that isn't about it: a login of a second session puts a notification there, so answer it first, or take the image as a new user. The images of sharing need a second database (see the comments of `demo-data.js`).
- **Android shots** (`android-*.png`): the emulator (see [Android](android.md)) running a Debug build against the same stack, logged in as `admin`, with the three widgets placed (Group: Work, Note: Pancakes). Take them with `adb exec-out screencap -p` (1440×3120), then scale whole screens to 750 px wide, and crop widgets out of the home screen at 0.6 (the wallpaper makes full home screens large), with `System.Drawing` in PowerShell.
- **On a page** they are thumbnails that link to the full image: `<a href="../public/images/x.png"><img src="../public/images/x.png" alt="…" height="140"></a>`, all of a feature's images in one `<p>`. On the site a click opens the image in a popup, with its `alt` as the description and the other images of the `<p>` before and after it; on GitHub it opens the image. These are the paths GitHub needs; `config.mts` turns them into the site's. They are sized by height, so a row lines up: 140 px for screenshots and 90 px for the wide Settings cards (three fit in a row, also in the site's column of 688 px), 260 px for the overview in `README.md` and on the site's start page.
