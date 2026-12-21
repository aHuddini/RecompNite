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
using Newtonsoft.Json;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Launch;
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
        // Playnite imports what GetGames returned after it returns, then raises OnLibraryUpdated; RecompNite's own sync stays out
        // of that stretch. The bound only matters if the event never comes.
        private static readonly TimeSpan PlayniteImportWindow = TimeSpan.FromMinutes(10);

        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly RecompNiteSettingsViewModel _settingsViewModel;
        private readonly CatalogService _catalog;
        private readonly InstallStore _installs;
        private readonly PortHost _host;
        private readonly UpdateActions _updates;
        private readonly LibraryMembership _membership;
        private readonly IconBadges _badges;
        // the image download cache the icon badges and the Recomps view share
        private readonly ImageFetcher _images;
        private readonly CancellationTokenSource _stopping = new CancellationTokenSource();
        // app id -> the tag already announced this session, so a dismissed notification is not raised again every check
        private readonly ConcurrentDictionary<string, string> _announced = new ConcurrentDictionary<string, string>();
        private DispatcherTimer _updateTimer;
        private DispatcherTimer _catalogTimer;
        private QuietFileWatch _launcherWatch;
        // RecompNite's sync and Playnite's GetGames both add games, so only one runs at a time
        private readonly SemaphoreSlim _libraryGate = new SemaphoreSlim(1, 1);
        private long _playniteImportUntilTicks;
        private int _startupSyncDone;
        private int _checking;
        // every entry of the last library update, full list included, by game id
        private volatile Dictionary<string, LibraryEntry> _entries;
        // the same entries in catalog order, for the Recomps view
        private volatile BrowseCatalog _browseCatalog;
        private readonly RecompsSidebar _sidebar;

        public override Guid Id { get; } = Guid.Parse("6fd4556b-d593-4b98-b932-c8c149fcb888");

        public override string Name => "RecompNite";

        public RecompNitePlugin(IPlayniteAPI api) : base(api)
        {
            Properties = new LibraryPluginProperties { HasSettings = true };

            var dataPath = GetPluginUserDataPath();
            var version = typeof(RecompNitePlugin).Assembly.GetName().Version.ToString(3);
            var userAgent = "RecompNite/" + version;
            // compressed replies: the catalog is about 3 MB gzipped against 11 MB plain
            var fetcher = new CachedFetcher(Path.Combine(dataPath, "cache"),
                new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate }, () => DateTime.UtcNow, userAgent);
            // Playnite's own IGDB backend, from its IGDB add-on's settings
            var igdb = new IgdbClient(fetcher, Igdb.ReadEndpoint(api.Paths.ConfigurationPath));
            var bundled = Path.Combine(Path.GetDirectoryName(typeof(RecompNitePlugin).Assembly.Location), Common.Constants.BundledFolder);
            _catalog = new CatalogService(fetcher, bundled, text => _logger.Info(text));
            _images = new ImageFetcher(Path.Combine(dataPath, "images"), new HttpClientHandler(), userAgent);
            _badges = new IconBadges(api.Database, dataPath, _images);
            _installs = OpenInstallStore(dataPath);
            // no automatic decompression: the download's length check compares the bytes received with Content-Length
            var installer = new PortInstaller(new GitHubReleasesClient(fetcher),
                new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None },
                Path.Combine(Path.GetTempPath(), "RecompNite"), userAgent);

            _settingsViewModel = new RecompNiteSettingsViewModel(
                () => LoadPluginSettings<RecompNiteSettings>(),
                s => SavePluginSettings(s),
                () => PlayniteApi.Dialogs.SelectFolder(),
                RefreshCatalogAsync,
                SettingsSaved) { LauncherFound = File.Exists(LauncherLibraryPath) };

            _host = new PortHost
            {
                Dialogs = api.Dialogs,
                Installs = _installs,
                Installer = installer,
                InstallRoot = () => _settingsViewModel.Settings.InstallRoot,
                AskInstallFolder = () => _settingsViewModel.Settings.AskInstallFolder,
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
                LauncherProgram = ViaLauncher.Find,
                MarkInstalled = (id, record) =>
                {
                    var game = PlayniteApi.Database.Games.Get(id);
                    if (game != null) SetInstalled(game, record);
                }
            };
            _host.Saves = new SaveActions(_host);
            _updates = new UpdateActions(_host);
            var exclusions = api.Database.ImportExclusions;
            _membership = new LibraryMembership(_installs)
            {
                Find = gameId => FindGame(gameId)?.Id,
                Import = entry =>
                {
                    var project = ProjectFor(entry, out var record);
                    return PlayniteApi.Database.ImportGame(GameMetadataMapper.Map(entry, project, record), this).Id;
                },
                Delete = id => PlayniteApi.Database.Games.Remove(id),
                Exclude = entry =>
                {
                    if (exclusions.Get(global::Playnite.ImportExclusionItem.GetId(entry.GameId, Id)) == null)
                        exclusions.Add(new global::Playnite.ImportExclusionItem(entry.GameId, entry.Name, Id, Name));
                },
                Include = gameId =>
                {
                    var id = global::Playnite.ImportExclusionItem.GetId(gameId, Id);
                    if (exclusions.Get(id) != null) exclusions.Remove(id);
                },
                SetFavorite = (id, on) => EditGame(id, g => g.Favorite = on),
                SetScore = (id, score) => EditGame(id, g => g.UserScore = score)
            };

            _sidebar = new RecompsSidebar(api, Id, new BrowseHost
            {
                Load = async ct => _browseCatalog ?? (await LoadEntriesAsync(ct).ConfigureAwait(false) == null ? null : _browseCatalog),
                Library = () => PlayniteApi.Database.Games.Where(g => g.PluginId == Id).GroupBy(g => g.GameId)
                    .ToDictionary(g => g.Key, g => new LibraryGame
                    {
                        Id = g.First().Id, Installed = g.Any(x => x.IsInstalled), Favorite = g.First().Favorite, Score = g.First().UserScore
                    }),
                CurrentProject = e => ProjectFor(e, out _),
                Installed = _installs.Get,
                UpdateTag = appId => _announced.TryGetValue(appId, out var tag) ? tag : null,
                Run = RunBrowseActionAsync,
                LauncherHasPlay = LauncherHasNewPlay,
                SetFavorite = (entry, on) => SetFromViewAsync(entry, () => _membership.Favorite(entry, on)),
                SetScore = (entry, score) => SetFromViewAsync(entry, () => _membership.Score(entry, score)),
                ChooseProject = ChooseProjectFromView,
                LibraryCover = LibraryCover,
                Readme = async (urls, ct) => (await fetcher.GetAsync(urls, Common.Constants.CacheMaxAge, false, ct).ConfigureAwait(false)).Body,
                Igdb = igdb.GetScreenshotsAsync,
                Releases = (repo, ct) => installer.GitHub.GetReleasesAsync(repo, false, ct),
                ShowHistory = (entry, app, releases) => ReleaseHistoryWindow.Show(PlayniteApi.Dialogs, entry.Name,
                    PillBuilder.For(entry, app, _installs.Get(app.Id), GitHubReleasesClient.Latest(releases)?.TagName), ReleaseRow.Build(releases)),
                OpenUrl = OpenInBrowser,
                LoadCollapsed = () => LoadSections(Path.Combine(dataPath, Common.Constants.SectionsFile)),
                SaveCollapsed = s => SaveSections(Path.Combine(dataPath, Common.Constants.SectionsFile), s),
                Images = new TileImages(_images, new Thumbnails(Path.Combine(dataPath, Common.Constants.ThumbnailFolder), Path.Combine(bundled, Common.Constants.ThumbnailFolder)))
            });
        }

        // the Recomps view's opened and closed sections; unreadable means every section as it starts
        private void OpenInBrowser(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException) { _logger.Warn(ex, "Could not open " + url); }
        }

        private static IDictionary<string, bool> LoadSections(string path)
        {
            try { return File.Exists(path) ? JsonConvert.DeserializeObject<Dictionary<string, bool>>(File.ReadAllText(path)) : null; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException) { return null; }
        }

        private static void SaveSections(string path, IReadOnlyDictionary<string, bool> sections)
        {
            try { Common.AtomicFile.WriteAllText(path, JsonConvert.SerializeObject(sections)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { _logger.Warn(ex, "Could not save " + path + "."); }
        }

        // Playnite's own copy of a library game's cover, when it keeps one on disk
        private string LibraryCover(Guid id)
        {
            var cover = PlayniteApi.Database.Games.Get(id)?.CoverImage;
            if (string.IsNullOrEmpty(cover) || cover.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
            return Path.IsPathRooted(cover) ? cover : PlayniteApi.Database.GetFullFilePath(cover);
        }

        // the Recomps view; Playnite has no sidebar in fullscreen mode
        public override IEnumerable<SidebarItem> GetSidebarItems()
        {
            if (PlayniteApi.ApplicationInfo.Mode == ApplicationMode.Desktop) yield return _sidebar.Item();
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            _updateTimer = new DispatcherTimer { Interval = Common.Constants.CacheMaxAge + CheckMargin };
            _updateTimer.Tick += (s, e) => StartUpdateCheck();
            _updateTimer.Start();
            ScheduleCatalogRefresh();
            // what RecompLauncher installs, removes or plays shows up as soon as it writes its library
            _launcherWatch = new QuietFileWatch(LauncherLibraryPath, () => Task.Run(SyncLauncher));
            // when Playnite updates the library on start, the startup sync waits for OnLibraryUpdated instead of racing it
            var syncNow = !PlayniteApi.ApplicationSettings.UpdateLibStartup;
            Task.Run(async () =>
            {
                if (syncNow) await StartupSyncAsync().ConfigureAwait(false);
                await CheckForUpdatesAsync().ConfigureAwait(false);
            });
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            _updateTimer?.Stop();
            _catalogTimer?.Stop();
            _launcherWatch?.Dispose();
            _stopping.Cancel();
        }

        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args)
        {
            Interlocked.Exchange(ref _playniteImportUntilTicks, 0);
            Task.Run(async () =>
            {
                await StartupSyncAsync().ConfigureAwait(false);
                SyncLauncher();
                await RunBadgesAsync().ConfigureAwait(false);
            });
        }

        // once per Playnite start: the catalog is fetched again (an unchanged one costs a not-modified reply) and the library follows it
        private async Task StartupSyncAsync()
        {
            if (Interlocked.Exchange(ref _startupSyncDone, 1) == 1) return;
            await SyncLibraryAsync(true).ConfigureAwait(false);
        }

        // every RecompNite game the catalog lists gets the R block on its icon once
        private async Task RunBadgesAsync()
        {
            var entries = _entries;
            if (entries == null) return;
            ApplyOriginBranding(entries);
            var games = new List<(Guid Id, string Icon, string Cover)>();
            try
            {
                foreach (var game in PlayniteApi.Database.Games.Where(g => g.PluginId == Id).ToList())
                {
                    if (!entries.TryGetValue(game.GameId, out var entry)) continue;
                    var project = ProjectFor(entry, out _);
                    games.Add((game.Id, GameMetadataMapper.IconUrl(entry, project), GameMetadataMapper.CoverUrl(entry, project)));
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not list the games whose icons need the RecompNite badge.");
                return;
            }
            await _badges.RunAsync(games, _stopping.Token).ConfigureAwait(false);
        }

        // Every RecompNite game: source "Recomp <console>", platforms [console, PC (Recomp)], the Recomp tag, and the source's
        // banner drawn once. Idempotent: a game already right is not updated. Only RecompNite's own games are touched.
        private void ApplyOriginBranding(Dictionary<string, LibraryEntry> entries)
        {
            var settings = _settingsViewModel.Settings;
            if (!settings.OriginBranding) return;
            try
            {
                var db = PlayniteApi.Database;
                var mine = db.Games.Where(g => g.PluginId == Id).ToList();
                var pc = db.Platforms.FirstOrDefault(p => p.Name == OriginBranding.PcPlatformName) ?? db.Platforms.Add(OriginBranding.PcPlatformName);
                var tag = db.Tags.FirstOrDefault(t => t.Name == OriginBranding.Tag) ?? db.Tags.Add(OriginBranding.Tag);
                var sources = new Dictionary<string, OriginPlatform>();
                var updated = 0;
                using (db.BufferedUpdate())
                {
                    foreach (var g in mine)
                    {
                        if (!entries.TryGetValue(g.GameId, out var entry)) continue;
                        var origin = OriginBranding.Resolve(entry.Origin);
                        if (origin == null) continue;
                        var platform = (origin.SpecId == null ? null : db.Platforms.FirstOrDefault(p => p.SpecificationId == origin.SpecId))
                            ?? db.Platforms.FirstOrDefault(p => string.Equals(p.Name, origin.Name, StringComparison.OrdinalIgnoreCase));
                        if (platform == null)
                        {
                            platform = new Platform(origin.Name) { SpecificationId = origin.SpecId };
                            db.Platforms.Add(platform);
                            _logger.Info("Origin: added platform " + origin.Name + ".");
                        }
                        var source = db.Sources.FirstOrDefault(x => x.Name == origin.SourceName) ?? db.Sources.Add(origin.SourceName);
                        sources[origin.SourceName] = origin;
                        var plan = OriginBranding.Plan(g.SourceId, g.PlatformIds, g.TagIds, source.Id, platform.Id, pc.Id, tag.Id);
                        if (!plan.Changed) continue;
                        g.SourceId = plan.SourceId;
                        g.PlatformIds = plan.PlatformIds;
                        g.TagIds = plan.TagIds;
                        db.Games.Update(g);
                        updated++;
                    }
                }
                _logger.Info("Origin: " + updated + " of " + mine.Count + " game(s) updated; sources: " + string.Join(", ", sources.Keys.OrderBy(k => k)) + ".");
                WriteBanners(sources.Values, settings);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not set the games' origin source, platforms and tag.");
            }
        }

        // both startup paths (RecompNite's sync and OnLibraryUpdated) reach here; one at a time, each reading the markers after the lock
        private readonly object _bannerLock = new object();

        private void WriteBanners(IEnumerable<OriginPlatform> origins, RecompNiteSettings settings)
        {
            lock (_bannerLock) WriteBannersLocked(origins, settings);
        }

        private void WriteBannersLocked(IEnumerable<OriginPlatform> origins, RecompNiteSettings settings)
        {
            var folders = new[] { settings.ThemeExtrasBannerFolder, string.IsNullOrWhiteSpace(settings.AnikiBannerFolder) ? AnikiFolder() : settings.AnikiBannerFolder }
                .Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (folders.Count == 0) return;
            var themes = ThemeDirs();
            // ThemeExtras' Banners folder (the parent of BySourceName) may hold a base banner the player supplied
            var overrides = new[] { settings.ThemeExtrasBannerFolder }.Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(f => Path.GetDirectoryName(f.TrimEnd('\\', '/'))).ToList();
            // banners drawn by an older style are drawn again once; the marker moves on only when no write failed
            var stale = folders.Where(f => BannerComposer.ReadStyle(f) < BannerComposer.StyleVersion).ToList();
            var failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var origin in origins)
            {
                foreach (var folder in folders)
                {
                    var target = Path.Combine(folder, OriginBranding.FileName(origin.SourceName));
                    try
                    {
                        if (File.Exists(target) && !settings.RegenerateBanners && !stale.Contains(folder)) continue;
                        var basePath = BannerComposer.FindBase(overrides, themes, origin);
                        if (basePath == null)
                        {
                            _logger.Info("Origin banner: no theme banner for " + origin.Name + "; " + target + " not drawn.");
                            break;
                        }
                        BannerComposer.Compose(basePath, ExtensionIcon(), target);
                        _logger.Info("Origin banner: wrote " + target + " from " + basePath + ".");
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "Origin banner: could not write " + target + ".");
                        failed.Add(folder);
                    }
                }
            }
            foreach (var folder in stale.Where(f => !failed.Contains(f)))
            {
                try
                {
                    BannerComposer.WriteStyle(folder);
                    _logger.Info("Origin banner: " + folder + " now at banner style " + BannerComposer.StyleVersion + ".");
                }
                catch (Exception ex) { _logger.Warn(ex, "Origin banner: could not record the banner style in " + folder + "."); }
            }
        }

        // icon.png beside the dll: the icon the sidebar shows, and the banners' badge
        private static string ExtensionIcon() => Path.Combine(Path.GetDirectoryName(typeof(RecompNitePlugin).Assembly.Location), "icon.png");

        // the active desktop theme first, then every other installed one
        private List<string> ThemeDirs()
        {
            var roots = new[] { PlayniteApi.Paths.ConfigurationPath, PlayniteApi.Paths.ApplicationPath }
                .Where(r => r != null).Select(r => Path.Combine(r, "Themes", "Desktop")).Where(Directory.Exists).Distinct().ToList();
            var all = roots.SelectMany(Directory.GetDirectories).ToList();
            string current = null;
            try
            {
                var config = Path.Combine(PlayniteApi.Paths.ConfigurationPath, "config.json");
                if (File.Exists(config)) current = (string)Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(config))["Theme"];
            }
            catch (Exception ex) { _logger.Warn(ex, "Origin banner: could not read the active theme."); }
            var active = current == null ? null : all.FirstOrDefault(d =>
                string.Equals(Path.GetFileName(d), current, StringComparison.OrdinalIgnoreCase)
                || (File.Exists(Path.Combine(d, "theme.yaml")) && File.ReadAllLines(Path.Combine(d, "theme.yaml"))
                    .Any(l => l.Trim().Equals("Id: " + current, StringComparison.OrdinalIgnoreCase))));
            return (active == null ? all : new[] { active }.Concat(all.Where(d => d != active))).ToList();
        }

        // AnikiHelper's CustomBannerAboveCoverFolder, from its settings in ExtensionsData; null when it has none
        private string AnikiFolder()
        {
            try
            {
                var data = Path.Combine(PlayniteApi.Paths.ExtensionsDataPath);
                if (!Directory.Exists(data)) return null;
                foreach (var dir in Directory.GetDirectories(data))
                {
                    var config = Path.Combine(dir, "config.json");
                    if (!File.Exists(config)) continue;
                    var text = File.ReadAllText(config);
                    if (!text.Contains("CustomBannerAboveCoverFolder")) continue;
                    var folder = (string)Newtonsoft.Json.Linq.JObject.Parse(text)["CustomBannerAboveCoverFolder"];
                    if (!string.IsNullOrWhiteSpace(folder)) return folder;
                }
            }
            catch (Exception ex) { _logger.Warn(ex, "Origin banner: could not read AnikiHelper's settings."); }
            return null;
        }

        // the player's refresh choice; on the UI thread, at start and after every settings save
        private void ScheduleCatalogRefresh()
        {
            _catalogTimer?.Stop();
            var interval = RecompNiteSettings.Interval(_settingsViewModel.Settings.CatalogRefresh);
            if (interval == null) return;
            if (_catalogTimer == null)
            {
                _catalogTimer = new DispatcherTimer();
                _catalogTimer.Tick += (s, e) => Task.Run(async () =>
                {
                    await SyncLibraryAsync(true).ConfigureAwait(false);
                    await CheckForUpdatesAsync().ConfigureAwait(false);
                });
            }
            _catalogTimer.Interval = interval.Value;
            _catalogTimer.Start();
        }

        private void SettingsSaved(RecompNiteSettings before, RecompNiteSettings after)
        {
            ScheduleCatalogRefresh();
            if (before != null && before.IncludeFullList != after.IncludeFullList) Task.Run(() => SyncLibraryAsync(false));
            else if (before != null && before.SyncRecompLauncher != after.SyncRecompLauncher) Task.Run(SyncLauncher);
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
                // RecompLauncher tells its own players about its updates
                var records = _installs.All().Where(r => r.Folder != null && !r.Launcher).ToList();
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
            try { _libraryGate.Wait(args.CancelToken); }
            catch (OperationCanceledException) { return new List<GameMetadata>(); }
            try
            {
                var built = BuildLibrary(false, args.CancelToken);
                if (built.Games == null) return new List<GameMetadata>();
                SyncExisting(built.Current, built.Full);
                Interlocked.Exchange(ref _playniteImportUntilTicks, (DateTime.UtcNow + PlayniteImportWindow).Ticks);
                return built.Games;
            }
            finally
            {
                _libraryGate.Release();
            }
        }

        // Games is null when there is no catalog: then nothing can be said about what is listed, so nothing is added or removed
        private (List<GameMetadata> Games, HashSet<string> Current, HashSet<string> Full) BuildLibrary(bool force, CancellationToken ct)
        {
            RlCatalog catalog;
            Curated.CuratedList curated;
            try
            {
                (catalog, curated) = _catalog.LoadAsync(force, ct).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not load the catalog.");
                return (null, null, null);
            }

            if (catalog == null)
            {
                _logger.Warn("The catalog is not available; the library is left as it is.");
                return (null, null, null);
            }

            FollowRenames(catalog);
            // curated picks are recommendations for the Recomps view: with the full list off, only the player's own games are added
            var full = LibraryBuilder.Build(catalog, curated, true);
            // with the full list off, the games installed (by RecompNite or RecompLauncher) are still listed, so Playnite imports them
            var entries = _settingsViewModel.Settings.IncludeFullList ? full : LibraryBuilder.Installed(full, id => _installs.Get(id) != null);
            _logger.Info("Library: " + full.Count + " catalog entries, " + entries.Count + " listed for Playnite"
                + (_settingsViewModel.Settings.IncludeFullList ? " (full list)." : " (installed only): " + string.Join(", ", entries.Select(e => e.GameId))));
            SetEntries(full, catalog);
            var games = new List<GameMetadata>();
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
            return (games, new HashSet<string>(entries.Select(e => e.GameId)), new HashSet<string>(full.Select(e => e.GameId)));
        }

        // RecompNite's own library update: adds what the settings list and the library lacks, then removes and tags like GetGames.
        // Null when it did not run because Playnite's update or another sync is under way; Loaded is false without a catalog.
        private async Task<(bool Loaded, int Added, int Removed)?> SyncLibraryAsync(bool force)
        {
            var result = await SyncGatedAsync(force).ConfigureAwait(false);
            if (result?.Loaded == true) SyncLauncher();
            // in the background: a first pass over a full list takes a while, and the settings page waits for this result
            if (result?.Loaded == true) _ = Task.Run(RunBadgesAsync);
            return result;
        }

        private async Task<(bool Loaded, int Added, int Removed)?> SyncGatedAsync(bool force)
        {
            if (!_libraryGate.Wait(0)) return null;
            try
            {
                if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _playniteImportUntilTicks)) return null;
                var ct = _stopping.Token;
                var built = await Task.Run(() => BuildLibrary(force, ct)).ConfigureAwait(false);
                if (built.Games == null) return (false, 0, 0);

                var db = PlayniteApi.Database;
                var added = 0;
                int removed;
                using (db.BufferedUpdate())
                {
                    var existing = new HashSet<string>(db.Games.Where(g => g.PluginId == Id).Select(g => g.GameId));
                    var excluded = new HashSet<string>(db.ImportExclusions.Where(x => x.LibraryId == Id).Select(x => x.GameId));
                    var byId = built.Games.GroupBy(g => g.GameId).ToDictionary(g => g.Key, g => g.First());
                    foreach (var id in LibrarySync.Missing(built.Games.Select(g => g.GameId), existing, excluded))
                    {
                        if (ct.IsCancellationRequested) break;
                        // the player may have added or removed games since the list was read
                        if (db.Games.Any(g => g.PluginId == Id && g.GameId == id)) continue;
                        try
                        {
                            db.ImportGame(byId[id], this);
                            added++;
                        }
                        catch (Exception ex)
                        {
                            _logger.Error(ex, "Could not add " + id + " to the library.");
                        }
                    }
                    removed = SyncExisting(built.Current, built.Full);
                }

                if (added > 0) _logger.Info("Added " + added + " game(s) to the library.");
                return (true, added, removed);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "The library sync did not finish.");
                return (false, 0, 0);
            }
            finally
            {
                _libraryGate.Release();
            }
        }

        private static string LauncherLibraryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Common.Constants.LauncherDataFolder, Common.Constants.LauncherLibraryFile);

        // Picks up what RecompLauncher installed, after each library update. Its library is only read; a missing one (or the
        // setting off) drops what was picked up before, an unreadable one changes nothing. Off the UI thread.
        private void SyncLauncher()
        {
            var entries = _entries;
            if (entries == null)
            {
                _logger.Info("RecompLauncher sync skipped: no catalog entries yet.");
                return;
            }
            IReadOnlyList<LauncherInstall> launcher = new LauncherInstall[0];
            var path = LauncherLibraryPath;
            try
            {
                if (_settingsViewModel.Settings.SyncRecompLauncher && File.Exists(path)) launcher = LauncherLibrary.Read(File.ReadAllText(path));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _logger.Warn(ex, "Could not read " + path + "; RecompLauncher's games are left as they are.");
                return;
            }
            if (launcher == null)
            {
                _logger.Warn(path + " is not a library RecompNite can read; RecompLauncher's games are left as they are.");
                return;
            }

            var byApp = entries.Values.SelectMany(e => e.Projects.Select(p => (App: p, Entry: e))).GroupBy(x => x.App.Id)
                .ToDictionary(g => g.Key, g => g.ToList());
            try { _libraryGate.Wait(_stopping.Token); }
            catch (OperationCanceledException) { return; }
            try
            {
                var plan = LauncherLibrary.Plan(launcher, _installs.All(), _installs.LauncherPlayed(),
                    id => byApp.TryGetValue(id, out var x) ? x[0].App : null, Directory.Exists, ProgramResolver.Resolve);
                foreach (var record in plan.Put) _installs.Put(record);
                foreach (var appId in plan.Drop) _installs.Remove(appId);
                var unimported = LauncherLibrary.Unimported(_installs.All(),
                    id => !byApp.TryGetValue(id, out var x) || x.All(g => FindGame(g.Entry.GameId) != null));
                if (plan.IsEmpty && unimported.Count == 0)
                {
                    _logger.Info("RecompLauncher: nothing to do (" + launcher.Count + " launcher installs, each already has its game).");
                    return;
                }
                if (unimported.Count > 0) _logger.Info("RecompLauncher: installed without a game: " + string.Join(", ", unimported));
                if (!plan.IsEmpty) _logger.Info("RecompLauncher: " + plan.Put.Count + " new or changed, " + plan.Drop.Count + " gone, " + plan.Played.Count + " played.");

                var db = PlayniteApi.Database;
                var excluded = new HashSet<string>(db.ImportExclusions.Where(x => x.LibraryId == Id).Select(x => x.GameId));
                var played = plan.Played.ToDictionary(p => p.AppId);
                using (db.BufferedUpdate())
                {
                    foreach (var appId in plan.Put.Select(r => r.AppId).Concat(plan.Drop).Concat(played.Keys).Concat(unimported).Distinct())
                    {
                        if (!byApp.TryGetValue(appId, out var games))
                        {
                            _logger.Info("RecompLauncher: " + appId + " is in no library entry; skipped.");
                            continue;
                        }
                        foreach (var (_, entry) in games)
                        {
                            // a game following another project RecompNite installed keeps it
                            var selected = _installs.SelectedProject(entry.GameId);
                            if (_installs.Get(appId) != null && (selected == null || _installs.Get(selected) == null))
                                _installs.SelectProject(entry.GameId, appId);
                            var project = ProjectFor(entry, out var record);
                            var game = FindGame(entry.GameId);
                            if (game == null)
                            {
                                if (record == null || excluded.Contains(entry.GameId))
                                {
                                    _logger.Info("RecompLauncher: " + entry.GameId + " for " + appId + " not added: "
                                        + (record == null ? "its project " + project.Id + " has no install record." : "it is in Playnite's import exclusions."));
                                    continue;
                                }
                                _installs.Keep(entry.GameId);
                                game = db.ImportGame(GameMetadataMapper.Map(entry, project, record), this);
                                _logger.Info("RecompLauncher: added " + entry.GameId + " for " + appId + ".");
                            }
                            else if (game.IsInstalled != (record != null) || game.InstallDirectory != record?.Folder) SetInstalled(game, record);

                            if (played.TryGetValue(appId, out var play) && project.Id == appId)
                            {
                                game.Playtime += (ulong)play.Seconds;
                                var last = play.LastPlayed > 0 ? DateTimeOffset.FromUnixTimeSeconds(play.LastPlayed).LocalDateTime : (DateTime?)null;
                                if (last > (game.LastActivity ?? DateTime.MinValue)) game.LastActivity = last;
                                db.Games.Update(game);
                            }
                        }
                    }
                }
                // noted once Playnite has the time: a failure before here adds it on the next sync instead of losing it
                _installs.NoteLauncherPlayed(plan.Counted);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not sync RecompLauncher's games.");
            }
            finally
            {
                _libraryGate.Release();
            }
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
            if (game.IsInstalled && _host.Saves.Selected(game.GameId)?.Launcher == false)
                yield return new GameMenuItem { MenuSection = Name, Description = "Update", Action = menu => Guarded(game, (g, e) => _updates.Update(g, e, ProjectFor(e, out _))) };
            yield return new GameMenuItem { MenuSection = Name, Description = "Release history", Action = menu => Guarded(game, (g, e) => _updates.ShowHistory(g, e, ProjectFor(e, out _), HasDelistedTag(g))) };
            if (!game.IsInstalled)
                yield return new GameMenuItem { MenuSection = Name, Description = "Locate existing install…", Action = _ => Guarded(game, LocateInstall) };
            // only once there is a game file to change; the first Play asks for it
            var selected = _installs.SelectedProject(game.GameId);
            if (game.IsInstalled && selected != null && !string.IsNullOrEmpty(_installs.Get(selected)?.GameFilePath))
                yield return new GameMenuItem { MenuSection = Name, Description = "Change game file…", Action = _ => Guarded(game, ChangeGameFile) };

            var shown = PeekEntry(game.GameId);
            if (shown != null && LauncherHasNewPlay(shown))
                yield return new GameMenuItem { MenuSection = Name, Description = "Sync from RecompLauncher", Action = _ => Guarded(game, PullLauncherPlay) };

            var record = game.IsInstalled ? _host.Saves.Selected(game.GameId) : null;
            if (record == null) yield break;
            yield return new GameMenuItem { MenuSection = Name, Description = "Open install folder", Action = _ => OpenFolder(game, record.Folder) };
            var app = PeekEntry(game.GameId)?.Projects.FirstOrDefault(p => p.Id == record.AppId);
            foreach (var action in FolderActions.For(app?.Launcher, PlaceholderContext.For(record.Folder, record.GameFilePath ?? ""),
                         p => File.Exists(p) || Directory.Exists(p)))
                yield return new GameMenuItem { MenuSection = Name, Description = action.Label, Action = _ => OpenFolder(game, action.Folder) };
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

        // RecompLauncher's play time per app id; null when it has no library or it cannot be read now
        private static IReadOnlyDictionary<string, LauncherPlay> ReadLauncherPlayed()
        {
            try { return File.Exists(LauncherLibraryPath) ? LauncherLibrary.ReadPlayed(File.ReadAllText(LauncherLibraryPath)) : null; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }
        }

        private bool LauncherHasNewPlay(LibraryEntry entry)
        {
            var played = ReadLauncherPlayed();
            return played != null && LauncherLibrary.Pull(played, entry.Projects.Select(p => p.Id), _installs.LauncherPlayed()).Played.Count > 0;
        }

        // Adds the play time RecompLauncher recorded on any of the game's projects, installed there or taken out, that Playnite
        // has not counted yet; noted as counted, so the automatic sync and a second click add nothing more. Off the UI thread,
        // after any sync under way.
        private void PullLauncherPlay(Game game, LibraryEntry entry) => Task.Run(async () =>
        {
            try
            {
                var added = await Gated(() =>
                {
                    var played = ReadLauncherPlayed();
                    var current = PlayniteApi.Database.Games.Get(game.Id);
                    if (played == null || current == null) return 0L;
                    var plan = LauncherLibrary.Pull(played, entry.Projects.Select(p => p.Id), _installs.LauncherPlayed());
                    var seconds = plan.Played.Sum(p => p.Seconds);
                    if (seconds > 0)
                    {
                        current.Playtime += (ulong)seconds;
                        var lastPlayed = plan.Played.Max(p => p.LastPlayed);
                        var last = lastPlayed > 0 ? DateTimeOffset.FromUnixTimeSeconds(lastPlayed).LocalDateTime : (DateTime?)null;
                        if (last > (current.LastActivity ?? DateTime.MinValue)) current.LastActivity = last;
                        PlayniteApi.Database.Games.Update(current);
                    }
                    _installs.NoteLauncherPlayed(plan.Counted);
                    return seconds;
                }).ConfigureAwait(false);
                SaveActions.OnUi(() => PlayniteApi.Dialogs.ShowMessage(added > 0
                    ? "Added " + Duration(added) + " of play time from RecompLauncher."
                    : "RecompLauncher has no new play time for " + game.Name + ".", game.Name));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not sync play time of " + game.GameId + " from RecompLauncher.");
                SaveActions.OnUi(() => PlayniteApi.Dialogs.ShowErrorMessage("Could not sync from RecompLauncher. " + ex.Message, game.Name));
            }
        });

        private static string Duration(long seconds)
        {
            var t = TimeSpan.FromSeconds(seconds);
            return t.TotalHours >= 1 ? (int)t.TotalHours + " h " + t.Minutes + " min" : t.TotalMinutes >= 1 ? t.Minutes + " min" : seconds + " s";
        }

        private void OpenFolder(Game game, string folder)
        {
            if (Directory.Exists(folder)) RecompNiteInstallController.OpenFolder(folder);
            else PlayniteApi.Dialogs.ShowMessage(folder + " does not exist yet. Play the game once first.", game.Name);
        }

        // The game file is asked for here, before the start begins: a cancel then stops the start quietly, back to the menu,
        // where the play controller could only fail it with an error box.
        public override void OnGameStarting(OnGameStartingEventArgs args)
        {
            if (args.Game.PluginId != Id) return;
            try
            {
                var entry = FindEntry(args.Game.GameId);
                if (entry == null) return;
                var app = ProjectFor(entry, out var record);
                if (record?.Folder == null) return;
                if (!RecompNitePlayController.EnsureGameFile(_host, args.Game.Name, app, record)) args.CancelStartup = true;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not check the game file of " + args.Game.GameId + "; Play asks instead.");
            }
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
            if (app != null && app.Id != current.Id) SwitchProject(game, entry, current, app);
        }

        // game null: not in the library, so only the choice is kept. False when the player backed out or the install failed.
        private bool SwitchProject(Game game, LibraryEntry entry, RlApp current, RlApp app)
        {
            var record = _installs.Get(app.Id);
            if (game != null && game.IsInstalled && record == null)
            {
                if (PlayniteApi.Dialogs.ShowMessage("Install " + RecompNiteInstallController.ProjectName(app) + " alongside " + RecompNiteInstallController.ProjectName(current) + "?", game.Name,
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;
                record = RecompNiteInstallController.InstallProject(_host, entry, app, game.Name);
                if (record == null) return false;
            }

            _installs.SelectProject(entry.GameId, app.Id);
            if (game != null) SetInstalled(game, record);
            return true;
        }

        // the Recomps view's project list: as "Choose project…", for a game in the library or not
        private bool ChooseProjectFromView(LibraryEntry entry, RlApp app)
        {
            try
            {
                return SwitchProject(FindGame(entry.GameId), entry, ProjectFor(entry, out _), app);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Choosing project " + app.Id + " for " + entry.GameId + " failed.");
                PlayniteApi.Dialogs.ShowErrorMessage(ex.Message, entry.Name);
                return false;
            }
        }

        private Game FindGame(string gameId) => PlayniteApi.Database.Games.FirstOrDefault(g => g.PluginId == Id && g.GameId == gameId);

        // The Recomps view's buttons, on the UI thread. Install, play and update go through Playnite, so the controllers
        // and all their checks run exactly as from the library.
        private async Task RunBrowseActionAsync(BrowseAction action, LibraryEntry entry)
        {
            try
            {
                var game = FindGame(entry.GameId);
                switch (action)
                {
                    case BrowseAction.AddToLibrary:
                        await AddFromViewAsync(entry);
                        break;
                    case BrowseAction.RemoveFromLibrary:
                        await RemoveFromViewAsync(game, entry);
                        break;
                    case BrowseAction.Install:
                        PlayniteApi.InstallGame(game?.Id ?? await AddFromViewAsync(entry));
                        break;
                    case BrowseAction.Play:
                        if (game != null) PlayniteApi.StartGame(game.Id);
                        break;
                    case BrowseAction.Update:
                        if (game != null) Guarded(game, (g, e) => _updates.Update(g, e, ProjectFor(e, out _)));
                        break;
                    case BrowseAction.OpenFolder:
                        ProjectFor(entry, out var record);
                        if (game != null && record?.Folder != null) OpenFolder(game, record.Folder);
                        break;
                    case BrowseAction.SyncLauncher:
                        if (game != null) PullLauncherPlay(game, entry);
                        break;
                    case BrowseAction.Uninstall:
                        if (game != null) PlayniteApi.UninstallGame(game.Id);
                        break;
                    case BrowseAction.ShowInLibrary:
                        if (game == null) break;
                        PlayniteApi.MainView.SwitchToLibraryView();
                        PlayniteApi.MainView.SelectGame(game.Id);
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Recomps view action " + action + " for " + entry.GameId + " failed.");
                PlayniteApi.Dialogs.ShowErrorMessage(ex.Message, entry.Name);
            }
        }

        // Imports the game as the library sync does and marks it kept, so a sync with the full list off leaves it; then
        // its icon gets the badge. Waits for a sync under way rather than racing it.
        private async Task<Guid> AddFromViewAsync(LibraryEntry entry)
        {
            var id = await Gated(() => _membership.Add(entry));
            _ = Task.Run(RunBadgesAsync);
            return id;
        }

        // never for an installed game (the view offers no Remove then); asks first
        private async Task RemoveFromViewAsync(Game game, LibraryEntry entry)
        {
            if (game == null || game.IsInstalled) return;
            if (PlayniteApi.Dialogs.ShowMessage("Remove " + game.Name + " from your Playnite library?", Name, MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await Gated(() =>
            {
                _membership.Remove(entry);
                return true;
            });
        }

        // a favorite or score from the Recomps view: under the library gate, as adding is, since a game not in the library
        // is added first; then its icon gets the badge
        private async Task SetFromViewAsync(LibraryEntry entry, Func<bool> set)
        {
            try
            {
                if (await Gated(set)) _ = Task.Run(RunBadgesAsync);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Recomps view favorite or score for " + entry.GameId + " failed.");
                PlayniteApi.Dialogs.ShowErrorMessage(ex.Message, entry.Name);
            }
        }

        // Playnite's own fields on a library game, written on the UI thread as its own editors do; from the gate's
        // thread this waits for the write, while the UI thread is free awaiting the gated work
        private void EditGame(Guid id, Action<Game> edit) => Application.Current.Dispatcher.Invoke(() =>
        {
            var game = PlayniteApi.Database.Games.Get(id);
            if (game == null) return;
            edit(game);
            PlayniteApi.Database.Games.Update(game);
        });

        private Task<T> Gated<T>(Func<T> work) => Task.Run(() =>
        {
            _libraryGate.Wait(_stopping.Token);
            try { return work(); }
            finally { _libraryGate.Release(); }
        });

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
            return SetEntries(LibraryBuilder.Build(catalog, curated, true), catalog);
        }

        // every entry the catalog gives, for the game menu, the controllers and the Recomps view
        private Dictionary<string, LibraryEntry> SetEntries(IReadOnlyList<LibraryEntry> full, RlCatalog catalog)
        {
            // in catalog order: the view shows curated games in the curated list's order
            var unique = full.GroupBy(e => e.GameId).Select(g => g.First()).ToList();
            var entries = unique.ToDictionary(e => e.GameId);
            _entries = entries;
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in (catalog.Origins ?? new List<RlOrigin>()).Where(o => o?.Id != null)) names[o.Id] = o.Name;
            var strips = Path.Combine(Path.GetDirectoryName(typeof(RecompNitePlugin).Assembly.Location), Common.Constants.BundledFolder, Common.Constants.StripsFolder);
            var browse = new BrowseCatalog { Entries = unique, PlatformNames = names, Labels = PlatformLabel.WithOwn(catalog.Labels, strips) };
            _browseCatalog = browse;
            _sidebar?.CatalogChanged(browse);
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
        // returns how many games it removed
        private int SyncExisting(ISet<string> current, ISet<string> full)
        {
            try
            {
                var db = PlayniteApi.Database;
                var mine = db.Games.Where(g => g.PluginId == Id).ToList();
                // a game the player favorited, rated or played is theirs, however it got here (before 0.3.0, curated picks came alone)
                foreach (var g in mine.Where(g => g.Favorite || g.UserScore != null || g.Playtime > 0)) _installs.Keep(g.GameId);
                var plan = LibrarySync.Plan(mine.Select(g => (g.GameId, g.IsInstalled, HasDelistedTag(g))), current, full, _installs.Kept());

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
                return remove.Count;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not update the games already in the library.");
                return 0;
            }
        }

        private static bool HasDelistedTag(Game g)
        {
            return g.Tags != null && g.Tags.Any(t => t.Name == Common.Constants.DelistedTag);
        }

        private async Task<string> RefreshCatalogAsync()
        {
            var result = await Task.Run(() => SyncLibraryAsync(true)).ConfigureAwait(false);
            if (result == null) return "The library is already updating. Try again in a moment.";
            if (!result.Value.Loaded) return "Could not reach RecompLauncher. The library is left as it is.";
            return "Library updated: " + result.Value.Added + " added, " + result.Value.Removed + " removed.";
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
