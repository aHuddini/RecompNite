# RecompNite Developer Guide

Playnite library add-on for recompiled and decompiled game ports. C# / .NET 4.6.2 / WPF. Sibling of UniPlaySong; conventions are shared.

Owner's standing principles (UX / DX / AX), shared with other agents: @AGENTS.md

## House rules that override defaults

These beat any general convention, including built-in defaults. Where a rule competes with a
default, the exact text to use is written out here — a pointer alone loses to a concrete template
that is already in hand.

- **Commit trailer is exactly `Co-Authored-By: Claude`.** No model name, no version, no email.
  Never add the repo owner as a co-author — this is his repo, authorship is implicit.
- **`Manifest/installer.yaml` entries are grouped by category**, in this order:
  **New → Fixes → Graduated → Improved → Known Issue → Docs**. Insert into the right run rather
  than appending. Entries are single-quoted YAML, so a literal apostrophe must be **doubled**
  (`Playnite''s`) — an unescaped one does not fail the build, it fails in Playnite's add-on browser
  after publishing. Parse the file to check, don't eyeball it.
- **README "What's New" and manifest entries are one tight line each.** Detail goes in CHANGELOG.
- **Settings-page descriptions never mention internals** — no library names, no class names. Say what the user gets.
  Pills always carry text.
- **CHANGELOG entries: one bullet per change, NO sub-bullets, <=40 words.** Past tense, active
  voice, no pronouns. Sections: Added / Changed / Fixed / Removed / Security. Root cause gets one
  clause, not a paragraph — mechanism, alternatives considered and how it was verified belong in
  the **commit message**, which already carries them and is attached to the diff. Follows Keep a Changelog + the WARP style guide.
- **GitHub release body: <=300 words, one line per item.** Highlight (2 lines) → New / Fixed /
  Known issues → Install, then link CHANGELOG. Only two things earn more room: an upgrade action
  the user must take, and a credit.
- **Implement, package, then stand by; commit at the milestone without being asked.** One
  clean/build/test/package per round, then wait for tester feedback. When the owner says a change
  works, commit it straight away with its docs (CHANGELOG, manifest line on `dev`, dev docs if
  affected). Before starting an unrelated change, commit the built-but-untested one on its own so
  two changes never share a commit; a fix found in testing is a follow-up commit. Commits are local:
  **push, beta and anything reaching `main` still need the owner's word each time.**
- **Releases: the owner's approval of the manifest entry is the one gate.** No approval in the conversation → no release.
- **Never download, host or locate game data.** Ask the player for their own file only when a port's manifest needs `{game}`.

## Build

```bash
dotnet clean -c Release
dotnet build -c Release
dotnet test tests/RecompNite.Tests.csproj -c Release
powershell -ExecutionPolicy Bypass -File scripts/package_extension.ps1
```

Always run all four steps in order. Version is read from `version.txt`; `extension.yaml` must match it (the package script checks).
Output: `pext/RecompNite-<version>.pext`. The package step downloads RecompLauncher's catalog (gzip) into
`catalog/pc-catalog.json` (gitignored), checks it with the add-on's parser and ships it as the first-start snapshot;
offline it reuses the last one and fails only when there is none.

Curate: `powershell -ExecutionPolicy Bypass -File scripts/curate.ps1` opens a page (`scripts/out/curator.html`) to edit `catalog/curated.json`; rebuild and package to bundle the list.

Recomps view render (the owner reviews UI by image): `dotnet run -c Release --project tools/RenderBrowse -- <folder> [prefix]` writes `<prefix>-default.png` (Curated and All games as shelves, the library, installed and favorite corner badges, the platforms closed), `-strips` (In library: Xbox, Xbox 360, N64, PS3, PS4 and Switch covers with their case-top strips), `-swiped` (a touchpad swipe sent as WM_MOUSEHWHEEL), `-recent` (the Recently updated shelf; the clock is fixed a few hours after the snapshot's newest release), `-shelves` (Updates for your games with Recently updated below it), `-search`, `-showall`, `-platform` (one platform from the drop-down), `-details` + `-shot` (screenshots, so online), `-details-zelda` (About tab), `-port-many` (Port tab), `-added` (the same panel once in the library: the buttons keep their places), `-favorited` (♥ and four stars on a game not in the library: added first), `-favorites` (the Favorites filter), `-history` (Port tab: the port's release data and update history, online), `-norelease` (a port made up to have neither), `-port-single`, `-narrow` (150%), `-narrow-details` and `-wrap` from the catalog snapshot (prefix `sidebar` by default), without Playnite, under a stand-in for Playnite's caption row (title, sync button, window buttons); the view must start below it. Read them after any change to the view.

## Architecture

Entry point: `src/RecompNitePlugin.cs` (a `LibraryPlugin`). Shared values: `src/Common/Constants.cs`. Detail: `docs/superpowers/specs/2026-12-03-recompnite-design.md`.

Three layers: decision and format logic carries no dialogs, UI or plugin object and is unit-tested; disk and process work sits in the same folders behind plain paths; only `Playnite/`, `UI/` and the entry point `RecompNitePlugin.cs` talk to Playnite dialogs and notifications. Playnite classes never decide, UI classes only show.

- **Pure logic** (unit-tested): `Catalog` (parse RecompLauncher's catalog), `Curated` (the owner's list), `Library` (entries, classifiers, pills, metadata, the Recomps view's order, search, filters and actions in `Browse`), `Install` (asset matching, extraction, checksums, install records, update planning), `Launch` (manifest to program, arguments, environment), `Saves` (where saves live, backup, restore).
- **Network**: `Net` holds the cached fetcher (6 h, `If-None-Match`, gzip, back-off on 403/408/429/5xx, mirrors tried in order only when the source fails) and the GitHub releases client. Catalog and curated list share it; `ImageFetcher` downloads catalog images (https only, 4 MB cap) into a full-size cache for the panel's picture and the icon badges; tile covers are cached only as 336x504 JPEG thumbnails (`UI/Thumbnails`, `<data>/thumbs`), after Playnite's own cover file and the curated thumbnails `scripts/package_extension.ps1` bundles into `catalog/thumbs` (gitignored). `ImageCachePlan` trims least recently used first; a content-hashed link (`-89d841c7.jpg`) is never re-fetched and goes last; User-Agent `RecompNite/<version>`, no personal details.
  Catalog order: recomplauncher.com, then the `catalog-mirror` branch (`.github/workflows/catalog-mirror.yml`, daily; inert until the GitHub repo exists), then the cache, then the shipped snapshot. With no cache and no refresh asked for, the snapshot is used without a download; it is never copied into the cache.
- **Playnite**: `Playnite` holds the install, uninstall and play controllers, the save and update actions, the icon badge pass and the Recomps view's library toggle (`LibraryMembership`: a game taken out goes on Playnite's import exclusions, so no sync adds it back). They reach the plugin through the narrow `PortHost` (a bag of delegates: dialogs, install store, current project, notifications), never the plugin itself. `RecompsSidebar` puts the Recomps view in the desktop sidebar and refreshes it on library events.
- **UI**: `UI` (project picker, release history, pills, file prompt, icon badge drawing, `SafeImage` for every remote image decode, and the Recomps view, which reaches the plugin only through `BrowseHost`) and `Settings` (full list on/off, catalog refresh interval, install folder).
- **Sources**: `RecompNite` (the bundled and online curated list) and `RecompLauncher` (the full catalog). Attribution text: `Constants.Attribution`.
- **Constants**: shared and outside-world values in `Constants.cs`; one class's tuning is a `private const` / `static readonly` under `// Tuning` at the top of that class (fetch back-off, extraction limits, prepare timeout).
- **Packaging**: the `.pext` carries `RecompNite.dll`, `catalog/curated.json`, `catalog/pc-catalog.json`, SharpCompress and the DLLs it needs. Playnite ships the SDK and Newtonsoft.Json, so those stay out.

## Conventions

- **Naming**: PascalCase public, `_camelCase` private fields, `I`-prefix interfaces
- **Comments**: Single-line `//`, only where they carry a why. Remove if the name is self-documenting. XML docs only for public APIs needing `<param>`/`<returns>`
- **Constants**: values several classes share, and facts about the outside world (URLs, folder and file names, formats,
  user-facing text), go in `Common/Constants.cs` under a `#region`. Tuning one class owns (timings, thresholds,
  sizes) is a `private const` at the top of that class under `// Tuning`, each with its reason; `internal` only when
  tests or one collaborator read it.
- **Separation of concerns for every new feature**: platform/interop, decision logic (pure, testable) and UI each get
  their own class; a feature reaches existing services through a narrow host of delegates rather than whole services.

## Workflow

- **Plan Mode Default**: Use plan mode for any non-trivial task. Research the codebase, draft a plan, get approval before coding.
- **Verification Before Done**: Run build + test + package after every code change. Never claim "done" without verified output.
- **Autonomous Bug Fixing**: If you introduce a bug, fix it immediately without asking. If a build fails, diagnose and fix before proceeding.
- **Three strikes**: If a build, test or check still fails after three fix attempts, stop and bring it to the user with what was tried.
- **Flaky tests**: Never skip one, add a sleep, or retry until it passes. Find the cause; if it can't be found, delete the test and say why in the commit message.
- **Lean tests**: only real code that can fail; no copies of the implementation, reflection, defaults or sleeps.
- **Prune stale rules**: When a rule in CLAUDE.md turns out not to match the code, fix or delete it on the spot.

## Documentation Update Rules

- **README.md** ("What's New"): User-facing, non-technical. One line per item. Only ONE previous version summary.
- **CHANGELOG.md**: Developer-facing. Format per the CHANGELOG house rule above.
- **Manifest/installer.yaml**: Concise changelog items with `[Category]` prefixes. Add the new version entry BEFORE existing entries; group its items by category.
- **Version bump**: `version.txt` + `extension.yaml` + `src/Properties/AssemblyInfo.cs` + a placeholder manifest entry.

## References

- Design spec: `docs/superpowers/specs/2026-12-03-recompnite-design.md`
- v1 plan: `docs/superpowers/plans/2026-12-03-recompnite-v1.md`
