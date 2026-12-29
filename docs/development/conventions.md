# Conventions

## Formatting

Run the formatting pass after a change, then build, type-check and test again:
1. `jb cleanupcode`, on the C# files that changed since the task began, new ones included, separated by semicolons:
   ```powershell
   dotnet build Notes.slnx; jb cleanupcode Notes.slnx --profile='Built-in: Full Cleanup' --no-build --include='Notes.API/Program.cs;Notes.API/Utils/Extensions.cs'
   ```
   It takes under a minute, the whole solution more than two. Before a release, run it on everything: the same command without `--no-build` and `--include`. Stop the API first: a running `Notes.API` locks its DLLs, and the build fails (MSB3027).
2. `npx --yes prettier@3.10.3 --write '**/*.{js,json}' --no-error-on-unmatched-pattern` (repo root). The version is fixed so that a new one doesn't reformat files by itself, or run unseen code; raise it here and in the VS Code task together.
3. `bun run lint:fix` in `Notes.Client`. It formats the JSON in the `<i18n>` blocks too (`eslint-plugin-jsonc`).

`Notes.Client` is formatted only by ESLint: `.prettierignore` keeps prettier out (and out of `.claude/`, where Claude Code keeps the worktrees of other sessions), and it isn't in the solution, so `jb` doesn't touch it. `jb cleanupcode` moves some `[Theory]` tests above the `[Fact]`s and drops the final newline of C# files; that is expected.

## C#

- `net11.0`, nullable and implicit usings on. There is no `Directory.Build.props`, central package management, `global.json` or `.editorconfig`; the style comes from ReSharper's Full Cleanup.
- File-scoped namespaces, primary constructors, target-typed `new()`, collection expressions, expression-bodied members with `=>` on its own line, no braces around a single-statement `if`, aligned `=` in consecutive assignments, `#region` to group code, short sentence-case comments. Helpers are C# 14 `extension(...)` blocks.
- DTOs are classes with `required` properties and `{ get; set; }`, never records: `Models/Requests/<Area>/*Request`, `Models/Responses/<Area>/*Response`, nested ones in `Sub/*Data`.
- Options classes (`Models/Configs/*Config`) have nullable properties and a `Validate()`; the defaults are constants in the class that uses them.
- Get the time from the injected `TimeProvider`, never `DateTime.UtcNow`, so tests can move the clock.
- Structured logging with PascalCase placeholders; notable operations run inside `Telemetry.StartActivity(...)`.
- ReSharper knows `API`, `DB`, `ID`, `IP`, `URL` and `UI` as abbreviations (`Notes.sln.DotSettings`).

## Client

- `<script setup lang="ts">` always. Block order: template, script, script setup, style, scoped style, `<i18n locale="en">`, `<i18n locale="hu">`.
- Every text exists in **English and Hungarian**. `src/plugins/i18n.ts` holds only generic words, `errors.<code>` and page titles keyed by route path; component texts go in the component's own `<i18n>` blocks. Never put `${…}` format tags in a message: vue-i18n reads braces as placeholders.
- Pinia stores use the options syntax. Components, Vue, vue-i18n, router and Pinia APIs are auto-imported; the generated `.d.ts` files are committed.
- ESLint (`eslint-config-vuetify`): double quotes, no semicolons, no trailing commas, no space before function parentheses, attributes in alphabetical order, top-level `function` declarations.
- Never render note content with `v-html`.
- Look: Vuetify 4 defaults, MDI icons, square corners (only pills and circles are round), Roboto, and Roboto Mono for the titles and texts of notes (the class `note-text`, or `FormattedText`, which has it). Dialog footers put a destructive action on the left, then Cancel or Close, then the primary action. Toolbar buttons are icon-only with a tooltip on phones. Every action that can't easily be undone asks first, through `ConfirmDialog`, which skips itself when Ctrl, Shift, Alt or Meta is held.
- In ESLint's `unicorn/consistent-compound-words`, `userName` is a rejected local name: use `username` for locals and keep `userName` where the API's DTOs use it.

## API

- Controllers return `Task<IActionResult>`, declare every response with `[ProducesResponseType<T>]`, take `[FromQuery]`/`[FromBody]` explicitly, and end with `CancellationToken cancellationToken = default`. Errors are `ErrorResponse { code, message? }`, with the codes in `Utils/ErrorCodes.cs`.
- A required property in the sync change DTOs is a protocol change: raise `ClientProtocol` on the server and `PROTOCOL_VERSION` in `services/api.ts` together (see [Client version and protocol](../architecture/server.md#client-version-and-protocol)).
