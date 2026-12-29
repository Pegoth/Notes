# Text formatting

Formats are tags in a note's text or in a checklist entry: `${name}` opens one and `${/name}` closes it. The tags are ordinary text, so every device and the server keep them as typed. The editor's Help button shows all of this with examples, below a list of the commands to click on.

| Short | Full | Value | Effect |
|---|---|---|---|
| `b` | `bold` | | **bold** |
| `i` | `italic` | | *italic* |
| `u` | `underline` | | underlined |
| `c` | `color` | a colour name | coloured text |
| `s` | `size` | `0`–`4` | 0.8×, 1×, 1.25×, 1.5× or 2× the normal size |
| `pow` | `power` | | superscript |
| `sub` | `subscript` | | subscript |
| `code` | | | code, shown as typed |
| `l` | `link` | a web address | a link (see [Links](#links)) |

- A value follows a colon or an equals sign: `${c:red}warning${/c}`, `${size=3}Title${/size}`. Short and full names can be mixed (`${color:red}…${/c}`), and case doesn't matter.
- The colours are red, orange, yellow, green, teal, blue, purple, pink, brown and grey, each with a shade for the light and the dark theme.
- Formats may span lines and overlap, and the same format nests: the innermost colour or size wins.
- `${code}` shows everything up to the next `${/code}` as typed, tags included. With both tags alone on their lines it is a code block, with a Copy button.
- A line of three or more hyphens and nothing else (`---`) is drawn as a separator line.
- A tag that has no partner or isn't valid is shown as typed. Titles are never formatted.

## Indenting lines

The first two buttons of the format bar, **Increase Indent** and **Decrease Indent**, work on the line the caret is in, or on every line of a selection:
- **Increase Indent** puts two spaces at the start of each line. Empty lines between others stay empty.
- **Decrease Indent** takes up to two spaces (or a tab character) away from the start of each line, and does nothing where there are none.
- Two spaces are also what a level of a checklist becomes when it is turned into a text, so indented lines become sub-entries when a text is turned into a checklist.
- A separator (`---`) and the tags of a code block have to start their line: indented, they are a text and inline code.
- In a checklist the buttons move the entry one level in or out, with everything below it, as Tab and Shift+Tab do.

## Links

```
https://example.com/test?key=value
${l:https://example.com/a/very/long/address}the shop's ${b}opening hours${/b}${/l}
```

- An address that starts with `http://` or `https://` is a link by itself. The punctuation after it isn't part of it, nor is a closing bracket that it didn't open.
- `${l:address}text${/l}` (or `${link:…}`) shows the text, and opens the address. The text may hold formats and span lines, but no slider, calculation, code block or other link.
- The editor's **Link** button makes one from the selected text, and changes or removes the one the caret is in. It adds a missing `https://`.
- Links work on the cards, in the editor's preview and in the labels of sliders. The editor's text fields, titles, code and the History page show them as text.
- A click always opens a new tab, never the page you are on. The Android app and its widgets open the phone's browser, or the app you gave a site to, also for links to your own Notes server.
- **Where a link goes** is shown by hovering over it, or by holding it on a phone. The widgets show the site after the text instead: "My bank (example.com)".
- **A text that names another site** is replaced by "the link's text names another site", and can't be clicked. For `https://shop.example.com/…` the text may name `shop.example.com` or the domain above it, `example.com`, but not `example.org` or `other.example.com`. File names such as `report.pdf` are fine, but `readme.md` and `backup.zip` count as sites, because `.md` and `.zip` are real domain endings.
- Only plain web addresses are links: no other schemes (`javascript:`, `file:`…), and no addresses with a user name, such as `https://bank.com@example.org`, which look like another site.
- The opened site gets nothing from Notes: not your login (browsers send that only to your Notes server), and not the address of the page the link was on.

## Tick boxes

```
[ ] Call the bank
[x] Buy milk
\[ \] is no tick box
```

- `[ ]` is a tick box and `[x]` a ticked one, anywhere in a text, in a checklist entry or in a table. A click on it on the card, in a checklist or in the editor's preview changes that one character of the note.
- In code, in titles, and in the address or the text of a link they stay as typed. For the characters themselves put a backslash before both brackets: `\[ \]` or `\[x\]` shows `[ ]` or `[x]`. Every other backslash is only a backslash.
- A note that you may only read, and the page of a public link, show the boxes without letting you tick them. So do the Android widgets, where a tap opens the note.

## Tables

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

- `${table}` and `${/table}` are each alone on their lines. Every line between them is a row, with `|` between its cells, and `\|` for this character in a cell. The spaces around a cell don't count, so the columns can be lined up. A table has at most 50 columns.
- **Header row:** a line of hyphens (`---`) below the first row makes that row the header. As the first line of the table it says that there is none.
- **Header column:** two pipes (`||`) after the first cell of the first row make the first column a header, with or without a header row ([below](#header-column-and-merged-cells)).
- **Lines across:** a line of hyphens further down draws a line across the table, for example above the totals.
- All formats, links, tick boxes and calculations work in the cells. Sliders and code blocks don't, because they need a line of their own; the calculations can use the note's sliders.

### Options

They follow the tag's name, separated by `/`, in any order: `${table:fit/sortable/stripes}`.

| Option | Effect |
|---|---|
| `grid` | lines around every cell (the default) |
| `rows` | lines between the rows only |
| `stripes` | every second row is shaded |
| `full` | the table is as wide as the note (the default) |
| `fit` | the table is only as wide as its cells |
| `scroll` | a table that is wider than the note scrolls sideways (the default) |
| `wrap` | long texts are wrapped instead |
| `sortable` | a click on a header sorts the rows by it: up, then down, then back as typed |

- Sorting changes only what the device shows, never the note. Rows stay between their lines across, so totals stay at the end.
- An option that doesn't exist, or two that exclude each other (`grid/rows`, `full/fit`), leaves the tags as typed.

### Alignment

The line below the header can have a part for every column, with colons that align it, as in Markdown:

```
---      left (the default, also for numbers)
:---:    center
---:     right
```

### Header column and merged cells

```
${table}
Team || 2025 | 2026 | <
---
Anna | 5     | 6    | 7
^    | 8     | <    | 9
Eve  | 1     | 2    | 3
${/table}
```

- **Header column:** only the first row turns it on (`a || b | c`). The other rows may have the two pipes there as well (`d || e | f`), which changes nothing. Everywhere else `||` is an empty cell, so an empty second cell in the first row needs a space: `a | | c`. An empty corner is a row that starts with them: `|| Q1 | Q2`, or with pipes at both ends `| || Q1 | Q2 |`. A table with one column has no header column.
- **Merged cells:** a cell that is only `<` is merged with the one on its left, and one that is only `^` with the one above. Over several rows and columns the first row has `<`, and the rows below start with `^`. Each row keeps its number of cells. Here "2026" is above two columns, "Anna" beside two rows, and the 8 takes two columns.
- `\<` and `\^` are the characters. Where a merged cell wouldn't be a rectangle, or would go over the end of the header row or a line across, the marks are shown as typed.
- Rows that a merged cell joins stay together when the table is sorted, in the place of the first one.

### Calculating in tables

- `[Price]` is the number under the header "Price" in the same row, and `[3]` the one in the third column (when no header is called "3"). An empty cell is 0.
- `sum(above)` adds up the numbers above the cell, up to the next line across, and `sum(left)` those left of it. `avg`, `count`, `min` and `max` work the same way. They leave out the headers, empty cells, texts and dates.
- A merged cell counts once, in its first row and column. Its name gives it in all its rows: in the row below "Anna", `[Team]` is that cell too.
- The numbers may have a unit or a currency, spaces between thousands, and a decimal point or comma: `1 250,50 Ft`. So `1,234` is a bit more than one. A number that can't be read, such as `1,234.50`, gives "calculation error" instead of a wrong sum.
- Everything else is the same as in the note's other [calculations](#sliders-and-calculations).

### Editing a table

- The **Table** button of the format bar makes a table of the selected lines, whose cells have tabs, semicolons or `|` between them, or an empty one. In a table it switches all tables of the note to text with their tags, or back to grids.
- In a text note a table is a **grid** between the lines. A cell shows its result, and its text while you are in it. Tab, Shift+Tab, Enter and the arrow keys go from cell to cell and out into the text; past the last row they add one, and an empty last row goes away when you leave it with them. On phones the keyboard's Next key goes to the next cell.
- Cells copied from a spreadsheet or a web page can be pasted: they fill the cells from the one you are in on.
- **The bar above the grid** adds, moves and deletes rows and columns, aligns a column, draws a line across, merges and splits cells, turns the header row and the header column on and off, and adds a row of totals. Its menu "Table options" has the options above, "Edit as text" and "Delete table". Where the buttons don't fit, they are in menus.
- **Merging cells:** "Merge with the cell to the right" and "Merge with the cell below" take one more cell each time, and keep the texts of all of them. "Split cell" takes them apart again, with the text in the first one. A row or column put into a merged cell makes it larger, one deleted from it makes it smaller and leaves its text, and rows and columns move together with those that it joins to them. A `<` typed into a cell is only a character.
- The header column stays the first one: it can't be moved, and deleting it turns the header column off.
- Calculations follow a header that is renamed, and a column that is moved.
- **As text:** the Table button in a table, or "Edit as text" in the menu, shows all tables of the note with their tags. They stay text on this device, also when you open the note again, until you press the button in a table once more. It is also the way to select text across a table, which a grid doesn't allow. A new table is text there too.
- A table that you type by hand between grids becomes one when you leave it.
- **Table editor** in Settings, This device, sets how tables are edited on this device:
  - **Inline table editor** (the default): the grid between the lines, as above. In checklist entries the Table button opens the same grid in a dialog, with a preview.
  - **Dedicated table editor:** tables stay text in text notes too, and the button opens the one at the caret in the dialog.
  - **Disable table editor:** tables are only edited as text, everywhere. The button puts in the tags, with the selected lines or an empty table.

## Sliders and calculations

A slider sets a number, and calculations in the same note use it. A recipe for 5 servings that scales:

```
${slider:x/1/5/10/0.25}Servings${/slider}
${calc:200/5*x} g flour
${calc:4.7/5*x} dl water
```

- `${slider:name/min/default/max}` or `${slider:name/min/default/max/step}` draws a slider across the whole width, on a line of its own, with − and + buttons (to the next step), a field to type any value in the range, and a button that resets it to the default. The step is 1 unless given. An optional `${/slider}` ends the slider's label: the text between the tags, shown above it.
- A name is ASCII letters, digits and `_`, starting with a letter, and case doesn't matter. The numbers use a decimal point and may be negative. A slider is shown as typed when its minimum isn't below its maximum, its default isn't between them, or its step isn't above zero.
- `${calc:formula}` (or `${calculate:…}`) shows the formula's result, with at most 2 decimals, in the language's number format (`4.7` in English, `4,7` in Hungarian). A formula has numbers with a decimal point, the note's slider names, `+ - * / ^`, parentheses, and the functions `round(x)` or `round(x, digits)`, `floor`, `ceil`, `abs`, `min`, `max`, `sum`, `avg` and `count`, whose arguments are separated by commas. Spaces don't matter. In a table it can [use the other cells](#calculating-in-tables).
- A **number format** may follow after a second colon (see [below](#number-format)).
- A formula that can't be calculated (a division by zero, an unknown name) shows "calculation error", or the text before an optional `${/calc}`: `${calc:x/y}n/a${/calc}`.
- Calculations use the sliders anywhere in the note: in the text, or in any entry of a checklist. Sliders of the same name share one value, with the first one's range and default.
- The tags stay on one line. A slider's label may hold formats and calculations: `${slider:x/1/5/10}${calc:x} servings${/slider}` shows the slider's value before the label. A calculation's fallback is shown as typed, tags included. A checklist entry that is only a slider has no checkbox.
- The editor's **Slider** button (next to Code) opens a slider creator with fields for the label, the name and the numbers, and a preview. It puts the slider on a line of its own at the caret; text selected on one line becomes its label.
- A slider's value is kept on the device until you change it again, reset it or log out, so each device can scale differently. Editing the note keeps it, moved into the new range if it falls outside.
- The Android widgets show no sliders, and their calculations use each slider's default.

### Number format

```
${calc:1234.5}             1234.5
${calc:1234.5:0.00}        1234.50
${calc:1234.5:0.##}        1234.5
${calc:1234.5:#,##0.00}    1,234.50   (in Hungarian 1 234,50)
```

- `0` is a digit that is always shown, and `#` one that is shown only when it is needed. The point is where the decimals start; without one the result is rounded to a whole number. A comma between the digits separates thousands.
- The format is typed like this in every language, and the result has the separators of the language.
- It works in every calculation, not only in tables. A format that isn't one gives "calculation error".
