# Header column and merged cells in tables

Asked for by the user on 2026-12-29, after 1.25.0. They chose `||` for the header column themselves, and said "build both".

## Progress

| Part | State |
|---|---|
| 1 Header column: parsers, writing, calculations, drawing | Done |
| 2 Header column: the grid's button, merging of versions, widgets | Done |
| 3 Merged cells: parsers, calculations, sorting, drawing | Done |
| 4 Merged cells: editing in the grid | Done |
| 5 Merged cells: merging of versions, widgets | Done |
| 6 Help, docs, AI instructions, images | Done |
| 7 Checks in the browser and on the emulator | Done |

**Checked** on 2026-12-29 with Playwright (Chromium, 1280×860 and 375×812, on its own server and database): the cards in every look, sums, sorting, the grid's buttons and menus, keys, typing `<`, pasting, undo and redo, "Edit as text", the dialog of a checklist, the help in both languages, the dark theme on the phone, and two devices that changed one table offline. On the emulator (Debug build): the Note widget with both headers and merged cells. All tests pass. Not checked: Firefox and Safari, a phone's own keyboard, a Release build of the app.

**Next:** the release, when the user asks for it (a new feature: 1.26.0 and app 1.12.0). Then move "Checked" to `docs/internal/release-checks.md`. Not released either: the Table button that switches all tables of a note (`aeb3dd4`).

## Header column

```
${table}
a || b | c
---
d | e | f
${/table}
```

- `||` right after the first cell of the first row makes the first column a header, with or without a header row. Only the first row decides; the others may have `||` there too, and it is then one line between two cells.
- Everywhere else `||` stays an empty cell. An empty second cell in the first row needs a space: `a | | c`. A cell that is cleared in the grid never leaves `||` after the first one.
- A first row that starts with `||` has an empty corner. In a framed row that is `| || Q1 | Q2 |`.
- The line below the header may have `||` as well.
- It is bold, shaded in the `grid` look, with a line after it, and bold in the widgets. `left` leaves it out in calculations, as `above` leaves out the header row.
- The grid has a button for each header. The header column isn't moved, and is gone when its column is deleted, as with the header row. A table with one column has none.

## Merged cells

```
${table}
Team | Q1 | <  | Q2 | <
---
Anna | 5  | 6  | 7  | 8
^    | 1  | 2  | 3  | 4
${/table}
```

- A cell that is only `<` is merged with the one to its left, `^` with the one above. `\<` and `\^` are the characters. In the grid merging has buttons, so a typed `<` is a character and gets its backslash by itself (otherwise `< 5` would merge the cell at its first character).
- A merged cell is a rectangle: `<` in its first row, `^` below its first cell, either of them elsewhere. A mark that belongs to none is shown as typed.
- It can't go over the end of the header row or a line across. It may start in the header column.
- Calculations: it counts once in ranges, in its first row and column. `[Team]` gives it in all its rows.
- Sorting: rows that it joins stay together, and are sorted by the first of them. In `stripes` they have the same colour.
- The grid: "Merge right", "Merge down" and "Split cell". The texts are joined with a space. No selection of several cells: that would be the most expensive part, and wasn't asked for.
- Inserting inside a merged cell makes it larger, deleting makes it smaller; its text stays. Rows and columns move together with those that it joins to them, and don't move where it would break.
- Two devices: cell by cell as before. Rows added to a merged cell stay below it. Where `^` would end up below another row than on the device it came from, there is a conflict copy.
- Widgets: a merged cell has the room of all its columns (the last one gets what its text needs besides); below its first row it is empty.
