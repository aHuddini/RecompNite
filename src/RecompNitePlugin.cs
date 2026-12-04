using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Library;
using RecompNite.Net;
using RecompNite.Settings;

namespace RecompNite
{
    public class RecompNitePlugin : LibraryPlugin
    {
        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly RecompNiteSettingsViewModel _settingsViewModel;
        private readonly CatalogService _catalog;
        private readonly InstallStore _installs;

        public override Guid Id { get; } = Guid.Parse("6fd4556b-d593-4b98-b932-c8c149fcb888");

        public override string Name => "RecompNite";

        public RecompNitePlugin(IPlayniteAPI api) : base(api)
        {
            Properties = new LibraryPluginProperties { HasSettings = true };

            var dataPath = GetPluginUserDataPath();
            var version = typeof(RecompNitePlugin).Assembly.GetName().Version.ToString(3);
            var fetcher = new CachedFetcher(Path.Combine(dataPath, "cache"), new HttpClientHandler(), () => DateTime.UtcNow, "RecompNite/" + version);
            var bundled = Path.Combine(Path.GetDirectoryName(typeof(RecompNitePlugin).Assembly.Location), "catalog", "curated.json");
            _catalog = new CatalogService(fetcher, bundled);
            _installs = OpenInstallStore(dataPath);

            _settingsViewModel = new RecompNiteSettingsViewModel(
                () => LoadPluginSettings<RecompNiteSettings>(),
                s => SavePluginSettings(s),
                () => PlayniteApi.Dialogs.SelectFolder(),
                RefreshCatalogAsync);
        }

        public override ISettings GetSettings(bool firstRunSettings) => _settingsViewModel;

        public override UserControl GetSettingsView(bool firstRunSettings) => new RecompNiteSettingsView();

        public override IEnumerable<GameMetadata> GetGames(LibraryGetGamesArgs args)
        {
            var games = new List<GameMetadata>();
            RlCatalog catalog;
            Curated.CuratedList curated;
            try
            {
                (catalog, curated) = _catalog.LoadAsync(false, args.CancelToken).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not load the catalog.");
                return games;
            }

            // without a catalog nothing can be said about what is listed, so nothing is added and nothing is removed
            if (catalog == null)
            {
                _logger.Warn("The catalog is not available; the library is left as it is.");
                return games;
            }

            var entries = LibraryBuilder.Build(catalog, curated, _settingsViewModel.Settings.IncludeFullList);
            var unmapped = new SortedSet<string>();
            foreach (var entry in entries)
            {
                try
                {
                    var project = ProjectFor(entry, out var record);
                    var meta = GameMetadataMapper.Map(entry, project, record);
                    if (meta.Platforms == null || meta.Platforms.Count == 0) unmapped.Add(entry.Origin ?? "(none)");
                    games.Add(meta);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Could not map " + entry.GameId + "; skipped.");
                }
            }

            if (unmapped.Count > 0) _logger.Warn("No Playnite platform for origin(s): " + string.Join(", ", unmapped));
            RemoveUnlisted(new HashSet<string>(games.Select(g => g.GameId)));
            return games;
        }

        // the project the player chose, else the installed one, else the recommended one
        private RlApp ProjectFor(LibraryEntry entry, out InstallRecord record)
        {
            var chosen = entry.Projects.FirstOrDefault(p => p.Id == _installs.SelectedProject(entry.GameId))
                ?? entry.Projects.FirstOrDefault(p => _installs.Get(p.Id) != null)
                ?? entry.Projects.FirstOrDefault(p => p.Id == entry.DefaultProjectId)
                ?? entry.Projects[0];
            record = _installs.Get(chosen.Id);
            return chosen;
        }

        // an installed game is the player's; only games that were never installed go
        private void RemoveUnlisted(HashSet<string> produced)
        {
            var stale = PlayniteApi.Database.Games
                .Where(g => g.PluginId == Id && !g.IsInstalled && !produced.Contains(g.GameId))
                .ToList();
            if (stale.Count == 0) return;
            _logger.Info("Removing " + stale.Count + " game(s) that are no longer listed.");
            PlayniteApi.Database.Games.Remove(stale);
        }

        private async Task<string> RefreshCatalogAsync()
        {
            var (catalog, curated) = await _catalog.LoadAsync(true, CancellationToken.None).ConfigureAwait(false);
            if (catalog == null) return "Could not reach RecompLauncher. The saved copy stays in use.";
            var count = LibraryBuilder.Build(catalog, curated, true).Count;
            return "Catalog refreshed: " + count + " games. Update the library to see changes.";
        }

        // a damaged data folder must not stop Playnite from loading the add-on
        private static InstallStore OpenInstallStore(string dataPath)
        {
            var file = Path.Combine(dataPath, "installs.json");
            for (var attempt = 0; attempt < 2; attempt++)
            {
                try { return new InstallStore(file); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    _logger.Error(ex, "Could not open " + file + (attempt == 0 ? "; trying once more." : "."));
                }
            }

            var fallback = Path.Combine(dataPath, "installs-" + Guid.NewGuid().ToString("N") + ".json");
            try { return new InstallStore(fallback); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _logger.Error(ex, "Could not open " + fallback + "; install records will not be kept this session.");
                return new InstallStore(Path.Combine(Path.GetTempPath(), "RecompNite-installs-" + Guid.NewGuid().ToString("N") + ".json"));
            }
        }
    }
}
