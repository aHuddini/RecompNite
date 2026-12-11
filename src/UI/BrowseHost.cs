using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.UI
{
    // every game RecompNite knows, curated and full list, with the catalog's names for its origins
    public class BrowseCatalog
    {
        public IReadOnlyList<LibraryEntry> Entries { get; set; }
        public IReadOnlyDictionary<string, string> PlatformNames { get; set; }
        // each platform's case-top strip, by origin
        public IReadOnlyDictionary<string, PlatformLabel> Labels { get; set; }
    }

    // a RecompNite game in Playnite's library
    public struct LibraryGame
    {
        public Guid Id;
        public bool Installed;
        // Playnite's own Favorite and UserScore (0 to 100, null for none)
        public bool Favorite;
        public int? Score;
    }

    // what the Recomps view needs from the plugin, and nothing more
    public class BrowseHost
    {
        // the catalog, loaded when there is none yet; null when it cannot be read. Called off the UI thread.
        public Func<CancellationToken, Task<BrowseCatalog>> Load { get; set; }
        // RecompNite's games in the library now, by catalog game id
        public Func<IReadOnlyDictionary<string, LibraryGame>> Library { get; set; }
        // the project the game follows now
        public Func<LibraryEntry, RlApp> CurrentProject { get; set; }
        // the install record of a project, by app id; null when not installed
        public Func<string, InstallRecord> Installed { get; set; }
        // the newest release announced for a project, by app id; null when none
        public Func<string, string> UpdateTag { get; set; }
        // runs an action through Playnite; done when the action has been handed over (an install runs on after it)
        public Func<BrowseAction, LibraryEntry, Task> Run { get; set; }
        // Playnite's Favorite and UserScore on the game's library entry; a game not in the library is added first
        public Func<LibraryEntry, bool, Task> SetFavorite { get; set; }
        public Func<LibraryEntry, int?, Task> SetScore { get; set; }
        // like "Choose project…"; false when the player backed out
        public Func<LibraryEntry, RlApp, bool> ChooseProject { get; set; }
        // the full path of the cover Playnite keeps for a library game; null when it has none on disk
        public Func<Guid, string> LibraryCover { get; set; }
        // which grid sections the player opened or closed (section key to closed), kept between sessions
        public Func<IDictionary<string, bool>> LoadCollapsed { get; set; }
        public Action<IReadOnlyDictionary<string, bool>> SaveCollapsed { get; set; }
        // a port's README text from the cached fetcher, by its README's addresses in order; null when there is none
        public Func<IReadOnlyList<string>, CancellationToken, Task<string>> Readme { get; set; }
        // a game's screenshots on IGDB, by its IGDB id; throws when IGDB can't be reached and nothing is cached
        public Func<long, CancellationToken, Task<IReadOnlyList<RecompNite.Net.IgdbImage>>> Igdb { get; set; }
        // a port's GitHub releases, cached, by its repo; throws when GitHub can't be reached and nothing is cached
        public Func<string, CancellationToken, Task<IReadOnlyList<RecompNite.Net.GhRelease>>> Releases { get; set; }
        // the release history window of a port, from the releases already fetched
        public Action<LibraryEntry, RlApp, IReadOnlyList<RecompNite.Net.GhRelease>> ShowHistory { get; set; }
        // the time now, UTC: the clock "Recently updated" counts from
        public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;
        // RecompLauncher has play time on one of the entry's projects that Playnite has not counted yet
        public Func<LibraryEntry, bool> LauncherHasPlay { get; set; }
        // an https address in the default browser
        public Action<string> OpenUrl { get; set; }
        public TileImages Images { get; set; }
    }
}
