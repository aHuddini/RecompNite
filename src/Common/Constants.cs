using System;

namespace RecompNite.Common
{
    public static class Constants
    {
        #region Urls

        public const string CatalogUrl = "https://recomplauncher.com/pc-catalog.json";
        // a daily copy kept by this repo's catalog-mirror workflow; asked only when RecompLauncher cannot answer
        public const string CatalogMirrorUrl = "https://raw.githubusercontent.com/aHuddini/RecompNite/catalog-mirror/pc-catalog.json";
        // RecompHaven's whole list, a script around one JSON array; the mirror keeps a daily copy as for the catalog
        public const string RecompHavenUrl = "https://recomphaven.com/data/recomps.js";
        public const string RecompHavenMirrorUrl = "https://raw.githubusercontent.com/aHuddini/RecompNite/catalog-mirror/recomps.js";
        public const string CuratedUrl = "https://raw.githubusercontent.com/aHuddini/RecompNite/main/catalog/curated.json";
        public const string GitHubApiBase = "https://api.github.com";

        #endregion

        #region Network

        public static readonly TimeSpan CacheMaxAge = TimeSpan.FromHours(6);

        #endregion

        #region Catalog

        // how far a chain of renamed projects (the catalog's replaced map) is followed
        public const int MaxReplacedHops = 5;

        #endregion

        #region Folders

        // beside RecompNite.dll in the add-on: curated.json and the catalog snapshot taken when the add-on was packaged
        public const string BundledFolder = "catalog";
        public const string BundledCatalogFile = "pc-catalog.json";
        public const string BundledCuratedFile = "curated.json";
        public const string BundledHavenFile = "recomps.js";
        // tile-size covers: the curated games' inside BundledFolder, the rest in the add-on's data folder as seen
        public const string ThumbnailFolder = "thumbs";
        // inside BundledFolder: RecompNite's own case-top strips, <origin>.png, for platforms the catalog has none for
        public const string StripsFolder = "strips";
        // in the add-on's data folder: which Recomps view sections the player closed or opened
        // versioned: choices saved under earlier defaults would hide today's (Curated and All games open, the platforms
        // closed), so a new default means a new file
        public const string SectionsFile = "sections-v3.json";

        // under the install root, beside the projects: <root>\_saves\<appId>\<timestamp>; so no project may use this name
        public const string SavesFolder = "_saves";
        // inside a project's folder: the files an update replaced, one folder per old version
        public const string BackupFolder = ".recompnite-backup";
        // RecompLauncher's data folder, in AppData\Roaming, and the file listing what it installed
        public const string LauncherDataFolder = "com.recomplauncher.app";
        public const string LauncherLibraryFile = "library.json";
        // under HKEY_CURRENT_USER; RecompLauncher writes its link's command there on every start, a portable copy too
        public const string LauncherLinkCommandKey = @"Software\Classes\recomplauncher\shell\open\command";
        // its per-user install, in AppData\Local, for when the link is not registered
        public const string LauncherInstallFolder = "RecompLauncher";
        public const string LauncherProgram = "RecompLauncher.exe";
        // what its own desktop and Steam shortcuts pass: it plays the game and stays open until the game closes
        public const string LauncherPlayArgument = "--play";
        // what its own Steam entry passes; a copy already open comes to the front and switches
        public const string LauncherBigPictureArgument = "--bigpicture";

        #endregion

        #region Sources

        public const string CuratedSourceName = "RecompNite";
        public const string FullListSourceName = "RecompLauncher";
        public const string HavenSourceName = "RecompHaven";
        public const string CommunitySourceName = CommunitySection;

        #endregion

        #region Text

        public const string DelistedLabel = "No longer listed";
        // the Playnite tag that marks a library game the catalog has dropped
        public const string DelistedTag = "RecompNite: " + DelistedLabel;

        // the Recomps view's section headings
        public const string InstalledSection = "Installed";
        public const string NewSection = "New games added";
        public const string CuratedSection = "Curated";
        public const string CommunitySection = "Community Discovered";
        public const string YoursSection = "Updates for your games";
        public const string RecentSection = "Recently updated";
        public const string AllGamesSection = "All games";

        // a community port neither RecompLauncher nor RecompHaven lists
        public const string UnscannedLabel = "Unscanned";
        public const string UnscannedWarning = "Not scanned or tested by RecompNite. Check the project yourself before installing.";

        // the Recomps view's credit links
        public const string RecompLauncherSite = "https://recomplauncher.com";
        public const string RecompLauncherRepo = "https://github.com/elripalda/RecompLauncher";
        public const string RecompHavenSite = "https://recomphaven.com";
        // the pinned issue that collects port and source suggestions, and the add-on bug form (the version goes after it)
        public const string SuggestionsUrl = "https://github.com/aHuddini/RecompNite/issues/1";
        public const string BugReportUrl = "https://github.com/aHuddini/RecompNite/issues/new?template=bug.yml&version=";

        public const string Attribution = "Catalog data from RecompLauncher (recomplauncher.com); grades from RecompHaven (recomphaven.com)";

        #endregion
    }
}
