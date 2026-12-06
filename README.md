# RecompNite

<p align="center">
  <img src="branding/RecompNite-preview.png" alt="RecompNite" width="420">
</p>

A Playnite library add-on for recompiled and decompiled game ports (Zelda 64: Recompiled, Ship of Harkinian, OpenTricky and more). Each game appears in your library once, with the facts you need before installing, and RecompNite installs, launches and updates the port for you.

**You need your own copy of the original game.** RecompNite never provides, downloads or looks for game files. When a port needs one, it asks you to point at yours.

## How it works

1. **Browse:** open **Recomps** in Playnite's sidebar. Every port RecompLauncher lists, by platform, with screenshots and what you need to know.
2. **Add to library:** one click. The game joins your Playnite library with its cover, description and an R badge.
3. **Install:** one click. RecompNite picks the recommended port, then downloads, checks and unpacks it. No hunting through GitHub releases or unzipping by hand.
4. **Play:** like any other Playnite game. Updates are one click too, and your saves are kept.

## Games

- **RecompNite's picks** are shown first, marked Curated.
- **The full RecompLauncher list** is opt-in (Settings, "Also show every game RecompLauncher lists") and labelled RecompLauncher.
- Each game has a recommended project with the reason; "Choose project…" in the game menu shows every project with its status, rating, stars and last release.

## Labels

- **AI:** says what AI was used for (hover for who said so); "AI: not stated" never means "no AI".
- **Scan:** "Scan: red" means the malware scan flagged the download (you must confirm to install it); "Scan: not clear" means no clear result.
- **Multiplayer:** Online, Local, Online + Local, or a plain "Multiplayer" when the port only says multiplayer or co-op; no label when there is none or it is not stated.
- **Rating:** RecompNite's verdict (Complete, Great, Playable, Rough) and the players' percentage when RecompLauncher states one.

## Playing

- **Install:** pick a project, RecompNite downloads, checks and unpacks it.
- **Play:** launches the port the way its developer describes, asking once for your game file if needed.
- **Update:** a notification says when a new release is out; one menu click updates and keeps your saves.
- **Saves:** backed up after every session when RecompNite knows where the saves are (otherwise "Set save folder…" in the game menu), and before updates or uninstalls; restore from the game menu.

## Install the add-on

1. Download `RecompNite-0_1_0.pext` from the releases page.
2. Double-click it, or drop it on Playnite, and restart Playnite.
3. Games appear on their own; open Settings, Add-ons, Libraries, RecompNite to add the full list.

## What's New in 0.1.0

- Recomp and decomp ports as one Playnite library entry per game.
- RecompNite's picks first, RecompLauncher's full list on request.
- The library updates itself at every start, or as often as you choose.
- Games show on first start, even offline.
- AI, malware-scan, multiplayer and rating labels.
- A small R on every RecompNite game's icon.
- Install, play, update and uninstall from Playnite.
- Save backups and restore.
- A Recomps view in the desktop sidebar to browse and install every port.

## Known limits

- `.7z` downloads are untested on real files.
- Extra discs and keys some ports ask for are not supported yet.

Catalog data from RecompLauncher (recomplauncher.com)
