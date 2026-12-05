using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RecompNite.Library;

namespace RecompNite.Net
{
    // a picture on IGDB: its image id, and how tall the original is
    public class IgdbImage
    {
        public string Id { get; }
        public int Height { get; }

        public IgdbImage(string id, int height)
        {
            Id = id;
            Height = height;
        }
    }

    // What a game looks like, from IGDB through the backend Playnite's own IGDB add-on uses (no key). The reply is
    // remote, so only image ids come out of it, and the image addresses are built here on IGDB's image host.
    public static class Igdb
    {
        public const string DefaultEndpoint = "https://api2.playnite.link/api/";
        private const string ImageRoot = "https://images.igdb.com/igdb/image/upload/";
        // Tuning: past this, the large view asks for IGDB's 1080p size rather than screenshot_big (889x500)
        private const int BigHeight = 1080;

        private static readonly Regex ImageId = new Regex("^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant);

        // Playnite's IGDB add-on keeps its backend address in plugin.cfg, in Playnite's Extensions folder
        public static string ReadEndpoint(string playniteConfigurationPath)
        {
            try { return Endpoint(File.ReadAllText(Path.Combine(playniteConfigurationPath, "Extensions", "IGDBMetadata_Builtin", "plugin.cfg"))); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                return DefaultEndpoint;
            }
        }

        // the add-on's BackendEndpoint, ending in "/"; the default when it is missing or not https
        public static string Endpoint(string pluginCfg)
        {
            var url = SafeUrl.Https((TryParse(pluginCfg)?["BackendEndpoint"] as JValue)?.Value as string);
            return url == null ? DefaultEndpoint : url.TrimEnd('/') + "/";
        }

        public static string GameUrl(string endpoint, long igdbId) => endpoint + "igdb/game/" + igdbId;

        // a reply worth keeping: a game, not an error
        public static bool IsGame(string reply)
        {
            var root = TryParse(reply);
            return root != null && root["error"] == null && root["data"] is JObject;
        }

        // The game's screenshots in IGDB's order, else its artworks; nothing for an error. An id that is not a plain
        // name is left out.
        public static IReadOnlyList<IgdbImage> Images(string reply)
        {
            if (!IsGame(reply)) return new IgdbImage[0];
            var data = (JObject)TryParse(reply)["data"];
            var shots = Read(data["screenshots_expanded"]);
            return shots.Count > 0 ? shots : Read(data["artworks_expanded"]);
        }

        public static string ThumbUrl(string id) => ImageRoot + "t_screenshot_med/" + id + ".jpg";

        public static string LargeUrl(IgdbImage image) => ImageRoot + (image.Height > BigHeight ? "t_1080p/" : "t_screenshot_big/") + image.Id + ".jpg";

        private static List<IgdbImage> Read(JToken list) =>
            (list as JArray ?? new JArray()).OfType<JObject>()
                .Select(i => new { Id = (i["image_id"] as JValue)?.Value as string, Height = i["height"] })
                .Where(i => i.Id != null && ImageId.IsMatch(i.Id))
                .GroupBy(i => i.Id).Select(g => g.First())
                .Select(i => new IgdbImage(i.Id, i.Height?.Type == JTokenType.Integer ? (int)i.Height : 0))
                .ToList();

        private static JObject TryParse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JToken.Parse(json) as JObject; }
            catch (JsonException) { return null; }
        }
    }

    // One request per game opened, kept on disk: a game's screenshots rarely change
    public class IgdbClient
    {
        // Tuning
        private static readonly TimeSpan CacheAge = TimeSpan.FromDays(30);

        private readonly CachedFetcher _fetcher;
        private readonly string _endpoint;

        public IgdbClient(CachedFetcher fetcher, string endpoint)
        {
            _fetcher = fetcher;
            _endpoint = endpoint;
        }

        // throws when IGDB can't be reached and nothing is cached; an error reply is never cached
        public async Task<IReadOnlyList<IgdbImage>> GetScreenshotsAsync(long igdbId, CancellationToken ct)
        {
            var reply = await _fetcher.GetAsync(Igdb.GameUrl(_endpoint, igdbId), CacheAge, false, ct, Igdb.IsGame).ConfigureAwait(false);
            return Igdb.Images(reply.Body);
        }
    }
}
