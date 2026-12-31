# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [0.4.0] - 2026-12-31

### Added
- New games added section in the Recomps view, with a New filter, the date each game was listed and one notification for the month's new games.
- RecompHaven's grade, stage and AI flag on ports it lists as well, linking to the game's RecompHaven page.
- Community Discovered section for suggested GitHub ports RecompLauncher does not list, starting with NVForever; ports RecompHaven does not list either are labelled Unscanned and ask before installing, or before updating an install never asked about (#1).
- Community port downloads compared with GitHub's checksum, a mismatch stopping the install.
- RecompLauncher in Playnite's third-party clients and Extensions menus when installed, opening in Big Picture mode from fullscreen; the clients entry needs a RecompLauncher library, which stays empty (#7).
- Ports RecompLauncher keeps in its list for newer versions, nine for Windows, Longshot among them; hosted on their projects' own servers and installed only as the file RecompLauncher scanned, the project page offered on failure (#1, #6).
- Use RecompNite's artwork and details in the game menu and after Locate existing install, replacing a game's pictures, name and description once confirmed; scores, favorites, play time and own links and tags stay (#1).

### Changed
- RecompLauncher sync logs what it picked up and why it skipped a game, with ids only and no folders (#9).
- Game facts, stars and release dates shown as tiles and source scores as badges, with the IGDB rating beside the tabs and the summary first.

### Fixed
- Attempted fix: game left in the library after an install from the Recomps view was cancelled or failed, because it was added first and never taken out (#2).
- Attempted fix: Updates for your games listed curated games outside the library (#3).
- Attempted fix: release notes showed raw HTML where a tag ran over several lines.
- Attempted fix: a game's RecompLauncher link opened the site's home page instead of the game's page; games already in the library are corrected on the next sync, and ports RecompLauncher does not list get no link (#8).
- Attempted fix: 27 GitLab ports looked up on GitHub, so nearly all failed to install; downloaded from GitLab, only as the file RecompLauncher scanned, and Project links corrected on the next sync.

### Security
- GitLab ports no longer looked up under the same name on GitHub, where anyone could have registered it and offered another download.

## [0.3.0] - 2026-12-11

### Added
- Play on a game RecompLauncher installed runs `RecompLauncher.exe --play <id>`, so RecompLauncher tracks its achievements, play time and cloud saves; without RecompLauncher found, the port starts directly.
- RecompLauncher's library watched, so its installs, removals and play time reach Playnite seconds after it writes them.
- Sync from RecompLauncher in the game menu and the Recomps view's Manage menu, adding the play time RecompLauncher recorded on any of the game's ports, installed or removed there.
- Manage button for installed games in the Recomps view, with Open folder and Uninstall.
- Suggest a port in the Recomps view and on a search with no results, copying a suggestion template and opening the pinned suggestions issue; Report a bug in settings, opening the bug form with the version filled in.
- Remakes and source ports of PC games listed, 319 games the PC-origin filter had hidden.
- Notice after install on setting the port up once, skipped for ports that bring their own game.

### Changed
- RecompLauncher's play time kept in step: time played there after a game was picked up is added on each sync, never twice.
- Curated picks no longer join the library on their own; a game joins when added or installed, or with the full list on.
- Game file asked for only by ports that pass it on every launch, before the start; a cancel returns quietly instead of showing an error.
- Recomps view sections that fit in two rows fill the first row before the second instead of stacking in one column.

### Fixed
- Ports naming their game outside the game's port list missing from the library.
- Port program guessed from the install folder when the catalog names none, instead of asking the player to pick it.

## [0.2.1] - 2026-12-07

### Fixed
- Add-on failed to load unless another add-on had brought Newtonsoft.Json 13, which it referenced but did not package; the DLL now ships in the add-on.

## [0.2.0] - 2026-12-06

### Added
- Games RecompLauncher installed shown as installed and played from its folders, with their play time added once; update and uninstall stay with RecompLauncher, and RecompNite's own install of a game wins.
- Ask where to install each game setting, offering the default folder or a picked one; each install remembers its folder, so uninstall removes only that game.
- Dialog after each install naming the folder, with Open folder.
- Game menu entries for the install folder and the port's own open-folder actions, limited to local folders under the install, data, Documents, AppData or home folders.

### Changed
- Recomps view covers reduced to 144x216.
- Settings page rebuilt as a Library, Installs and About rail with its own styles, so themes cannot restyle it.

## [0.1.0] - 2026-12-05

### Added
- Playnite library add-on listing recompiled and decompiled ports, one entry per game, with RecompNite's curated picks shown as a separate source beside the opt-in full RecompLauncher list.
- Per-game project picker with recommended project, status, player rating, stars and release data.
- Labels for AI usage, malware scan result, multiplayer and rating.
- Small dark blue R block drawn once on each RecompNite game's icon, from the catalog icon, else the cover, else a plain tile; an icon changed later by the player is kept.
- Port install from GitHub releases for zip, rar, tar.gz, tar.xz, 7z, exe and msi downloads, with checksum verification and a confirmation before any red-scan download or any install into a folder that already holds files.
- Manifest-driven launch with game-file prompt and one-time setup step.
- Uninstall and update with release history, update notifications and backups of replaced files.
- Save backups after each session, before update and before uninstall, with restore, for ports whose save location is known or set by the player.
- Library kept in step with the catalog without a manual Playnite library update; Refresh catalog in settings updates it at once and reports games added and removed.
- Catalog and curated list fetched again at every Playnite start and, by choice, every 1, 3, 6 or 12 hours, as compressed conditional requests; offline, the cached copy is used.
- Catalog snapshot shipped in the add-on, so a first start shows the library without downloading it.
- Recomps view in the desktop sidebar: a searchable, filterable grid of every game RecompNite knows, with a panel to add, install, play, update or change project; games added there stay when the full list is off.
- Recomps view covers cached as tile-size thumbnails, taken from Playnite's own copy for library games and shipped with the add-on for curated games; content-hashed images never download twice.
- Favorite heart and five-star rating in the Recomps view panel, kept in Playnite's own Favorite and User Score; a heart on favorited covers, a Favorites filter and a favorites count in the header.
- Port tab release data (first release, latest tag and date, release count) and an update history of the newest five releases as plain text, with Show all opening the full history.
- Recently updated section: the 30 games with the newest port releases, newest first, each tile showing how long ago.
- Updates for your games section after Curated: library and curated games with a port released in the last 14 days, newest first.
- Installed section at the top of the Recomps view: installed games by name, hidden when none are installed.
- Covers of games not installed shown part grey in the Recomps view, from a grey copy made once per cover.
- Case-top strips of RecompNite's own for Dreamcast, Saturn, 3DS, Vita and mobile games, which the catalog has none for.
- Port tab names the port's author and links its GitHub repository.
