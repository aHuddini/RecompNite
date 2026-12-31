# RecompNite

![Version](https://img.shields.io/github/v/release/aHuddini/RecompNite?label=version&color=blue) ![Release date](https://img.shields.io/github/release-date/aHuddini/RecompNite?label=released) ![Total Downloads](https://img.shields.io/github/downloads/aHuddini/RecompNite/total?label=downloads&color=brightgreen) ![Latest Release Downloads](https://img.shields.io/github/downloads/aHuddini/RecompNite/latest/total?label=latest%20release&color=blue) ![Playnite SDK](https://img.shields.io/badge/Playnite%20SDK-6.16.0-purple) ![License](https://img.shields.io/badge/license-MIT-green)

<p align="center">
  <img src="branding/RecompNite-preview.png" alt="RecompNite" width="420">
</p>

A catalog viewer for PC recomp and decomp game projects, inside Playnite: Unleashed Recompiled, OpenGOAL, OpenTricky and about 1,500 more. Browse the catalog, see what each project needs, and follow new releases. When you want to play one, add it to your Playnite library and install its port on your PC.

You need your own copy of each original game. RecompNite never downloads, hosts or looks for game files. When a port needs one, it asks you where yours is.

RecompNite was built with [Cursor](https://cursor.com) and [Claude](https://claude.ai).

<p align="center">
  <img src="docs/screenshots/browse.jpg" alt="The Recomps view in Playnite's sidebar">
</p>

## What's New in 0.4.0

- New games added: a section and a filter for the games listed this month.
- Community Discovered: ports suggested by players that RecompLauncher doesn't list. Nobody has scanned these, so check them yourself before installing.
- RecompHaven's grades on the ports it lists.
- Open RecompLauncher from Playnite's third-party clients or Extensions menu, in Big Picture mode from fullscreen.
- Nine ports that were missing, such as Longshot, Hookshot and Triforce.
- Use RecompNite's artwork and details on a game you already had.
- Fix attempt: cancelling an install from the Recomps view should no longer leave the game in your library.
- Fix attempt: Updates for your games should only list games in your library.
- Fix attempt: release notes should no longer show raw HTML.
- Fix attempt: a game's RecompLauncher link should open that game's page.
- Fix attempt: ports hosted on GitLab should now install.

### 0.3.0

- Games installed with RecompLauncher launch through it, and their play time syncs into Playnite.

## Why use it

- Every recomp and decomp port in the launcher you already use, with no GitHub release pages to dig through.
- Install, play and update ports like any other game, with your saves backed up.
- A quick view of the recomp catalog, to keep track of what to play in couch gaming sessions.

## Install

1. Download the `.pext` from [Releases](https://github.com/aHuddini/RecompNite/releases).
2. Drop it on Playnite and restart.
3. Open **Recomps** in the desktop sidebar.

## How it works

The Recomps view lists every port RecompLauncher tracks. Your installed games come first, then new games, curated picks, community discoveries, updates for games you own, recent releases, everything, and a shelf per platform. Search and the filters narrow all of it.

Pick a game to see screenshots, what it needs, and each port's releases. **Add to library** puts it in Playnite with its cover and description. **Install** downloads the recommended port, checks it and unpacks it. Community Discovered ports are marked **Unscanned** and ask you first. After that you play and update it like any other Playnite game, and updates keep your saves.

Saves are backed up after every session and before updates or uninstalls. Restore them from the game's menu. If a game has more than one port, **Choose project…** in the same menu switches between them.

A game joins your Playnite library only when you add or install it. To add every game at once, turn on *Add every game RecompLauncher lists to my library* in the add-on's settings.

## Screenshots

New releases for the games in your library:

![Updates for your games](docs/screenshots/updates.jpg)

Pick a game for its details. About has screenshots and the game's story; Port has every port, its releases, labels and what you need to play it:

<table>
  <tr>
    <td><img src="docs/screenshots/about.jpg" alt="About tab"></td>
    <td><img src="docs/screenshots/port.jpg" alt="Port tab"></td>
  </tr>
</table>

## Labels

| Label | Meaning |
|---|---|
| AI | What the port's authors say AI was used for. "AI: not stated" doesn't mean none was. |
| Scan | "red" means the malware scan flagged the download, and you'll be asked before it installs. "not clear" means no clear result. |
| Multiplayer | Online, Local, or both, when the port says so. |
| Rating | Complete, Great, Playable or Rough, plus the players' score when RecompLauncher has one. |

## Known limits

- `.7z` downloads haven't been tested on real files.
- Extra discs and keys that some ports ask for aren't supported yet.

## Planned

- Projects from sources beyond RecompLauncher.
- A fullscreen catalog viewer that works with a controller.

## Data sources and licensing

RecompNite is a front end. Almost everything it shows comes from somewhere else, and each source keeps its own terms.

| What | Comes from | Terms |
|---|---|---|
| RecompNite's code | This repo | MIT, see [LICENSE](LICENSE) |
| The catalog: games, ports, ratings, labels, platform strips | [RecompLauncher](https://recomplauncher.com) ([GitHub](https://github.com/elripalda/RecompLauncher)), read from its site. Each release carries a copy so a first start works offline. | RecompLauncher's. Not covered by this repo's license. RecompLauncher's code is GPL-3.0. |
| Game descriptions and screenshots | IGDB, through RecompLauncher's catalog and Playnite's metadata service | IGDB's |
| Ports | Each port's own releases (GitHub, GitLab or the project's server), downloaded when you install | Each port's own license |
| Game files | Nowhere. RecompNite never downloads, hosts or looks for them. | |

Console and game names belong to their owners. RecompNite isn't affiliated with RecompLauncher, IGDB, any port, or any console maker. If you run one of these sources and want something changed, [open an issue](https://github.com/aHuddini/RecompNite/issues).

Thanks to the RecompLauncher team for the catalog, and to every port's authors.
