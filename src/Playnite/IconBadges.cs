using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Newtonsoft.Json;
using Playnite.SDK;
using RecompNite.Common;
using RecompNite.Library;
using RecompNite.UI;

namespace RecompNite.Playnite
{
    // Puts the "R" block on the icon of every RecompNite game, once per game (again only when the drawing changed and
    // the icon is still the one RecompNite wrote). Downloads the catalog's icon (else cover),
    // renders on a dedicated STA thread so Playnite's UI thread never waits, and swaps the game's icon file.
    // Failures are logged and the game is tried again on the next pass.
    public class IconBadges
    {
        // Tuning
        // polite to the image host, and enough to badge a first full list in a minute or two
        private const int MaxDownloads = 4;
        // catalog icons and covers are 80-250 KB; a larger reply is not an image worth drawing, and the cap bounds what a
        // hostile host can make RecompNite hold in memory
        private const int MaxImageBytes = 4 * 1024 * 1024;
        private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(30);

        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly IGameDatabaseAPI _db;
        private readonly string _mapFile;
        private readonly string _cacheDir;
        private readonly string _workDir;
        private readonly HttpClient _http;
        private int _running;

        public IconBadges(IGameDatabaseAPI db, string dataPath, HttpMessageHandler handler, string userAgent)
        {
            _db = db;
            var folder = Path.Combine(dataPath, "badges");
            _mapFile = Path.Combine(dataPath, "badges.json");
            _cacheDir = Path.Combine(folder, "cache");
            _workDir = folder;
            _http = new HttpClient(handler) { Timeout = DownloadTimeout, MaxResponseContentBufferSize = MaxImageBytes };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        }

        // games: Playnite id with the catalog's icon and cover links. A pass already running makes this one a no-op.
        public async Task RunAsync(IReadOnlyList<(Guid Id, string Icon, string Cover)> games, CancellationToken ct)
        {
            if (Interlocked.Exchange(ref _running, 1) == 1) return;
            try
            {
                var map = LoadMap();
                // an unreadable map would badge again icons the player has since changed
                if (map == null) return;
                var current = games.Select(g => (g.Id, g.Icon, g.Cover, _db.Games.Get(g.Id)?.Icon)).ToList();
                IReadOnlyList<(Guid Id, IReadOnlyList<string> Sources)> jobs = null;
                // recognising a first-style badge decodes the icon file, which WPF does on an STA thread
                await OnStaThread(() => jobs = IconBadgePlan.Plan(current, map, BadgeRenderer.Style, IsStyle1Badge)).ConfigureAwait(false);
                if (jobs.Count == 0) return;
                Directory.CreateDirectory(_cacheDir);

                // every game's first choice, a few at a time; a fallback is fetched only when the first cannot be drawn
                using (var gate = new SemaphoreSlim(MaxDownloads))
                {
                    await Task.WhenAll(jobs.Where(j => j.Sources.Count > 0).Select(async j =>
                    {
                        await gate.WaitAsync(ct).ConfigureAwait(false);
                        try { await FetchAsync(j.Sources[0], ct).ConfigureAwait(false); }
                        catch (Exception ex) when (!(ex is OperationCanceledException)) { }
                        finally { gate.Release(); }
                    })).ConfigureAwait(false);
                }

                var badged = 0;
                try
                {
                    await OnStaThread(() =>
                    {
                        foreach (var job in jobs)
                        {
                            if (ct.IsCancellationRequested) return;
                            try
                            {
                                var file = Badge(job.Id, job.Sources, ct, out var used);
                                if (file != null)
                                {
                                    map[job.Id] = new BadgeRecord { Source = used ?? "", Style = BadgeRenderer.Style, File = file };
                                    badged++;
                                }
                                foreach (var url in job.Sources) File.Delete(CachePath(url));
                            }
                            catch (Exception ex)
                            {
                                _logger.Warn(ex, "Could not badge the icon of game " + job.Id + "; trying again next time.");
                            }
                        }
                    }).ConfigureAwait(false);
                }
                finally
                {
                    if (badged > 0) SaveMap(map);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "The icon badge pass did not finish.");
            }
            finally
            {
                Volatile.Write(ref _running, 0);
            }
        }

        // the database file written, or null when the game is gone; throws when an image could not be fetched or
        // Playnite did not take the file. Always drawn from the source image, never over an older badge.
        private string Badge(Guid id, IReadOnlyList<string> sources, CancellationToken ct, out string used)
        {
            used = null;
            byte[] png = null;
            foreach (var url in sources)
            {
                var bytes = FetchAsync(url, ct).GetAwaiter().GetResult();
                if (bytes == null) continue;
                png = BadgeRenderer.Render(bytes);
                if (png != null)
                {
                    used = url;
                    break;
                }
                _logger.Warn("Could not read the image at " + url + ".");
            }
            if (png == null) png = BadgeRenderer.Render(null);

            var game = _db.Games.Get(id);
            if (game == null) return null;
            var temp = Path.Combine(_workDir, id.ToString("N") + ".png");
            File.WriteAllBytes(temp, png);
            try
            {
                var file = _db.AddFile(temp, id);
                if (file == null) throw new IOException("Playnite did not store the badged icon.");
                var old = game.Icon;
                game.Icon = file;
                _db.Games.Update(game);
                if (IsDatabaseFile(old) && old != file) _db.RemoveFile(old);
                return file;
            }
            finally
            {
                File.Delete(temp);
            }
        }

        // null when the host says the image is not there; throws on anything that may pass (offline, timeout, server error)
        private async Task<byte[]> FetchAsync(string url, CancellationToken ct)
        {
            var path = CachePath(url);
            if (File.Exists(path)) return File.ReadAllBytes(path);

            using (var response = await _http.GetAsync(url, ct).ConfigureAwait(false))
            {
                // a redirect may not lead off https
                if (response.RequestMessage.RequestUri.Scheme != Uri.UriSchemeHttps) return null;
                var status = response.StatusCode;
                if (status == HttpStatusCode.NotFound || status == HttpStatusCode.Gone || status == HttpStatusCode.Forbidden) return null;
                response.EnsureSuccessStatusCode();
                var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                AtomicFile.WriteAllBytes(path, bytes);
                return bytes;
            }
        }

        private string CachePath(string url)
        {
            using (var sha = SHA1.Create())
                return Path.Combine(_cacheDir, string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(url)).Select(b => b.ToString("x2"))));
        }

        // Playnite keeps its own files as "<game id>\<file>"; a link or a full path is not Playnite's to delete
        private static bool IsDatabaseFile(string path)
        {
            return !string.IsNullOrEmpty(path) && !path.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !Path.IsPathRooted(path);
        }

        private bool IsStyle1Badge(string icon)
        {
            if (!IsDatabaseFile(icon)) return false;
            var path = _db.GetFullFilePath(icon);
            return File.Exists(path) && BadgeRenderer.IsStyle1Badge(File.ReadAllBytes(path));
        }

        // game id -> what was drawn; null when the file cannot be read
        private Dictionary<Guid, BadgeRecord> LoadMap()
        {
            try
            {
                if (!File.Exists(_mapFile)) return new Dictionary<Guid, BadgeRecord>();
                return IconBadgePlan.ParseMap(File.ReadAllText(_mapFile));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                _logger.Error(ex, "Could not read " + _mapFile + "; no icons are badged until it can be read.");
                return null;
            }
        }

        private void SaveMap(Dictionary<Guid, BadgeRecord> map)
        {
            try { AtomicFile.WriteAllText(_mapFile, JsonConvert.SerializeObject(map, Formatting.Indented)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _logger.Error(ex, "Could not save " + _mapFile + ".");
            }
        }

        private static Task OnStaThread(Action action)
        {
            var done = new TaskCompletionSource<bool>();
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                    done.SetResult(true);
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
                finally
                {
                    // WPF drawing made a dispatcher for this thread; shut it down so the thread's resources go with it
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            }) { IsBackground = true, Name = "RecompNite icon badges" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }
    }
}
