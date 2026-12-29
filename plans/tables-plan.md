# Tables, tick boxes and calculation formats

## Progress

| Part | State |
|---|---|
| Plan | Approved by the user on 2026-12-29 |
| 1 Parsers and calculator | Done: both parsers agree on the shared cases and on 6000 random texts |
| 2 Drawing and ticking | Done: checked in cards, checklists, the preview, read-only notes and public pages |
| 3 Merging | Done: also checked with two sessions that changed the same table offline |
| 4 Table button and dialog | Done, in one commit with part 5: checked at desktop and phone width, in texts and in entries |
| 5 Grid in the editor | Done: checked with keys, pasting, formats, undo, changes from elsewhere, the setting off, and the emulator's keyboard (its Next key goes to the next cell; an empty last row goes away when the way leads out of it) |
| 6 Help | Done: every link of the list checked, also at phone width and in Hungarian |
| 7 Widgets | Done: checked on the emulator, also resized, dark and in Hungarian; numbers are never cut |
| 8 AI apps, docs and images | Done |

**Open items:** run all tests and the C# formatting: the width option (`full`, `fit`) was added while the user was running the app, so it was only type-checked, linted and checked in the browser. the user tries the grid with the keyboard of their own phone. A release (server and web app, and the Android app) when they ask for one; then this plan can go.

## Context

Notes can't show anything in columns yet. You asked for tables, looked at five sketches and chose **A** (table tags, with a Table button and a grid in a dialog) together with **C** (the table is a grid inside the note's editor, which a device can turn off). Your list and your four answers add tick boxes in every text, calculations with cells, a number format for calculations, and a command list at the top of the help.

Everything stays plain text with tags: no change to the database, the API or the sync protocol, and no new packages.

## The syntax

### Tables

```
${table:sortable/rows}
Item  | Qty  | Price | Total                    | Bought
---   | ---: | ---:  | ---:                     | :---:
Milk  | 2    | 450   | ${calc:[Qty]*[Price]}    | [x]
Bread | 1    | 620   | ${calc:[Qty]*[Price]}    | [ ]
---
Sum   |      |       | ${calc:sum(above):#,##0} |
${/table}
```

**Alignment** is your answer A. The question drew the example as a table instead of showing what is typed, so here it is again: the line below the header has one part per column, as in Markdown.

```
---      left (the default, also for numbers)
:---:    center
---:     right
```

- **Options** go in the tag, separated by `/`, in any order:
  - look: `grid` (default), `rows` or `stripes`
  - width: `full` (default) or `fit`, only as wide as its cells (added on 2026-12-29, as the user asked)
  - wider than the screen: `scroll` (default) or `wrap`
  - `sortable` (not sortable by default)
  - An unknown option, or two of the same kind, leaves the tag as typed, as every wrong tag does today.
- Both tags are alone on their lines. A row is one line, with `|` between the cells. `\|` is a pipe inside a cell; in the grid you just type `|`.
- A `---` line after the first row makes that row the header. As the table's first line it means "no header". Further down it draws a line across, for example above a totals row.
- All formats work in cells. A slider needs a line of its own, so it can't be in a table, but calculations in cells can use the note's sliders.
- A table has at most 50 columns, which protects against hostile shared notes.

### Tick boxes, in every text

```
[ ] Call the bank      a tick box
[x] Buy milk           a ticked one
\[ \] or \[x\]         the plain text [ ] or [x]
```

- They work in text notes, in the texts of checklist entries and in table cells, also beside other text. A click changes only that one character.
- They stay plain text in code, in addresses, in a link's text and in titles.
- I take "always" literally: `list[x]` gets a tick box too, unless it is in code or has the backslash.
- The backslash counts only at a tick box, so `C:\[old]` and all other backslashes stay as typed.
- Checklists you once converted to text have `[ ]` and `[x]` in front of their lines, so those can now be ticked.
- In read-only notes and on public pages the boxes only show their state.

### Calculations

- **In a table:** `[Price]` is this row's cell in the column with that header, and `[3]` the one in the third column. `sum`, `avg`, `count`, `min` and `max` take `above` (up to the next line across) or `left`.
- **Numbers in cells** may have a unit or a currency, a decimal point or comma, and spaces between thousands (`1 250,50 Ft`). An empty cell counts as 0. A cell that should be a number but can't be read as one gives "calculation error", never a silently wrong sum.
- **Format**, after a second colon, in any calculation:

```
${calc:1234.5}             1234.5     as today
${calc:1234.5:0.00}        1234.50
${calc:1234.5:0.##}        1234.5
${calc:1234.5:#,##0.00}    1,234.50   in Hungarian 1 234,50
```

## How it behaves

**Reading**
- A click on a header of a `sortable` table sorts up, then down, then back to as typed. This changes only what the device shows, never the note. Rows sort only between two lines across, so totals stay at the end.
- There is no copy button. The filter finds and marks words in cells. History shows tables as typed.

**Editing with the grid (sketch C)**, on by default: *Settings → This device → Table editor*, a dropdown since 2026-12-29, as the user asked: *Disable table editor* (tables only as text), *Inline table editor* (this grid, the default) or *Dedicated table editor* (the dialog below)
- A cell shows its result, and its text while you are in it. Tab, Shift+Tab, Enter and the arrows move between cells and out into the text; going past the last row adds one. Pasting from Excel or Markdown fills several cells. The format bar works in cells.
- The grid's bar adds, deletes and moves rows and columns, sets the alignment, the header, a line across and a totals row. Its menu has the table's options, *Edit as text* and *Delete table*.
- The new Table button makes a table from the selected lines (tabs, `;` or pipes), or an empty one, and goes to its first cell.
- Undo and redo work across text and tables. A table you type by hand becomes a grid when the caret leaves it.
- One limit: a text selection can't go across a grid. *Edit as text* is the way around it.
- Notes without a table keep today's text field, unchanged.

**Editing in the dialog (sketch A)**, when the setting is off, and always in checklist entries
- The Table button opens the same grid in a dialog, with the options and a preview, for the table at the caret or a new one.

**Same-time edits**
- Changes of different rows, or of different cells in a row, are all kept, and so are rows added on both sides. An edited row survives being deleted on the other device, as checklist entries do.
- Ticks merge on their own in every text, so ticking neighbouring lines of a plain text no longer makes a conflict copy either.
- A conflict copy is still made when both change the same cell differently, or when one adds, deletes or moves a column while the other changes the same table.

**Widgets**
- A table is text with its columns lined up, a bold header and `☐`/`☑` for tick boxes. Long texts are cut with `…`, and last columns that don't fit are left out. Boxes and links in a table can't be tapped there; a tap opens the note.
- Tick boxes in other texts show as `☐`/`☑` too. A resized widget is drawn again for its new width.

**Help**
- A list of all commands at the top; a click goes to the explanation. New sections for tables (all options, alignment, calculations with cells), tick boxes with `\[ \]`, and the calculation format.

## Parts of the work

One commit per part on `dev`. A copy of this plan with a Progress section goes to `plans/tables-plan.md`, and Status in `CLAUDE.md` points to it. The sketches' code is the starting point for parts 1, 2, 4 and 5.

1. **Parsers and calculator**, in TypeScript and as the C# port, both held to `Notes.Client/src/utils/textFormat.cases.json`
   - `utils/textFormat.ts` ↔ `Notes.Droid/Formatting/TextFormat.cs`: tick boxes with their place in the text, the backslash, and a table run whose cells hold runs of their own, all in the present single sweep of `parseFormatted`.
   - New `utils/tableFormat.ts` ↔ `Formatting/TableFormat.cs` (linked in `Notes.API.Tests.csproj`): options, rows, cells, alignment and the results of the cells.
   - `utils/calc.ts` ↔ `Calc.cs`: references to cells, `sum`, `avg`, `count`, and the format.
   - `utils/noteSearch.ts` (`shownText`) reads cells; `utils/checklistTree.ts` keeps a table whole in one entry when a note is converted either way.
2. **Drawing and ticking:** new `NoteTable.vue` and `TickBox.vue` (as wide as the three typed characters, so text aligned with spaces stays aligned); `FormattedText.vue`, `CalcValue.vue`, `NoteSlider.vue`. Cards, entries and the editor's preview save a tick through `notesStore.updateNote` or `setText`, with `rebaseEdit` (`utils/textRebase.ts`), so newer changes stay. Long tables are drawn 100 rows at a time, as in `ChecklistPreview.vue`.
3. **Merging:** `sync/textMerge.ts` and a new `sync/tableMerge.ts`. They step in only where today's line merge finds a conflict, so whatever merges today keeps its result.
4. **Table button and dialog:** new `utils/tableEdit.ts` (pure functions for rows, columns, pasting and writing; unchanged rows stay as typed, so history and merges see only real changes), `TableGrid.vue` and `TableDialog.vue` (after `SliderDialog.vue`); `NoteFormatBar.vue`, `NoteEditorDialog.vue`.
5. **Grid in the editor:** new `NoteTextEditor.vue` and `utils/textHistory.ts` (undo); `NoteEditorDialog.vue`, `stores/app.ts`, `SettingsDevice.vue`. It reuses `applyEdit` and `toggleFormat` (`utils/formatEdit.ts`), `isCaretOnEdgeLine` (`utils/caret.ts`), `rebaseSelection` for live changes, and the way `ChecklistRow.vue` handles phone keyboards.
6. **Help:** `FormatHelpDialog.vue`.
7. **Widgets:** `TextFormat.Resolve` turns a table into lines of text, so the rest of `Widgets/WidgetRenderer.cs` stays as it is; `NotesWidgetProviderBase.cs` redraws after a resize; the thousands separator goes into both `strings.xml`.
8. **AI apps, docs and images**
   - `Notes.API/Mcp/McpSetup.cs`: the new syntax in the instructions, which must stay under 2000 characters (327 are free, so present lines get shorter).
   - Guide: `text-formatting.md`, `features.md`, `web-app.md`, `android-app.md`. Architecture: `text-formatting.md`, `web-client.md`, `sync.md`, `android-app.md`. Also `development/tests.md` and `changelog.md`, which says that `[ ]` in existing notes becomes a tick box.
   - New images of tables (card, editor, dialog, phone, widget) and new versions of those that show the format bar, the help or the device settings; `docs/development/demo-data.js` gets a note with a table.
   - The formatting pass, then build, type-check and all tests again.

Every text is in English and Hungarian. A release (server and web app, plus the Android app for the widgets) only when you ask for one.

## Verification

- **Tests:** new cases for both parsers and calculators; reading what was written gives the same table for random tables; merges as a table of cases, plus random ones that must lose no row; undo; conversion both ways. 100 000 characters of `[ ]`, `|`, `\[` or unclosed `${table}` must parse well within a second.
- **Commands:** `dotnet test Notes.slnx`; in `Notes.Client`: `bun run type-check`, `bun run lint`, `bun run test`.
- **In the browser**, headless, with a server, ports and database of its own, so your dev server isn't touched:
  - tables in cards, both views, the editor and a public page, at phone and desktop width, light and dark, English and Hungarian;
  - typing, keys, pasting, undo, formats in cells, the setting on and off, tables in checklist entries;
  - ticking in cards, preview and entries, and not in read-only notes;
  - two sessions that change the same table offline and then sync;
  - every link of the help's command list.
- **On the emulator:** the three widgets with tables and tick boxes, before and after resizing, and typing in the grid with its keyboard.
- **Left for you:** the grid with the keyboard of your own phone.
