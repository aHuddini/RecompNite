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

            var includeFull = _settingsViewModel.Settings.IncludeFullList;
            var entries = LibraryBuilder.Build(catalog, curated, includeFull);
            var fullIds = includeFull ? entries.Select(e => e.GameId) : LibraryBuilder.Build(catalog, curated, true).Select(e => e.GameId);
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
            SyncExisting(new HashSet<string>(entries.Select(e => e.GameId)), new HashSet<string>(fullIds));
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

        // an installed game is never removed; a game the catalog dropped stays, tagged
        private void SyncExisting(ISet<string> current, ISet<string> full)
        {
            try
            {
                var db = PlayniteApi.Database;
                var mine = db.Games.Where(g => g.PluginId == Id).ToList();
                var plan = LibrarySync.Plan(mine.Select(g => (g.GameId, g.IsInstalled, HasDelistedTag(g))), current, full);

                var byId = mine.GroupBy(g => g.GameId).ToDictionary(g => g.Key, g => g.ToList());
                IEnumerable<Game> Of(IEnumerable<string> ids) => ids.SelectMany(id => byId[id]).ToList();

                var remove = Of(plan.Remove).ToList();
                if (remove.Count > 0)
                {
                    _logger.Info("Removing " + remove.Count + " game(s) the full list no longer adds.");
                    db.Games.Remove(remove);
                }

                var delisted = Of(plan.MarkDelisted).ToList();
                if (delisted.Count > 0)
                {
                    var tag = db.Tags.FirstOrDefault(t => t.Name == Common.Constants.DelistedTag) ?? db.Tags.Add(Common.Constants.DelistedTag);
                    foreach (var g in delisted)
                    {
                        if (g.TagIds == null) g.TagIds = new List<Guid>();
                        g.TagIds.Add(tag.Id);
                        db.Games.Update(g);
                    }
                }

                foreach (var g in Of(plan.Unmark))
                {
                    g.TagIds.RemoveAll(id => db.Tags.Get(id)?.Name == Common.Constants.DelistedTag);
                    db.Games.Update(g);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not update the games already in the library.");
            }
        }

        private static bool HasDelistedTag(Game g)
        {
            return g.Tags != null && g.Tags.Any(t => t.Name == Common.Constants.DelistedTag);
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
