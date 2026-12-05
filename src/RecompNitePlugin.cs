using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Library;
using RecompNite.Net;
using RecompNite.Playnite;
using RecompNite.Settings;
using RecompNite.UI;

namespace RecompNite
{
    public class RecompNitePlugin : LibraryPlugin
    {
        // Tuning
        // a tick exactly one cache lifetime after the last fetch would find the cache a moment short of expired and do nothing
        private static readonly TimeSpan CheckMargin = TimeSpan.FromMinutes(5);

        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly RecompNiteSettingsViewModel _settingsViewModel;
        private readonly CatalogService _catalog;
        private readonly InstallStore _installs;
        private readonly PortHost _host;
        private readonly UpdateActions _updates;
        private readonly CancellationTokenSource _stopping = new CancellationTokenSource();
        // app id -> the tag already announced this session, so a dismissed notification is not raised again every check
        private readonly ConcurrentDictionary<string, string> _announced = new ConcurrentDictionary<string, string>();
        private DispatcherTimer _updateTimer;
        private int _checking;
        // every entry of the last library update, full list included, by game id
        private volatile Dictionary<string, LibraryEntry> _entries;

        public override Guid Id { get; } = Guid.Parse("6fd4556b-d593-4b98-b932-c8c149fcb888");

        public override string Name => "RecompNite";

        public RecompNitePlugin(IPlayniteAPI api) : base(api)
        {
            Properties = new LibraryPluginProperties { HasSettings = true };

            var dataPath = GetPluginUserDataPath();
            var version = typeof(RecompNitePlugin).Assembly.GetName().Version.ToString(3);
            var userAgent = "RecompNite/" + version;
            var fetcher = new CachedFetcher(Path.Combine(dataPath, "cache"), new HttpClientHandler(), () => DateTime.UtcNow, userAgent);
            var bundled = Path.Combine(Path.GetDirectoryName(typeof(RecompNitePlugin).Assembly.Location), "catalog", "curated.json");
            _catalog = new CatalogService(fetcher, bundled);
            _installs = OpenInstallStore(dataPath);
            // no automatic decompression: the download's length check compares the bytes received with Content-Length
            var installer = new PortInstaller(new GitHubReleasesClient(fetcher),
                new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None },
                Path.Combine(Path.GetTempPath(), "RecompNite"), userAgent);

            _settingsViewModel = new RecompNiteSettingsViewModel(
                () => LoadPluginSettings<RecompNiteSettings>(),
                s => SavePluginSettings(s),
                () => PlayniteApi.Dialogs.SelectFolder(),
                RefreshCatalogAsync);

            _host = new PortHost
            {
                Dialogs = api.Dialogs,
                Installs = _installs,
                Installer = installer,
                InstallRoot = () => _settingsViewModel.Settings.InstallRoot,
                FindEntry = FindEntry,
                CurrentProject = e => ProjectFor(e, out _),
                PeekEntry = PeekEntry,
                Notify = text => PlayniteApi.Notifications.Add(new NotificationMessage("RecompNite-" + Guid.NewGuid(), text, NotificationType.Info)),
                NotifyError = text => PlayniteApi.Notifications.Add(new NotificationMessage("RecompNite-" + Guid.NewGuid(), text, NotificationType.Error)),
                ClearUpdateNotice = appId => SaveActions.OnUi(() =>
                {
                    _announced.TryRemove(appId, out _);
                    PlayniteApi.Notifications.Remove(UpdateNoticeId(appId));
                }),
                UninstallCancelled = ClearUninstalling,
                MarkInstalled = (id, record) =>
                {
                    var game = PlayniteApi.Database.Games.Get(id);
                    if (game != null) SetInstalled(game, record);
                }
            };
            _host.Saves = new SaveActions(_host);
            _updates = new UpdateActions(_host);
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            _updateTimer = new DispatcherTimer { Interval = Common.Constants.CacheMaxAge + CheckMargin };
            _updateTimer.Tick += (s, e) => StartUpdateCheck();
            _updateTimer.Start();
            StartUpdateCheck();
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            _updateTimer?.Stop();
            _stopping.Cancel();
        }

        private static string UpdateNoticeId(string appId) => "recompnite-update-" + appId;

        private void StartUpdateCheck() => Task.Run(CheckForUpdatesAsync);

        // Tells the player about newer releases of installed ports. It uses the 6 hour GitHub cache and never shows an error:
        // being offline or rate limited just means no notification this time.
        private async Task CheckForUpdatesAsync()
        {
            if (Interlocked.Exchange(ref _checking, 1) == 1) return;
            try
            {
                var records = _installs.All().Where(r => r.Folder != null).ToList();
                if (records.Count == 0) return;
                var ct = _stopping.Token;
                var entries = _entries ?? await LoadEntriesAsync(ct).ConfigureAwait(false);
                if (entries == null) return;

                var projects = new Dictionary<string, (LibraryEntry Entry, RlApp App)>();
                foreach (var entry in entries.Values)
                    foreach (var app in entry.Projects)
                        if (!projects.ContainsKey(app.Id)) projects[app.Id] = (entry, app);

                var pending = await UpdateService.CheckAsync(
                    records.Where(r => projects.ContainsKey(r.AppId)).Select(r => (r, projects[r.AppId].App)).ToList(),
                    async repo => GitHubReleasesClient.Latest(await _host.Installer.GitHub.GetReleasesAsync(repo, false, ct).ConfigureAwait(false)),
                    (text, ex) => _logger.Warn(ex, text)).ConfigureAwait(false);

                foreach (var update in pending)
                {
                    if (_announced.TryGetValue(update.App.Id, out var tag) && tag == update.Latest.TagName) continue;
                    var entry = projects[update.App.Id].Entry;
                    var game = PlayniteApi.Database.Games.FirstOrDefault(g => g.PluginId == Id && g.GameId == entry.GameId);
                    if (game == null) continue;
                    _announced[update.App.Id] = update.Latest.TagName;
                    var appId = update.App.Id;
                    var app = update.App;
                    SaveActions.OnUi(() =>
                    {
                        PlayniteApi.Notifications.Remove(UpdateNoticeId(appId));
                        PlayniteApi.Notifications.Add(new NotificationMessage(UpdateNoticeId(appId),
                            UpdateService.NotificationText(game.Name, update.Record, update.Latest), NotificationType.Info,
                            () => Guarded(game, (g, e) => _updates.Update(g, e, app))));
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "The update check did not finish.");
            }
            finally
            {
                Volatile.Write(ref _checking, 0);
            }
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

            FollowRenames(catalog);
            var includeFull = _settingsViewModel.Settings.IncludeFullList;
            var entries = LibraryBuilder.Build(catalog, curated, includeFull);
            var full = includeFull ? entries : LibraryBuilder.Build(catalog, curated, true);
            var fullIds = full.Select(e => e.GameId);
            _entries = full.GroupBy(e => e.GameId).ToDictionary(g => g.Key, g => g.First());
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

        public override IEnumerable<InstallController> GetInstallActions(GetInstallActionsArgs args)
        {
            if (args.Game.PluginId == Id) yield return new RecompNiteInstallController(args.Game, _host, HasDelistedTag(args.Game));
        }

        public override IEnumerable<PlayController> GetPlayActions(GetPlayActionsArgs args)
        {
            if (args.Game.PluginId == Id) yield return new RecompNitePlayController(args.Game, _host);
        }

        public override IEnumerable<UninstallController> GetUninstallActions(GetUninstallActionsArgs args)
        {
            if (args.Game.PluginId == Id) yield return new RecompNiteUninstallController(args.Game, _host);
        }

        public override IEnumerable<GameMenuItem> GetGameMenuItems(GetGameMenuItemsArgs args)
        {
            if (args.Games.Count != 1 || args.Games[0].PluginId != Id) yield break;
            var game = args.Games[0];
            yield return new GameMenuItem { MenuSection = Name, Description = "Choose project…", Action = _ => Guarded(game, ChooseProject) };
            if (game.IsInstalled && _host.Saves.Selected(game.GameId) != null)
                yield return new GameMenuItem { MenuSection = Name, Description = "Update", Action = menu => Guarded(game, (g, e) => _updates.Update(g, e, ProjectFor(e, out _))) };
            yield return new GameMenuItem { MenuSection = Name, Description = "Release history", Action = menu => Guarded(game, (g, e) => _updates.ShowHistory(g, e, ProjectFor(e, out _), HasDelistedTag(g))) };
            if (!game.IsInstalled)
                yield return new GameMenuItem { MenuSection = Name, Description = "Locate existing install…", Action = _ => Guarded(game, LocateInstall) };
            // only once there is a game file to change; the first Play asks for it
            var selected = _installs.SelectedProject(game.GameId);
            if (game.IsInstalled && selected != null && !string.IsNullOrEmpty(_installs.Get(selected)?.GameFilePath))
                yield return new GameMenuItem { MenuSection = Name, Description = "Change game file…", Action = _ => Guarded(game, ChangeGameFile) };

            var record = game.IsInstalled ? _host.Saves.Selected(game.GameId) : null;
            if (record == null) yield break;
            // asking the catalog here could load it while the menu opens, so until it is loaded the items just show; a game it no longer lists has no catalog location
            var known = _entries == null || _host.Saves.Of(game.GameId, record, true).Known;
            if (known)
            {
                yield return new GameMenuItem { MenuSection = Name, Description = "Back up saves now", Action = _ => _host.Saves.BackUpNow(game) };
                yield return new GameMenuItem { MenuSection = Name, Description = "Restore saves…", Action = _ => _host.Saves.RestoreChoice(game) };
            }
            else
            {
                // no action: Playnite adds the item without a click handler
                yield return new GameMenuItem { MenuSection = Name, Description = "Save location unknown" };
            }
            if (!known || record.SaveFolder != null)
                yield return new GameMenuItem { MenuSection = Name, Description = "Set save folder…", Action = _ => _host.Saves.ChooseFolder(game) };
        }

        public override void OnGameStopped(OnGameStoppedEventArgs args)
        {
            if (args.Game.PluginId == Id) _host.Saves.AfterSession(args.Game);
        }

        private void Guarded(Game game, Action<Game, LibraryEntry> action)
        {
            try
            {
                var entry = FindEntry(game.GameId);
                if (entry == null) PlayniteApi.Dialogs.ShowErrorMessage("RecompNite cannot find " + game.Name + " in the catalog right now.", game.Name);
                else action(PlayniteApi.Database.Games.Get(game.Id) ?? game, entry);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Game menu action for " + game.GameId + " failed.");
                PlayniteApi.Dialogs.ShowErrorMessage(ex.Message, game.Name);
            }
        }

        // Play and the library entry follow the selected project; an installed game offers to install the new one alongside
        private void ChooseProject(Game game, LibraryEntry entry)
        {
            var current = ProjectFor(entry, out _);
            var app = ProjectPickerWindow.Pick(PlayniteApi.Dialogs, game.Name, entry, current, _installs.Get, HasDelistedTag(game), "Choose");
            if (app == null || app.Id == current.Id) return;

            var record = _installs.Get(app.Id);
            if (game.IsInstalled && record == null)
            {
                if (PlayniteApi.Dialogs.ShowMessage("Install " + RecompNiteInstallController.ProjectName(app) + " alongside " + RecompNiteInstallController.ProjectName(current) + "?", game.Name,
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                record = RecompNiteInstallController.InstallProject(_host, entry, app, game.Name);
                if (record == null) return;
            }

            _installs.SelectProject(game.GameId, app.Id);
            SetInstalled(game, record);
        }

        private void ChangeGameFile(Game game, LibraryEntry entry) =>
            RecompNitePlayController.ChangeGameFile(_host, game.Name, ProjectFor(entry, out _));

        private void LocateInstall(Game game, LibraryEntry entry)
        {
            var app = ProjectFor(entry, out _);
            var record = RecompNiteInstallController.Locate(_host, entry, app, game.Name);
            if (record == null) return;
            _installs.SelectProject(game.GameId, app.Id);
            SetInstalled(game, record);
        }

        private void SetInstalled(Game game, InstallRecord record)
        {
            game.IsInstalled = record != null;
            game.InstallDirectory = record?.Folder;
            PlayniteApi.Database.Games.Update(game);
        }

        private void ClearUninstalling(Guid id)
        {
            var game = PlayniteApi.Database.Games.Get(id);
            if (game == null) return;
            game.IsUninstalling = false;
            PlayniteApi.Database.Games.Update(game);
        }

        // the last library update's entries; loaded on demand when there has been none this session
        private LibraryEntry FindEntry(string gameId)
        {
            var entries = _entries;
            if (entries == null)
            {
                PlayniteApi.Dialogs.ActivateGlobalProgress(async a => await LoadEntriesAsync(a.CancelToken).ConfigureAwait(false),
                    new GlobalProgressOptions("Loading the catalog…", false));
                entries = _entries;
            }
            return entries != null && entries.TryGetValue(gameId, out var entry) ? entry : null;
        }

        // null when there is no catalog at all
        private async Task<Dictionary<string, LibraryEntry>> LoadEntriesAsync(CancellationToken ct)
        {
            var (catalog, curated) = await _catalog.LoadAsync(false, ct).ConfigureAwait(false);
            if (catalog == null) return null;
            FollowRenames(catalog);
            var entries = LibraryBuilder.Build(catalog, curated, true).GroupBy(e => e.GameId).ToDictionary(g => g.Key, g => g.First());
            _entries = entries;
            return entries;
        }

        // a project the catalog renamed keeps its install record, its selection and its save backups (never deleted, only moved)
        private void FollowRenames(RlCatalog catalog)
        {
            IReadOnlyList<KeyValuePair<string, string>> moved;
            try { moved = _installs.FollowRenames(catalog.Replaced); }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not follow the catalog's renamed projects.");
                return;
            }

            var root = _settingsViewModel.Settings.InstallRoot;
            foreach (var pair in moved)
            {
                _logger.Info("Project " + pair.Key + " is now " + pair.Value + "; its install record follows it.");
                if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) continue;
                var saves = Path.Combine(root, Common.Constants.SavesFolder);
                try
                {
                    if (!Saves.SaveBackupService.MoveBackups(saves, pair.Key, pair.Value) && Directory.Exists(Path.Combine(saves, pair.Key)))
                        _logger.Warn("The save backups of " + pair.Key + " stay under that name: " + pair.Value + " already has backups.");
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Could not move the save backups of " + pair.Key + " to " + pair.Value + ".");
                }
            }
        }

        // like FindEntry, without loading anything
        private LibraryEntry PeekEntry(string gameId)
        {
            var entries = _entries;
            return entries != null && entries.TryGetValue(gameId, out var entry) ? entry : null;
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
