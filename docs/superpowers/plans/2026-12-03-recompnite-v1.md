# RecompNite v1 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Playnite library add-on that lists recomp/decomp ports as the games they port, from the owner's curated list
first and RecompLauncher's catalog on request, and installs, launches, updates and backs up saves for them.

**Architecture:** Pure logic (catalog parsing, library building, classifiers, launch planning, save resolution) in
plain classes with NUnit tests; I/O (HTTP cache, GitHub, download/extract, installers, save copies) in thin services;
Playnite integration (`LibraryPlugin`, controllers, menus) and WPF windows on top, reaching services through
constructor-injected collaborators. Same split as UniPlaySong (`GlobalHotkeyService` knows keys, not music).

**Tech Stack:** C# / .NET Framework 4.6.2 / WPF, PlayniteSDK 6.16.0, Newtonsoft.Json 13.0.1, SharpCompress (pinned
version whose `lib` has a .NET Framework target), NUnit 3.13.3 + NUnit3TestAdapter 4.5.0 + Microsoft.NET.Test.Sdk 17.6.0.

**Spec:** `docs/superpowers/specs/2026-12-03-recompnite-design.md` — read it before Task 1.

## Global Constraints

- Repo root `C:\Projects\RecompNite`; projects `src/RecompNite.csproj` (SDK-style, `net462`, like
  `C:\Projects\UniPSound\UniPlaySong\src\UniPlaySong.csproj`) and `tests/RecompNite.Tests.csproj`.
- Version from `version.txt` (start `0.1.0`); `extension.yaml` `Type: GameLibrary`, `Module: RecompNite.dll`.
- Never download, host or locate game data. Ask the player for their own file only when a manifest needs `{game}`.
- Network: catalog and curated list cached 6 h; GitHub per repo cached 6 h with `If-None-Match`; back off on
  403/408/429/5xx; User-Agent `RecompNite/<version>`; no personal details in any request.
- URLs: catalog `https://recomplauncher.com/pc-catalog.json`; curated
  `https://raw.githubusercontent.com/aHuddini/RecompNite/main/catalog/curated.json` (bundled copy in the `.pext`).
- Source names exactly `RecompNite` (curated) and `RecompLauncher` (full list). Attribution text exactly
  `Catalog data from RecompLauncher (recomplauncher.com)`.
- UI text and settings descriptions never mention internals (class names, libraries). Pills always carry text.
- UPS conventions: `_camelCase` fields, `//` comments only where they carry a why, shared values in
  `src/Common/Constants.cs` under `#region`, one class's tuning as `private const` under `// Tuning`.
- Commits end with exactly `Co-Authored-By: Claude`. Local commits only; no remote, push or publish without the owner.
- Verify after every task: `dotnet build -c Release` then `dotnet test tests/RecompNite.Tests.csproj -c Release`.

## Review Focus

1. A catalog app missing optional blocks (`boot`, `launcher`, `files`, `ai`, `tags` null) → entry still builds,
   fields show "Not stated"; no exception. Pinned in Task 2 (`Parse_AppWithNoOptionalBlocks_Loads`).
2. Offline first run (no cache, no network) → bundled curated list still produces library entries with no
   catalog-only data, no crash. Pinned in Task 5 (`Load_OfflineNoCache_UsesBundledCurated`).
3. Update over an install whose save folder sits inside `{install}` → saves untouched, overwritten files backed up.
   Pinned in Task 9 (`ExtractOver_KeepsFilesNotInArchive_AndBacksUpOverwritten`).
4. An archive with one top-level folder vs files at root → program lands at `<folder>\<program>` either way.
   Pinned in Task 9 (`Extract_SingleTopFolder_IsFlattened`).
5. Paths with spaces in `{game}` / `{install}` → arguments quoted so the port receives one argument. Pinned in
   Task 11 (`Plan_GamePathWithSpaces_IsOneArgument`).

---

### Task 1: Repo scaffold that builds, tests and packages

**Files:**
- Create: `.gitignore`, `version.txt`, `extension.yaml`, `icon.png` (placeholder 256×256), `Manifest/installer.yaml`,
  `CHANGELOG.md`, `README.md`, `CLAUDE.md`, `AGENTS.md`, `catalog/curated.json`, `scripts/package_extension.ps1`,
  `src/RecompNite.csproj`, `src/RecompNitePlugin.cs`, `src/Common/Constants.cs`, `src/Properties/AssemblyInfo.cs`,
  `tests/RecompNite.Tests.csproj`, `tests/SmokeTests.cs`
- Move in: the spec and this plan are already under `docs/superpowers/`.

**Interfaces:**
- Produces: `RecompNitePlugin : LibraryPlugin` with `Id` = a new GUID (also in `extension.yaml` `Id:` as
  `RecompNite.<guid>`), `Name => "RecompNite"`, `GetGames` returning empty for now.
- Produces: `Constants` regions `Urls` (catalog, curated, GitHub API base), `Sources` (`"RecompNite"`,
  `"RecompLauncher"`), `Text.Attribution`.

- [ ] **Step 1:** `git init`; copy and adapt from UniPlaySong: `CLAUDE.md` (house rules, build steps, conventions —
  drop audio-specific sections), `AGENTS.md` verbatim, `scripts/package_extension.ps1` (paths, module name, also
  copies `catalog/curated.json` and SharpCompress + its dependency DLLs into the package).
- [ ] **Step 2:** `Manifest/installer.yaml` with one `0.1.0` package and a placeholder entry
  `- '[New] First release: recomp and decomp ports as a Playnite library.'`; `CHANGELOG.md` with `## [0.1.0] -
  Unreleased`. `catalog/curated.json` = `{"version":1,"titles":[{"app":"opentricky","pick":"opentricky"},
  {"title":"super-mario-64","addProjects":["sm64coopdx"]},{"title":"the-legend-of-zelda-majora-s-mask"}]}`.
- [ ] **Step 3:** test `SmokeTests.Plugin_TypeIsLibraryPlugin` asserts
  `typeof(LibraryPlugin).IsAssignableFrom(typeof(RecompNitePlugin))`.
- [ ] **Step 4:** run build + test. Expected: build succeeded, 1 passed. Run the package script. Expected: a
  `RecompNite-0_1_0.pext` under `pext/`.
- [ ] **Step 5:** parse `Manifest/installer.yaml` with any YAML parser (e.g. `python -c "import yaml,sys;
  yaml.safe_load(open(sys.argv[1],encoding='utf-8'))" Manifest/installer.yaml`). Expected: no error.
- [ ] **Step 6:** commit `chore: scaffold RecompNite library add-on` (include `docs/`).

### Task 2: Catalog model and parser

**Files:**
- Create: `src/Catalog/RlCatalog.cs` (model classes), `src/Catalog/CatalogParser.cs`,
  `tests/Fixtures/catalog-sample.json`, `tests/Catalog/CatalogParserTests.cs`, `tools/make-fixture.py`

**Interfaces:**
- Produces model (Newtonsoft `[JsonProperty]` snake/lower names as in the JSON):
  `RlCatalog { int CatalogVersion; List<RlApp> Apps; List<RlTitle> Titles; List<RlOrigin> Origins; Dictionary<string,string> Replaced }`;
  `RlTitle { Id, Name, Origin, Pick /* "pc:<appId>" */, Why, List<string> Pc }`;
  `RlApp { Id, Name, Game, Origin, Repo, Version, Tag, Released, Title /* title id or null */, int Stars, int Releases, int Issues, string Players, Blurb, Needs, License, Status, StatusNote, bool? Archived, bool Soon, bool Installer, List<string> Systems, Dictionary<string,string> Assets, Dictionary<string,RlFile> Files, List<string> Tags, List<string> Features, RlAi Ai, RlAbout About, Icon, Cover, Hero, RlBoot Boot, RlManifest Launcher, List<RlSubGame> Games }`;
  `RlFile { Name, Sha256, Scan }`; `RlAi { List<string> Uses; By; Note }`; `RlAbout { long? Igdb; Url; Name; Released }`;
  `RlBoot { Kind, Start, StartIs, PlayerNote, Multiplayer, RlBootFiles Files, RlBootInstaller Installer }`;
  `RlBootFiles { How, Accepts, What }`; `RlBootInstaller { ThenStart }`;
  `RlManifest { RlStart Start; RlPrepare Prepare; RlGameInput Game; List<string> Saves }`;
  `RlStart { List<string> Program; List<string> Args; Dictionary<string,string> Env }`;
  `RlPrepare { List<string> Program; List<string> Args; Dictionary<string,string> Env; Label; int? Timeout }`;
  `RlGameInput { Kind; Label }`; `RlSubGame { Id; Name; RlAbout About; Icon; Cover; Hero }`.
- Produces: `static RlCatalog CatalogParser.Parse(string json)` — throws `CatalogFormatException` when
  `catalogVersion` is not 1 or `apps` is missing.

- [ ] **Step 1:** `tools/make-fixture.py <pc-catalog.json> <out>` keeps apps `zelda64recomp, 2ship2harkinian,
  ghostship, super-mario-64-recomp, sm64coopdx, sm64coopdx-2, skate3recomp, opentricky, gen1recomp, athelas,
  projectcane, dbz1, crashott-pc, xerenge, rerac-launcher, razdor`, the titles that reference any of them, all
  `origins`, and `replaced` entries pointing at kept ids; plus one synthetic app `bare-app` with only `id, name,
  game, origin, repo, systems, assets`. Run it against a fresh download into `tests/Fixtures/catalog-sample.json`.
- [ ] **Step 2:** tests:
  - `Parse_Sample_ReadsTitlesAndApps`: `Titles` contains `super-mario-64` with `Pick == "pc:ghostship"`;
    `Apps.Single(a => a.Id == "opentricky")` has `Origin == "xbox"`, `Title == null`,
    `Files["windows"].Scan == "green"`, `Boot.Start == "OpenTricky.exe"`.
  - `Parse_ManifestBlock`: `skate3recomp` has `Launcher.Start.Env["SKATE3_INSTALL_ISO"] == "{game}"`,
    `Launcher.Prepare.Timeout == 1800`, `Launcher.Saves` contains `"{install}/saves"`.
  - `Parse_AppWithNoOptionalBlocks_Loads`: `bare-app` has `Boot == null`, `Ai == null`, `Tags` empty or null.
  - `Parse_WrongVersion_Throws`: `{"catalogVersion":2,"apps":[]}` → `CatalogFormatException`.
- [ ] **Step 3:** run tests. Expected: FAIL (types missing). Implement. Expected: PASS.
- [ ] **Step 4:** commit `feat(catalog): parse RecompLauncher catalog`.

### Task 3: Classifiers (pure)

**Files:**
- Create: `src/Library/Installability.cs`, `src/Library/DownloadKindResolver.cs`, `src/Library/GameNameKey.cs`,
  `src/Library/MultiplayerClassifier.cs`, `src/Library/AiUsageFormatter.cs`, `src/Library/PlayerScore.cs`,
  `src/Library/PlatformMap.cs`, `src/Library/ScanPolicy.cs`, `src/Curated/CuratedList.cs`
- Test: `tests/Library/ClassifierTests.cs`

**Interfaces:**
- Produces: `CuratedList { int Version; List<CuratedEntry> Titles }`;
  `CuratedEntry { Title; App; Pick; List<string> AddProjects; Note; RlAi Ai; Multiplayer; Rating; List<string> Saves; Kind }`.
- Produces: `bool Installability.IsInstallable(RlApp a)` — `windows` in `Systems`, `Assets["windows"]` present, not
  `Soon`, `Boot?.Kind` not `not-a-game`/`source`, asset extension one of `.zip .7z .rar .tar.gz .tar.xz .exe .msi`.
- Produces: `enum DownloadKind { Archive, SingleProgram, Installer, Unsupported }`;
  `DownloadKind DownloadKindResolver.Resolve(RlApp a, string assetName, string curatedKind)` — curated kind wins;
  `.exe`/`.msi` → Installer when `Boot.Kind == "installer"` or `a.Installer`, else `.msi` → Installer, `.exe` →
  SingleProgram; archives → Archive.
- Produces: `string GameNameKey.Normalize(string game)` — lower-case, letters and digits only.
- Produces: `enum Multiplayer { NotStated, None, Online, Local, Both, Unspecified }`;
  `Multiplayer MultiplayerClassifier.Classify(RlApp a, CuratedEntry c)`.
- Produces: `enum AiSource { NotStated, Developer, RecompLauncher, RecompNite }`;
  `AiUsage { IReadOnlyList<string> Uses; AiSource Source; string Note; string PillText; string Sentence }`;
  `AiUsage AiUsageFormatter.Describe(RlApp a, CuratedEntry c)`.
- Produces: `int? PlayerScore.Parse(string why)`; `string PlatformMap.ToSpecId(string origin)` (null if unmapped);
  `enum ScanVerdict { Clear, Warn, Block }`; `ScanVerdict ScanPolicy.Evaluate(RlApp a)`.

- [ ] **Step 1:** tests (TestCase where several inputs):
  - `Installable`: `opentricky` true, `athelas` true, `projectcane` true, `dbz1` true, `crashott-pc` true,
    app with `Soon = true` false, app with `Assets["windows"] = "x.bat"` false.
  - `DownloadKind`: `("dbz1", asset ".exe") → SingleProgram`; `crashott-pc → Installer`; `rerac-launcher` `.msi` →
    Installer; `athelas → Archive`; curated kind `"installer"` on `dbz1` → Installer.
  - `Normalize("Super Mario 64 [Co-op DX]") == "supermario64coopdx"`; `Normalize("SSX Tricky") == "ssxtricky"`.
  - Multiplayer: `boot.multiplayer "both"` → Both; tags `["Netplay"]` → Online; `["Split-screen Co-op"]` → Local;
    `["Online","Local Co-op"]` → Both; `["Multiplayer"]` → Unspecified; none → NotStated; curated `"none"` → None.
  - AI: `{uses:[code],by:store}` → Source RecompLauncher, PillText `"AI: code"`; `{uses:[code,art],by:developer,
    note:"x"}` → Source Developer, PillText `"AI: code, art"`, Note `"x"`; null → NotStated, PillText
    `"AI: not stated"`; curated `{uses:[]}` → Source RecompNite, PillText `"No AI"`.
  - `PlayerScore.Parse("Easy Setup · Settings in the launcher · 97% from players") == 97`; `Parse("Easy Setup") == null`.
  - `PlatformMap`: `xbox→xbox, x360→xbox360, xone→xbox_one, xseries→xbox_series, n64→nintendo_64,
    ps1→sony_playstation, ps2→sony_playstation2, ps3→sony_playstation3, ps4→sony_playstation4, gc→nintendo_gamecube,
    wii→nintendo_wii, wiiu→nintendo_wiiu, snes→nintendo_super_nes, nes→nintendo_nes, gb→nintendo_gameboy,
    gbc→nintendo_gameboycolor, gba→nintendo_gameboyadvance, ds→nintendo_ds, 3ds→nintendo_3ds, switch→nintendo_switch,
    switch2→nintendo_switch2, vb→nintendo_virtualboy, dc→sega_dreamcast, saturn→sega_saturn, genesis→sega_genesis,
    s32x→sega_32x, gg→sega_gamegear, psp→sony_psp, vita→sony_vita, ps5→sony_playstation5, pce→nec_turbografx_16,
    cdi→philips_cdi, amiga→commodore_amiga, pc→pc_windows`; `arcade`, `mobile`, `other` → null.
  - ScanPolicy: `xerenge` (red) → Block; `scan "yellow"` → Warn; `"pending"` → Warn; no `files` → Warn; green → Clear.
- [ ] **Step 2:** run, expect FAIL; implement; expect PASS. Commit `feat(library): classifiers for kind, multiplayer, AI, scan`.

### Task 4: Library builder (pure)

**Files:**
- Create: `src/Library/LibraryEntry.cs`, `src/Library/LibraryBuilder.cs`
- Test: `tests/Library/LibraryBuilderTests.cs`

**Interfaces:**
- Consumes: Task 2 model, Task 3 classifiers, `CuratedList`.
- Produces: `LibraryEntry { string GameId; string Name; string Origin; bool IsCurated; CuratedEntry Curated; RlTitle Title; RlSubGame SubGame; IReadOnlyList<RlApp> Projects; string DefaultProjectId }`.
- Produces: `IReadOnlyList<LibraryEntry> LibraryBuilder.Build(RlCatalog catalog, CuratedList curated, bool includeFullList)`
  — curated entries first in curated-file order, then the rest by `Name`. Projects = installable apps only
  (`replaced` resolved); an entry with none is dropped. Title entries: `GameId = title.Id`. Title-less groups:
  `GameId = "g:" + origin + ":" + GameNameKey.Normalize(game)`, origin `pc` excluded unless curated. `Games[]`
  apps: one group per sub-game (`GameNameKey` of `SubGame.Name`), shared project. Default project: curated `Pick` →
  `title.Pick` (strip `pc:`) → most `Stars` among non-`Block` projects → most stars overall.

- [ ] **Step 1:** tests on the fixture:
  - `Build_CuratedOnly_ReturnsCuratedInFileOrder`: with Task 1's curated list and `includeFullList:false`, GameIds
    are `["g:xbox:ssxtricky","super-mario-64","the-legend-of-zelda-majora-s-mask"]`, all `IsCurated`.
  - `Build_AddProjects_AttachesToTitle`: `super-mario-64` Projects contain `ghostship` and `sm64coopdx`;
    `DefaultProjectId == "ghostship"`.
  - `Build_CuratedPickWins`: curated `{title:"super-mario-64", pick:"sm64coopdx-2"}` → default `sm64coopdx-2`.
  - `Build_FullList_AddsTitleLessConsoleGroups_NotPc`: `includeFullList:true` contains `g:gb:pokemonred` (from
    `gen1recomp` sub-games) and not any `g:pc:` entry from `razdor`.
  - `Build_RedProjectNeverDefault`: a title whose only higher-star project is `Block` defaults to the clear one.
  - `Build_NoInstallableProject_Dropped`.
- [ ] **Step 2:** FAIL → implement → PASS. Commit `feat(library): build entries from curated list and catalog`.

### Task 5: Cached fetching and catalog loading

**Files:**
- Create: `src/Net/CachedFetcher.cs`, `src/Net/FetchResult.cs`, `src/Catalog/CatalogService.cs`
- Test: `tests/Net/CachedFetcherTests.cs`, `tests/Catalog/CatalogServiceTests.cs` (fake `HttpMessageHandler`)

**Interfaces:**
- Produces: `CachedFetcher(string cacheDir, HttpMessageHandler handler, Func<DateTime> utcNow, string userAgent)`;
  `Task<FetchResult> GetAsync(string url, TimeSpan maxAge, bool force, CancellationToken ct)`;
  `FetchResult { string Body; bool FromCache; bool Stale; }`. Cache files keyed by SHA-1 of the URL with a sidecar
  `.meta.json` (`etag`, `fetchedUtc`). Fresh cache → no request. Expired → request with `If-None-Match`; 304 →
  cache, refresh `fetchedUtc`. 403/408/429/5xx or network error → cached body with `Stale = true`, back-off
  30 s doubling to 1 h; no cache → `FetchFailedException`. Honour `Retry-After`.
- Produces: `CatalogService(CachedFetcher fetcher, string bundledCuratedPath)`;
  `Task<(RlCatalog Catalog, CuratedList Curated)> LoadAsync(bool force, CancellationToken ct)` — catalog null when
  unavailable; curated from network → cache → bundled file.

- [ ] **Step 1:** tests: `Get_FreshCache_NoRequest`; `Get_Expired_SendsIfNoneMatch_304UsesCache`;
  `Get_429_ReturnsStaleCache_AndBacksOff` (second call within 30 s sends nothing);
  `Get_NoCacheAndOffline_Throws`; `Load_OfflineNoCache_UsesBundledCurated` (handler throws `HttpRequestException`,
  result `Catalog == null`, `Curated.Titles.Count == 3`).
- [ ] **Step 2:** FAIL → implement → PASS. Commit `feat(net): cached catalog and curated list loading`.

### Task 6: Install store

**Files:**
- Create: `src/Install/InstallRecord.cs`, `src/Install/InstallStore.cs`
- Test: `tests/Install/InstallStoreTests.cs`

**Interfaces:**
- Produces: `InstallRecord { string AppId; string Folder; string Tag; string Program; DownloadKind Kind; string GameFilePath; string PrepareDoneForTag; bool FirstRunNoteShown }`.
- Produces: `InstallStore(string filePath)`: `InstallRecord Get(string appId)`, `IReadOnlyList<InstallRecord> All()`,
  `void Put(InstallRecord r)`, `void Remove(string appId)`, `string SelectedProject(string gameId)`,
  `void SelectProject(string gameId, string appId)`. Saves atomically (write temp, `File.Replace`/move).

- [ ] **Step 1:** tests `PutThenReload_RoundTrips`, `SelectProject_Persists`, `CorruptFile_StartsEmpty_KeepsBadCopy`
  (bad JSON renamed to `.bad`).
- [ ] **Step 2:** FAIL → implement → PASS. Commit `feat(install): persistent install records`.

### Task 7: Library in Playnite (GetGames + settings)

**Files:**
- Create: `src/Library/GameMetadataMapper.cs`, `src/Library/PillBuilder.cs`, `src/Settings/RecompNiteSettings.cs`,
  `src/Settings/RecompNiteSettingsViewModel.cs`, `src/Settings/RecompNiteSettingsView.xaml(.cs)`
- Modify: `src/RecompNitePlugin.cs`
- Test: `tests/Library/GameMetadataMapperTests.cs`, `tests/Library/PillBuilderTests.cs`

**Interfaces:**
- Consumes: `LibraryBuilder`, `CatalogService`, `InstallStore`, classifiers.
- Produces: `enum PillKind { Neutral, Good, Info, Warn, Bad }`; `Pill { string Text; PillKind Kind; string Tooltip }`;
  `IReadOnlyList<Pill> PillBuilder.For(LibraryEntry e, RlApp project, InstallRecord installed, string latestTag)`
  — order: source (`Curated`/`RecompLauncher`), `Recommended` when project is default, curated rating, `NN% players`,
  AI pill, multiplayer (`Online`/`Local`/`Online + Local`/`Multiplayer`; none when NotStated), `Checked` when
  `Files["windows"].Sha256` present and Clear, `Scan: red` (Bad) / `Scan: not clear` (Warn), status
  (`Ended`/`Abandoned`/`Paused`/`Archived`, Warn), `Update <old> → <new>` when tags differ.
- Produces: `GameMetadata GameMetadataMapper.Map(LibraryEntry e, RlApp project, InstallRecord installed)` —
  `GameId`, `Name`, `Source = new MetadataNameProperty(e.IsCurated ? "RecompNite" : "RecompLauncher")`, platform via
  `MetadataSpecProperty(PlatformMap)`, `IsInstalled`/`InstallDirectory` from record, cover/icon/background from
  sub-game or project, links (repo, RecompLauncher page `https://recomplauncher.com`, IGDB), Features
  (`Online Multiplayer`/`Local Multiplayer`), Tags (`AI: …`, `RecompNite: <rating>`), `CommunityScore`, release
  date from `About.Released`, HTML description: blurb, "What you need" (`Needs` / `Boot.Files.What`), first-run
  note, AI sentence, multiplayer, rating, attribution line for full-list games.
- Produces: `RecompNiteSettings { bool IncludeFullList = false; string InstallRoot = %USERPROFILE%\RecompNite }`
  (UPS `ISettings` pattern: `BeginEdit/EndEdit/CancelEdit/VerifySettings`).
- Plugin: `GetGames` loads catalog (cached), builds entries, maps each with its selected project; after import,
  removes this plugin's uninstalled games whose GameId is no longer produced (full list turned off). Settings page:
  full-list toggle, install folder picker, Refresh catalog button, attribution text.

- [ ] **Step 1:** tests: `Map_OpenTricky_IsSsxTrickyOnXbox` (Name `"SSX Tricky"`, platform spec `xbox`, Source
  `RecompNite`); `Map_FullListEntry_SourceRecompLauncher_HasAttribution`; `Map_Installed_SetsInstallDirectory`;
  `Pills_RedProject_HasScanRed_NoChecked`; `Pills_Ghostship_Recommended_And97Players`.
- [ ] **Step 2:** FAIL → implement → PASS.
- [ ] **Step 3:** package, install the `.pext` in Playnite, update library. Expected: three curated games appear,
  uninstalled, with covers; toggling the full list on adds hundreds under source RecompLauncher; off removes them.
- [ ] **Step 4:** commit `feat(library): curated and full-list games in Playnite`.

### Task 8: GitHub releases

**Files:**
- Create: `src/Net/GitHubReleasesClient.cs`, `src/Net/GhRelease.cs`, `src/Install/AssetMatcher.cs`
- Test: `tests/Net/GitHubReleasesClientTests.cs`, `tests/Install/AssetMatcherTests.cs`

**Interfaces:**
- Produces: `GhRelease { TagName; Name; Body; DateTime? PublishedAt; bool Prerelease; bool Draft; List<GhAsset> Assets }`;
  `GhAsset { Name; BrowserDownloadUrl; long Size }`.
- Produces: `GitHubReleasesClient(CachedFetcher f)`: `Task<IReadOnlyList<GhRelease>> GetReleasesAsync(string repo, bool force, CancellationToken ct)`
  (`https://api.github.com/repos/{repo}/releases?per_page=30`, 6 h); `static GhRelease Latest(IReadOnlyList<GhRelease> rs)`
  — newest non-draft non-prerelease, else newest non-draft.
- Produces: `GhAsset AssetMatcher.Match(string glob, IEnumerable<GhAsset> assets)` — `*` any run, case-insensitive,
  whole name; null when none.

- [ ] **Step 1:** tests: `Latest_SkipsPrereleaseAndDraft`; `Match_GlobStar` (`"OpenTricky-*-win64.zip"` matches
  `OpenTricky-0.1.6-win64.zip`, not `OpenTricky-0.1.6-linux.zip`); `Match_NoMatch_Null`.
- [ ] **Step 2:** FAIL → implement → PASS. Commit `feat(net): GitHub releases and asset matching`.

### Task 9: Download, verify and unpack

**Files:**
- Create: `src/Install/ChecksumVerifier.cs`, `src/Install/ArchiveExtractor.cs`, `src/Install/PortInstaller.cs`
- Test: `tests/Install/ArchiveExtractorTests.cs`, `tests/Install/ChecksumVerifierTests.cs`

**Interfaces:**
- Produces: `bool ChecksumVerifier.Verify(string file, string sha256Hex)` (case-insensitive).
- Produces: `IReadOnlyList<string> ArchiveExtractor.ExtractOver(string archivePath, string folder, string overwriteBackupDir)`
  — SharpCompress `ArchiveFactory`/`ReaderFactory`; one top-level folder flattened; existing files that will be
  overwritten are copied to `overwriteBackupDir` first (when not null); files not in the archive untouched; returns
  written relative paths; rejects entries escaping `folder` (`..`, rooted).
- Produces: `PortInstaller(GitHubReleasesClient gh, HttpMessageHandler handler, string tempDir)`;
  `Task<InstallResult> DownloadAsync(RlApp app, GhRelease release, IProgress<double> p, CancellationToken ct)` →
  `InstallResult { string FilePath; GhAsset Asset; bool Checked; }` — asset via `AssetMatcher(app.Assets["windows"])`;
  when `app.Files["windows"].Name == asset.Name` verify sha256, mismatch → delete file, throw
  `ChecksumMismatchException`. `void PlaceSingleProgram(string file, string folder, string programName)`.

- [ ] **Step 1:** tests (archives built in the test with SharpCompress writers in a temp dir):
  `Extract_SingleTopFolder_IsFlattened` (zip with `Game-1.0/Game.exe` → `<folder>/Game.exe`);
  `Extract_RootFiles_StayAtRoot`; `ExtractOver_KeepsFilesNotInArchive_AndBacksUpOverwritten` (existing `saves/a.sav`
  and `Game.exe`; after extract `saves/a.sav` unchanged, old `Game.exe` in backup dir);
  `Extract_TarGz_Works`; `Extract_PathTraversal_Rejected`; `Verify_MatchesAndMismatches`.
- [ ] **Step 2:** FAIL → implement → PASS. Commit `feat(install): download, verify and unpack ports`.

### Task 10: Install, uninstall and project choice in Playnite

**Files:**
- Create: `src/Install/ProgramResolver.cs`, `src/Install/InstallerRunner.cs`, `src/Install/UninstallerFinder.cs`, `src/Playnite/RecompNiteInstallController.cs`,
  `src/Playnite/RecompNiteUninstallController.cs`, `src/UI/PillsControl.xaml(.cs)`, `src/UI/ProjectPickerWindow.xaml(.cs)`
- Modify: `src/RecompNitePlugin.cs`
- Test: `tests/Install/UninstallerFinderTests.cs`, `tests/Install/ProgramResolverTests.cs`

**Interfaces:**
- Produces: `string ProgramResolver.Resolve(RlApp app, string folder)` — first existing of `Launcher.Start.Program`
  entries, else `Boot.Start`, else `Boot.Installer.ThenStart`; null when none exists (caller asks the user once).
- Produces: `Task<int> InstallerRunner.RunAsync(string path)` (`.msi` → `msiexec /i "<path>"`), waits for exit.
- Produces: `string UninstallerFinder.Find(string folder)` — `unins*.exe` then `uninstall*.exe`, top level.
- Install controller flow: picker (curated pick first; rows show name + `PillsControl` + stars, last release, release
  count, needs) → `ScanPolicy` Block → confirm "Install anyway" → download → by `DownloadKind`: archive into
  `<InstallRoot>\<appId>`, single program copied, installer run then folder confirm dialog → `ProgramResolver` (ask
  for exe if null) → `InstallStore.Put` → `InvokeOnInstalled`. Game menu: "Choose project…", "Locate existing
  install…" (accepted only when `ProgramResolver` finds the program). "Choose project…" on an installed game offers
  to install the new project alongside; Play and the library entry follow the selected project. Uninstall: save backup (Task 12 hook; until
  then a no-op), confirm naming the folder, archive/single → delete folder; installer → run uninstaller or tell the
  user to remove it in Windows Settings; never delete an installer's folder.

- [ ] **Step 1:** tests: `Resolve_ManifestProgramFirst`, `Resolve_FallsBackToBootStart`, `Resolve_None_Null`,
  `FindUninstaller_PrefersUnins`.
- [ ] **Step 2:** FAIL → implement → PASS.
- [ ] **Step 3:** package; in Playnite install SSX Tricky (OpenTricky). Expected: picker shows pills, download
  `Checked`, game becomes installed, folder `%USERPROFILE%\RecompNite\opentricky\OpenTricky.exe`. Uninstall removes it.
- [ ] **Step 4:** commit `feat(install): install and uninstall ports from Playnite`.

### Task 11: Launch planning, setup step and Play

**Files:**
- Create: `src/Launch/PlaceholderContext.cs` (also `static class Placeholders`), `src/Launch/LaunchPlanner.cs`, `src/Launch/CommandLine.cs`,
  `src/Launch/PrepareRunner.cs`, `src/Playnite/RecompNitePlayController.cs`, `src/UI/GameFilePrompt.cs`
- Modify: `src/RecompNitePlugin.cs`
- Test: `tests/Launch/LaunchPlannerTests.cs`, `tests/Launch/PrepareRunnerTests.cs`

**Interfaces:**
- Produces: `PlaceholderContext { Install; Data /* Install + "\\recompdata" */; Game; Documents; Local; Config; AppData; Home }`
  with `static PlaceholderContext For(string install, string game)` filling the Windows folders
  (`{config}` and `{appdata}` = Roaming, `{local}` = Local).
- Produces: `string Placeholders.Resolve(string template, PlaceholderContext c)` — `{install} {data} {game}
  {input:game} {documents} {local} {config} {appdata} {home}`; `/` → `\`.
- Produces: `LaunchPlan { Program; string Arguments; Dictionary<string,string> Env; WorkingDir; bool NeedsGameFile; PreparePlan Prepare }`;
  `PreparePlan { Program; string Arguments; Dictionary<string,string> Env; Label; TimeSpan? Timeout }`;
  `LaunchPlan LaunchPlanner.Plan(RlApp app, InstallRecord rec)` — env always includes
  `RECOMPLAUNCHER_DATA = Data` when the app has a `Launcher`; `NeedsGameFile` when any template uses `{game}` or
  `{input:game}` and `rec.GameFilePath` is empty; `Prepare` only when `Launcher.Prepare != null` and
  `rec.PrepareDoneForTag != rec.Tag`.
- Produces: `string CommandLine.Join(IEnumerable<string> args)` (Windows `CommandLineToArgvW` quoting rules).
- Produces: `Task<PrepareResult> PrepareRunner.RunAsync(PreparePlan p, IProgress<(double? Fraction, string Text)> progress, CancellationToken ct)`
  — no window, reads stdout as UTF-8, parses `progress <0-1> <text>`, kills after 1 h with no output or after
  `Timeout`; `PrepareResult { int ExitCode; bool TimedOut; string LastLines }`.
- Play controller: `NeedsGameFile` → `GameFilePrompt` (file or folder per `Launcher.Game.Kind`, title =
  `Launcher.Game.Label`) → store path; `Prepare` → run with progress dialog; non-zero → error with `LastLines`,
  Play aborted; success → `PrepareDoneForTag = Tag`. Creates `Data` dir, starts the process with env, raises
  `InvokeOnStarted`, `InvokeOnStopped` with session length on exit. No manifest: program, no args, folder as working
  dir; `Boot.Files.What` / `Boot.PlayerNote` shown once (`FirstRunNoteShown`). Game menu "Change game file…".

- [ ] **Step 1:** tests: `Plan_Skate3_SetsEnvFromGameFile` (`Env["SKATE3_INSTALL_ISO"] == @"D:\isos\skate3.iso"`,
  `Env["RECOMPLAUNCHER_DATA"]` ends with `\recompdata`); `Plan_GamePathWithSpaces_IsOneArgument` (args template
  `["--dvd","{game}"]`, game `C:\My Games\a.iso` → `--dvd "C:\My Games\a.iso"`); `Plan_NoGameFile_NeedsGameFile`;
  `Plan_PrepareDone_NoPrepare`; `Plan_NoManifest_ProgramOnly`; `Prepare_ParsesProgressLines` (run `cmd /c echo
  progress 0.5 Unpacking` → progress `(0.5,"Unpacking")`, exit 0).
- [ ] **Step 2:** FAIL → implement → PASS.
- [ ] **Step 3:** in Playnite play SSX Tricky. Expected: port starts from its folder; Playnite tracks the session.
- [ ] **Step 4:** commit `feat(launch): manifest-driven launch and setup step`.

### Task 12: Save backups

**Files:**
- Create: `src/Saves/SaveLocator.cs`, `src/Saves/SaveBackupService.cs`
- Modify: `src/RecompNitePlugin.cs` (hooks + menu), `src/Playnite/RecompNiteUninstallController.cs`
- Test: `tests/Saves/SaveLocatorTests.cs`, `tests/Saves/SaveBackupServiceTests.cs`

**Interfaces:**
- Produces: `IReadOnlyList<string> SaveLocator.Patterns(RlApp app, CuratedEntry c, string userFolder)` — curated
  `Saves` → `Launcher.Saves` → `userFolder` → empty; `IReadOnlyList<string> SaveLocator.Resolve(IEnumerable<string> patterns, PlaceholderContext ctx)`
  — `*` only in the last segment; a `*` earlier matches nothing.
- Produces: `SaveBackupService(string backupsRoot /* <InstallRoot>\_saves */, Func<DateTime> now)`;
  `SaveBackup Backup(string appId, IReadOnlyList<string> resolvedPaths)` (skips `recompdata\cache` and files
  > 64 MB, keeps newest 10, returns null when nothing to copy); `IReadOnlyList<SaveBackup> List(string appId)`;
  `void Restore(string appId, string backupId, IReadOnlyList<string> resolvedPaths)` (backs up current first);
  `SaveBackup { Id /* yyyy-MM-dd_HHmmss */; DateTime Created; long Bytes }`. Each backup stores a `map.json` from
  original absolute path to copied relative path.
- Hooks: `OnGameStopped` for this plugin's games; before update and uninstall. Menu: "Back up saves now",
  "Restore saves…", "Set save folder…"; unknown location → menu shows "Save location unknown". Reinstall offers to
  restore the latest backup.

- [ ] **Step 1:** tests: `Patterns_CuratedWinsOverManifest`; `Resolve_StarInLastSegmentOnly`;
  `Backup_SkipsCacheAndLargeFiles`; `Backup_KeepsNewest10`; `Restore_BacksUpCurrentFirst`.
- [ ] **Step 2:** FAIL → implement → PASS. Commit `feat(saves): back up and restore port saves`.

### Task 13: Updates and release history

**Files:**
- Create: `src/Install/UpdateService.cs`, `src/UI/ReleaseHistoryWindow.xaml(.cs)`
- Modify: `src/RecompNitePlugin.cs`
- Test: `tests/Install/UpdateServiceTests.cs`

**Interfaces:**
- Produces: `static bool UpdateService.IsUpdate(InstallRecord rec, GhRelease latest)` — tags differ
  (case-insensitive, leading `v` ignored) and `latest` not null.
- Produces: `Task UpdateService.UpdateAsync(LibraryEntry e, RlApp app, InstallRecord rec, CancellationToken ct)` —
  save backup → download + verify → archive: `ExtractOver` with backup dir `<folder>\.recompnite-backup\<oldTag>`,
  keep newest 2 backup dirs (`static void UpdateService.PruneBackups(string folder, int keep)`); single program: replace; installer: run new installer → record new tag; prepare re-runs
  on next Play (tag changed).
- Plugin: check installed games at `OnApplicationStarted` and every 6 h (`DispatcherTimer`); notification id
  `recompnite-update-<appId>` text `Update available: <game> <old> → <new>`; game menu "Update", "Release history"
  (window lists tag, date, name, body as plain text, newest first, with pills from Task 7).

- [ ] **Step 1:** tests: `IsUpdate_IgnoresLeadingV` (`v1.2.2` vs `1.2.2` → false); `IsUpdate_NewTag_True`;
  `PruneBackups_KeepsTwo`.
- [ ] **Step 2:** FAIL → implement → PASS.
- [ ] **Step 3:** in Playnite edit an install record's tag to an older one, restart. Expected: notification, Update
  works, saves untouched, `.recompnite-backup` holds the old files.
- [ ] **Step 4:** commit `feat(install): update check, update and release history`.

### Task 14: Docs and release-ready package

**Files:**
- Modify: `README.md`, `CHANGELOG.md`, `Manifest/installer.yaml`, `CLAUDE.md` (architecture section filled from
  what was built), `catalog/curated.json` (owner's real picks when given)

- [ ] **Step 1:** README: what it is, the curated vs full list, "you need your own copy", AI and scan labels,
  attribution, install steps; "What's New" one line per item. CHANGELOG `0.1.0` Added bullets (≤40 words, no
  sub-bullets). Manifest `0.1.0` entry rewritten as one `[New]` line per headline feature, grouped per house rules,
  YAML parsed to check.
- [ ] **Step 2:** full pipeline: `dotnet clean -c Release`, build, test, package. Expected: all green, `.pext` built.
- [ ] **Step 3:** commit `docs: README, CHANGELOG and manifest for 0.1.0`. Stop: GitHub repo, push and release
  need the owner.
