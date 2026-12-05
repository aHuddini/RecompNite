# RecompNite — Design

Date: 2026-12-03 · Status: draft for owner approval

## Intent

Recomp and decomp ports (Zelda 64: Recompiled, Ship of Harkinian, OpenTricky, …) turn console games into native PC
games, but finding the good ones, installing them and keeping them updated is scattered across GitHub repos.
RecompNite is a Playnite **library add-on** that puts them in the Playnite library as the games they port, with the
facts a player needs before installing: which project is best, how it was rated, whether and how AI was used, and
whether it has multiplayer. It installs, launches and updates the port. It never touches game data: every port needs
the player's own copy of the original game, and RecompNite says exactly which one.

It is built to the same practices as UniPlaySong (UPS): same stack, same build/test/package pipeline, same
`installer.yaml`, CHANGELOG and README rules, same separation of concerns.

## Goals

1. **One library entry per game, not per project.** OpenTricky appears as *SSX Tricky*, platform Microsoft Xbox.
   Super Mario 64 is one entry; its projects (Ghostship, sm64coopdx, …) are choices inside it.
2. **Owner's curated list first, RecompLauncher's full list on request.** By default only curated games are added.
   A setting adds every Windows-installable game from RecompLauncher's catalog. Every entry says which list it came
   from.
3. **Best project is obvious.** Each game has a recommended project (curated pick, else RecompLauncher's `pick`) with
   the reason shown, plus the evidence: status, player rating, stars, last release, release count.
4. **AI usage is stated plainly**, including who stated it, and "not stated" is never shown as "no AI".
5. **Multiplayer is stated plainly**: Online / Local / both / not stated.
6. **Installed state works like other libraries.** Detected on disk → installed, Play runs the port. Not installed →
   Playnite's normal uninstalled view with Install.
7. **Release history and one-click updates** from each project's GitHub releases.
8. **Favourites** via Playnite's own Favorite flag (heart, Favorites filter, Fullscreen favourites); nothing custom.
9. **Save backups**: saves are copied after every session and before uninstall or update, and can be restored.
10. **Facts read at a glance** as pill labels (owner, 2026-12-03), not sentences.

## Non-goals (v1)

- Downloading or hosting game data (ROMs, ISOs). RecompNite asks the player once for the path to their own copy when
  the port needs it passed in, and otherwise shows what the port needs.
- Editing a port's settings (RecompLauncher's `boot.settings`), cloud saves, accounts, playtime or usage reporting to
  RecompLauncher.
- Linux, macOS, Android, PS5 entries.
- `boot.kind` `not-a-game` and `source` projects, and downloads that are neither an archive nor `.exe` / `.msi`
  (a `.bat`, a source tree).
- Remakes of PC games (catalog `origin: pc`, ~279 projects such as OpenRA, OpenRCT2) in the full list. Owner's
  answer (2026-12-03); the curated list can still name one.
- Projects not in RecompLauncher's catalog. The curated list refines that catalog; it does not replace it.
- Beta workflow and GitHub publishing — added after the first working build, the UPS way.

## Anti-goals (failure even if it works)

- Fetching or hosting any game data, ever.
- Load on recomplauncher.com or GitHub beyond what RecompLauncher's own launcher does (see Network etiquette).
- An update or uninstall that silently destroys saves or settings stored in the port's folder.
- Presenting a store-flagged AI note as the developer's own statement, or a missing field as "None".
- Settings descriptions or UI text that mention internals (UPS rule).

## Data sources

### RecompLauncher catalog (read-only)

`https://recomplauncher.com/pc-catalog.json` (~11 MB, `catalogVersion: 1`). Owner confirmed use is fine. Fields used:

| Need | Field |
|---|---|
| Games | `titles[]`: `id`, `name`, `origin`, `pick` (`"pc:<appId>"`), `why`, `pc` (app ids) |
| Projects | `apps[]`: `id`, `name`, `repo`, `version`, `tag`, `released`, `stars`, `releases`, `issues`, `players`, `blurb`, `needs`, `features`, `tags`, `license`, `status`, `status_note`, `archived`, `systems`, `assets.windows`, `files.windows` (`name`, `sha256`, `scan`), `boot` (`start`, `start_is`, `files.what`, `player_note`), `installer`, `ai`, `about` (IGDB), `icon`, `cover`, `hero` |
| Launch manifest | `launcher` (RecompLauncher's developer manifest embedded in the catalog, 559 apps): `start.program`/`args`/`env`, `prepare`, `game` (kind, label, check), `saves`, `folders` |
| Download safety | `files.windows.scan` (`green` / `yellow` / `red` / `pending`) |
| Multi-game ports | `games[]` (11 apps, e.g. one port covering several Pokémon games) |
| Renames | `replaced` (old app id → new) |
| Platforms | `origins[]` |

Apps with no `systems` containing `windows`, no `assets.windows`, an `installer`, or `soon` are not installable and are
skipped. A game with no installable project is not added.

### Curated list (owner's)

`catalog/curated.json` in the RecompNite repo, fetched from `raw.githubusercontent.com` so adding a game needs no
add-on release; a copy is bundled in the `.pext` as the offline fallback. Schema, deliberately small:

```json
{
  "version": 1,
  "titles": [
    { "app": "opentricky", "pick": "opentricky", "note": "…", "ai": null, "multiplayer": null, "rating": "Playable",
      "saves": null }
  ]
}
```

Each entry names its game by `title` (a RecompLauncher title id) **or** `app` (any project id; the entry is that
project's game, as a title-less group if it has no title). `addProjects` (app ids) attaches projects the catalog
files elsewhere, e.g. sm64coopdx under Super Mario 64. Every other field is an optional override; when present it
wins over the catalog and is labelled as RecompNite's. `rating` is the owner's curated verdict (vocabulary below).

## Library behaviour

- **Which games:** curated games always; with the full list on, also every catalog `title` and every **title-less
  group** whose origin is not `pc`. Only 905 of 2,296 projects belong to a `title`; the rest (OpenTricky,
  sm64coopdx, Pokémon Gen 1, …) are grouped by `origin` + normalised `game` name (lower-case, letters and digits
  only), one entry per group, named by the most-starred project's `game`. A port with `games[]` appears under each
  game it lists; one install serves all of them.
- **Game identity:** `GameId` = RecompLauncher title id, or `g:<origin>:<normalised game>` for a title-less group;
  permanent. A title that later leaves the catalog keeps its
  library entry and gets a "No longer listed" pill. *(My call; changing GameId later would duplicate every game.)*
- **Name/platform:** `PluginId` = RecompNite's. Name = `titles[].name`.
  Platform from `origin` through a mapping table to Playnite platform spec ids (e.g. `xbox` → Microsoft Xbox,
  `n64` → Nintendo 64); unmapped origins get no platform and are logged.
- **Which list:** Playnite `Source` = **"RecompNite"** for curated games, **"RecompLauncher"** for full-list games.
  Playnite owns library ordering, so "curated first" is delivered by: (a) RecompNite's own views (project picker,
  settings) list curated before full-list; (b) the Source split lets the user group or filter by list. *(My call;
  Playnite gives plugins no way to force sort order.)*
- **Turning the full list off** removes uninstalled full-list games from the library; installed ones stay.
- **Metadata:** cover, icon, background from the catalog's `cover`, `icon`, `hero`; links to the project repo, the
  RecompLauncher page and IGDB; description built from `blurb`, "What you need" (`needs` / `boot.files.what`), the
  first-run note (`boot.player_note`), AI usage, multiplayer and rating. Release date from `about.released`.
- **Icon badge:** every RecompNite game's icon gets a small dark blue "R" block (bottom right) once, drawn on the
  catalog's icon, else its cover, else a plain dark tile; `badges.json` remembers each badged game with the style and
  the database file written, so an icon the player changes later is left alone. When the style changes, a game is
  redrawn from its source only while its icon is still RecompNite's file.
- **Features field:** multiplayer as Playnite Features ("Online Multiplayer", "Local Multiplayer") so the existing
  filter works. Nothing added when not stated.
- **Scores:** `CommunityScore` = the player percentage when the catalog states one. *(It appears only inside the
  `why` text, e.g. "97% from players"; parsed with one tested regex, left empty when absent.)*

## Projects inside a game

- Selected project per game is stored in plugin data; default = curated `pick`, else catalog `pick`, else the
  project with the most stars (never a `scan: red` project unless curated).
- **Project picker** (on Install, and from the game menu "Choose project…"): one row per project — name,
  **Recommended** badge and reason, rating, status (incl. ended/abandoned/archived warning), AI usage, multiplayer,
  stars, last release date, release count, what it needs. Curated pick first.
- Switching project on an installed game: offer to install the new one alongside; Play uses the selected one.

## Recomps view (desktop sidebar)

- A "Recomps" sidebar item (the badge's navy R) opens a grid of **every** game RecompNite knows, full list included
  whatever the setting, so the whole catalog can be browsed without filling the library. Curated games first in
  curated order, then by the recommended project's stars.
- Two sections, Curated then All games. Search (game and project names), All / Curated / In library / Installed, and a
  platform list by short name (N64, Xbox 360). Tiles: cover (else icon, else a plain tile), name, the platform pill
  and one state pill (Update, else Installed, else In library); ratings, AI use and scan results are in the panel.
- A tile opens a panel: hero, cover, name, actions by state (not in library: Install, Add to library; in library:
  Install, Show in library; installed: Play, Update when one was announced, Show in library), the project list (a
  change works like "Choose project…"), pills, facts, blurb, needs. Install, play and update go through Playnite's
  API so the controllers run. A game added here is remembered as kept, and the sync never removes it.
- Images: header-checked decode at the drawn size, six downloads at a time, only for tiles on screen. Covers come from
  a 336x504 thumbnail cache, the add-on's curated thumbnails or Playnite's own copy before any download; content-hashed
  links are never fetched twice. The view starts below Playnite's caption row, which is drawn over sidebar views.

## AI usage

From the project's `ai` object (or curated override):

| Source data | Shown as |
|---|---|
| `uses: [code, art, text]`, `by: developer` | "AI used for code, art, text — stated by the developer" + `note` |
| `by: store` | "… — flagged by RecompLauncher" |
| curated override | "… — checked by RecompNite" (override may be "None") |
| no field | "Not stated" |

Shown in the picker, the game description, and as a Playnite Tag (`AI: code`, `AI: not stated`, …) so it can be
filtered. *(Tag vocabulary is my call.)*

## Multiplayer

First from the structured `boot.multiplayer` (`local` / `online` / `both`, 153 projects). Otherwise normalised from
`tags` (spellings vary in the catalog):

- Online: `Online`, `Online Multiplayer`, `Netplay`
- Local: `Split Screen`, `Split-Screen`, `Split-screen Co-op`, `Local Co-op`, `Co-op`
- Unspecified: `Multiplayer` alone → "Multiplayer (type not stated)"
- None of these → "Not stated". Curated override can say "None".

The classifier is pure and unit-tested; unknown tags are ignored.

## Rating

- **Curated rating** (owner's): `Complete` / `Great` / `Playable` / `Rough`. Shown first, labelled RecompNite.
- **Catalog evidence:** the `why` line and `players` count, labelled RecompLauncher.
- **Personal rating:** Playnite's own User Score; nothing custom.

## Install, detect, launch, uninstall, update

- **Install root:** setting, default `%USERPROFILE%\RecompNite`; each project in `<root>\<appId>`. A project folder that
  already holds files is installed into only when the player agrees; the files it replaces are copied aside first, and
  RecompNite never deletes that folder.
- **Download safety (owner's answer):** `scan: red` → install only after an explicit "Install anyway" confirmation,
  red pill; red projects are never the default pick unless the curated list says so. `yellow` / `pending` / absent →
  amber pill, no block.
- **Download kinds (owner, 2026-12-03: support rar, 7z and exe):** of ~2,200 installable projects, ~1,960 ship a
  `.zip`, ~250 an `.exe` / `.msi` / `.rar` / `.7z` / `.tar.*`. Handled as:
  - **Archive** (`.zip`, `.7z`, `.rar`, `.tar.gz`, `.tar.xz`): extracted with **SharpCompress** (MIT, fully managed,
    no native DLL), shipped in the `.pext`. Pin a version whose `lib` targets .NET Framework and ship its
    dependencies. A single top-level folder inside the archive is flattened, unless a catalog path for the app
    (start or setup program, `boot.start`, `{install}/…` in args or saves) runs through it.
  - **Single program** (`.exe` with `boot.kind` `single-exe` / `portable` / unset): copied into the project folder
    and run as the program. *(My call for unset: most bare `.exe` releases are the game itself; ponytail — a port
    that turns out to be an installer is fixed by a curated `kind` override.)*
  - **Installer** (`.exe` / `.msi` with `boot.kind` `installer` or an `installer` flag; ~45 projects): run it
    interactively (`.msi` via `msiexec /i`), wait for it to exit, then ask the user to confirm the folder it
    installed to, checked for `boot.installer.then_start` when given. Update runs the new installer the same way.
    Uninstall runs the uninstaller found in that folder (`unins*.exe`, `uninstall*.exe`), else tells the user to
    remove it from Windows Settings; RecompNite never deletes an installer's folder itself. Saves are backed up first
    either way.
- **Install:** pick project → resolve the latest GitHub release asset matching `assets.windows` (glob) → download to
  a temp file → if `files.windows.name` equals the asset name, verify `sha256` (mismatch = abort, temp deleted) and
  show "Checked by RecompLauncher"; otherwise show "Not checked" and proceed → unpack, copy or run it by download kind (above).
- **Program to run:** `launcher.start.program` (first existing entry), else `boot.start`; when neither names one,
  the user picks the exe once after install and it is recorded. *(My call; about half the installable ports have no
  `boot.start`.)*
- **Detect:** installed when the recorded program exists in the folder. Install records (game, app id, folder, tag) are kept in
  plugin data. **Locate existing install…** lets the user point at a folder installed before RecompNite; accepted
  only if the program is inside. No disk-wide scanning.
- **Play (owner's answer: full launch support):** follow the embedded manifest the way RecompLauncher's DEVELOPERS.md
  defines it:
  - `start.args` and `start.env`, with placeholders (`{install}`, `{data}`, `{config}`, `{appdata}`, `{game}`, …)
    resolved as that document defines, including `RECOMPLAUNCHER_DATA`, so ports write saves where `saves` says.
  - `{game}`: the player's own file or folder, asked for once with a file/folder picker labelled with `game.label`,
    checked against `game.kind` (and `game.check` where cheap), recorded, changeable from the game menu.
  - `prepare`: run once before the first Play (and again after an update if the manifest asks), with its `label`
    shown and its `timeout` honoured; failure leaves the game installed but unplayed, with the reason shown.
  - Ports with no manifest: run the program from its folder with no arguments; `boot.files.what` /
    `boot.player_note` shown once on first run.
  - Manifest features beyond these (`settings`, `actions`, `inputs`, `mods`, `looks`, `groups`) are ignored in v1.
- **Uninstall:** back up saves (below) first; confirmation names the folder and says the save backup is kept; then
  delete the folder and the record. Reinstalling the project offers to restore the latest backup.
- **Update check:** for installed games, at startup and every 6 hours, compare the recorded tag with the latest
  release. Playnite notification "Update available: <game> <old> → <new>", game menu item **Update**.
- **Update:** download + verify as Install → copy every file that the archive would overwrite into
  `<folder>\.recompnite-backup\<oldTag>\` → unpack over the folder (archives; files not in the archive are untouched, so saves and
  user configs outside the archive survive) → record the new tag. Keep the last 2 backups.
- **Release history:** game menu **Release history** opens a window listing the repo's releases (tag, date, name,
  body as text, newest first).

## Save backups

- **Where a port saves**, first match wins: curated `saves` override → the embedded manifest's `saves` (435 apps;
  placeholders resolved as in Play) → a folder the user picks ("Set save folder…"). Unknown → the game says
  "Save location unknown" and nothing is backed up; no guessing.
- **When:** after every session (Playnite's game-stopped event), before an update, before uninstall, and on demand
  ("Back up saves now").
- **Where to:** `<root>\_saves\<appId>\<yyyy-MM-dd_HHmmss>\`; the newest 10 kept per project. Cache folders
  (`{data}/cache`) and anything over 64 MB are skipped, matching RecompLauncher's rules.
- **Restore:** game menu "Restore saves…" lists backups by date; restoring first backs up the current saves.
- Saves never leave the PC (no cloud sync in v1).

## Pill labels

Facts shown as short rounded labels in RecompNite's own windows (project picker, game header, release history),
coloured by meaning and always with text (never colour alone):

| Pill | When |
|---|---|
| `Curated` / `RecompLauncher` | which list the game came from |
| `Recommended` | the selected default project |
| `Complete` `Great` `Playable` `Rough` | curated rating |
| `97% positive on RecompLauncher` | catalog player rating, when stated |
| `AI: code` `AI: art` `AI: text` `AI: not stated` `No AI` | AI usage (tooltip says who stated it) |
| `Online` `Local` `Online + Local` | multiplayer; no pill when not stated |
| `Checked` | download verified against the catalog checksum |
| `Scan: red` / `Scan: not clear` | catalog malware-scan result is red / yellow, pending or missing |
| `No longer listed` | the title left the catalog |
| `Update v1.2 → v1.3` | update available |
| `Ended` `Abandoned` `Paused` `Archived` | project status warnings |

The same facts go into Playnite's Tags and Features, so themes that draw those as chips show them in the library too.

## Network etiquette

- `pc-catalog.json`: cached on disk; refetched (conditionally) at every Playnite start, at the player's chosen interval
  (off, 1, 3, 6 or 12 hours), or on manual Refresh; each refetch is followed by RecompNite's own library sync, so no
  manual library update is needed. Requests ask for gzip (~3 MB instead of ~11 MB). Sources in order: recomplauncher.com,
  the daily mirror on this repo's `catalog-mirror` branch (only when the first fails), the cache, then the snapshot
  shipped in the `.pext` (taken at packaging). With no cache, the snapshot is used without a download.
- `curated.json`: fetched alongside the catalog.
- GitHub API, unauthenticated: per repo, cached 6 hours, conditional requests (`If-None-Match`) so unchanged answers
  do not count against the 60/hour limit; on 403/429 back off and use the cache.
- User-Agent `RecompNite/<version>` — no personal details.
- Attribution "Catalog data from RecompLauncher (recomplauncher.com)" on the settings page and in descriptions of
  full-list games.

## Structure (UPS separation of concerns)

| Concern | Classes (indicative) | Notes |
|---|---|---|
| Network + cache | `CatalogClient`, `GitHubReleasesClient` | HTTP, disk cache, etag, back-off |
| Pure logic (tested) | `LibraryBuilder` (catalog + curated → entries), `ProjectRanker`, `AiUsageFormatter`, `MultiplayerClassifier`, `AssetMatcher`, `UpdatePlanner` | no Playnite, no I/O |
| Install I/O | `PortInstaller` (download, sha256, backup), `ArchiveExtractor` (SharpCompress), `InstallerRunner` (exe/msi) | `DownloadKindResolver` is pure and tested |
| Launch | `LaunchPlanner` (pure: manifest + paths → program, args, env), `PrepareRunner` (one-time setup step) | |
| Saves | `SaveLocator` (pure: manifest/override → paths), `SaveBackupService` (copy, prune, restore) | |
| Playnite | `RecompNitePlugin : LibraryPlugin`, install/uninstall/play controllers, game menu items, notifications | |
| UI | settings page, project picker, release history window | WPF, UPS settings conventions |

## Project practices (copied from UPS)

- C# / .NET 4.6.2 / WPF, PlayniteSDK 6.16.0, Newtonsoft.Json, SharpCompress, NUnit tests; `version.txt` is the version source.
- `CLAUDE.md` + `AGENTS.md` adapted from UPS (house rules, build steps, conventions, `Constants.cs`, comment style).
- `scripts/package_extension.ps1` adapted; `/build`-style four steps: clean, build, test, package.
- `extension.yaml` (`Type: GameLibrary`), `Manifest/installer.yaml` with UPS rules: entries grouped
  **New → Fixes → Graduated → Improved → Known Issue → Docs**, single-quoted, apostrophes doubled, parsed to check.
- `CHANGELOG.md` (Keep a Changelog, one bullet per change, ≤40 words, no sub-bullets), terse README "What's New".
- Own git repo at `C:\Projects\RecompNite`; GitHub repo and pushes only on the owner's word.

## Left to the builder

- Exact origin → Playnite platform table (spec ids from Playnite's `Emulation/Platforms.yaml`, e.g. `xbox`,
  `xbox360`, `nintendo_64`, `sony_playstation2`); WPF layout of picker and history windows; archive extraction details
  (SharpCompress), temp-file locations; notification ids; plugin GUID.
