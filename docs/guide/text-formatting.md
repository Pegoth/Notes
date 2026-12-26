# Text formatting

Formats are tags in a note's text or in a checklist entry: `${name}` opens one and `${/name}` closes it. The tags are ordinary text, so every device and the server keep them as typed. The editor's Help button shows all of this with examples.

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

## Sliders and calculations

A slider sets a number, and calculations in the same note use it. A recipe for 5 servings that scales:

```
${slider:x/1/5/10/0.25}Servings${/slider}
${calc:200/5*x} g flour
${calc:4.7/5*x} dl water
```

- `${slider:name/min/default/max}` or `${slider:name/min/default/max/step}` draws a slider across the whole width, on a line of its own, with − and + buttons (to the next step), a field to type any value in the range, and a button that resets it to the default. The step is 1 unless given. An optional `${/slider}` ends the slider's label: the text between the tags, shown above it.
- A name is ASCII letters, digits and `_`, starting with a letter, and case doesn't matter. The numbers use a decimal point and may be negative. A slider is shown as typed when its minimum isn't below its maximum, its default isn't between them, or its step isn't above zero.
- `${calc:formula}` (or `${calculate:…}`) shows the formula's result, with at most 2 decimals, in the language's number format (`4.7` in English, `4,7` in Hungarian). A formula has numbers with a decimal point, the note's slider names, `+ - * / ^`, parentheses, and the functions `round(x)` or `round(x, digits)`, `floor`, `ceil`, `abs`, `min` and `max`, whose arguments are separated by commas. Spaces don't matter.
- A formula that can't be calculated (a division by zero, an unknown name) shows "calculation error", or the text before an optional `${/calc}`: `${calc:x/y}n/a${/calc}`.
- Calculations use the sliders anywhere in the note: in the text, or in any entry of a checklist. Sliders of the same name share one value, with the first one's range and default.
- The tags stay on one line. A slider's label may hold formats and calculations: `${slider:x/1/5/10}${calc:x} servings${/slider}` shows the slider's value before the label. A calculation's fallback is shown as typed, tags included. A checklist entry that is only a slider has no checkbox.
- The editor's **Slider** button (next to Code) opens a slider creator with fields for the label, the name and the numbers, and a preview. It puts the slider on a line of its own at the caret; text selected on one line becomes its label.
- A slider's value is kept on the device until you change it again, reset it or log out, so each device can scale differently. Editing the note keeps it, moved into the new range if it falls outside.
- The Android widgets show no sliders, and their calculations use each slider's default.
