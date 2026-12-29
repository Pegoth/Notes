# Client notes

Things learned while building the web app that the other pages don't say.

- The drawer's `v-list` uses `v-model:opened="appStore.openedMenuGroups"` with `open-strategy="multiple"`: the default `"list"` strategy closes every group when an item is selected, and an active router-link item counts as selected on page load. Check the Vuetify docs (or ask the user) before replacing a Vuetify component with a hand-made one.
- VueUse 15's `useNow` has no `interval` option; pass `scheduler: callback => useIntervalFn(callback, ms)`.
- `vite.config.mts` sets `build.chunkSizeWarningLimit: 1000` (kB). The main chunk is about 717 kB (246 kB gzipped) and every page needs it, so splitting it wouldn't speed up the first load; the user chose to silence the warning. Revisit only if it nears 1 MB.
- `PasswordField` puts its eye toggle in the `append-inner` slot rather than using `append-inner-icon`, because Vuetify names a clickable input icon `"<label> appended action"` with no prop to change it. Do the same for any other clickable field icon.
- `vue-draggable-plus` declares its component props without types, so a bare boolean attribute arrives as `""` (falsy). Bind booleans explicitly (`:delay-on-touch-only="true"`).
- The editor's model is deeply reactive: `NoteEditorDialog.fieldsOf` unwraps the checklist with `toRaw`, and `ChecklistEditor` runs the tree operations on `toRaw(props.items)`, so what reaches IndexedDB holds no proxies (`DataCloneError`).
- In a `v-for` over many components, bind the same handler function to every item and let the child's event carry the id: an inline arrow is a new function on every render, so every row re-renders (with 2000 checklist entries that was most of a keystroke).
- Checklist rows have `content-visibility: auto`: without it the dialog's flex layout re-measured every row on each keystroke (about 90 ms with 2000 entries, now about 8 ms).
- Vuetify 4 puts its styles, utility classes included, in cascade layers without `!important`, so a component's scoped rule beats them (`flex-grow-1` did nothing on an element whose scoped CSS sets `flex`). Use a modifier class of the component instead.
- A template ref on a component inside `Tooltip`'s activator slot stays null; `NoteEditorDialog` finds its Close button by the `note-editor__close` class.
- Vuetify's `mobile` is anything below 1145 px, so `Tooltip` uses its long-press version in narrow desktop windows too. That version makes its menu on the first press, because a note can have thousands of links.
- A click outside a `v-menu` closes it and also reaches what is under it. The menus of the top bar have `scrim="transparent"`, whose invisible layer takes that click.
- Ad blockers hide elements by class. Fanboy's Social and Annoyances lists have general rules for share buttons, which hid the icon `mdi-share-variant` and our own class `share-list` (the people a note is shared with) until 1.18.1. Don't use `mdi-share`, `mdi-share-variant`, or classes and ids like `share-list`, `share-links` or `shareLink`; `mdi-share-variant-outline` is fine. Before naming something about sharing, look for `##.<name>` in https://easylist.to/easylist/fanboy-annoyance.txt.
- vue-i18n reads a `|` in a message as the start of its plural, besides the braces of a placeholder: pass such characters as parameters (`FormatHelpDialog`).
- A component that emits its text calls the event `update:text`, with a `text` prop: ESLint wants kebab-case events and rejects `update:modelValue` in `defineEmits`, and `defineModel` can't pass a second argument, which the table grid needs.
- `virtual:pwa-register` is a no-op stub in `bun dev` and vitest, so no service worker is registered there.
