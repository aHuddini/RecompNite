using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RecompNite.Common;
using RecompNite.Library;

namespace RecompNite.Net
{
    public class GitHubReleasesClient
    {
        private static readonly JsonSerializerSettings _json = new JsonSerializerSettings
        {
            DateTimeZoneHandling = DateTimeZoneHandling.Utc
        };

        private readonly CachedFetcher _fetcher;

        public GitHubReleasesClient(CachedFetcher fetcher)
        {
            _fetcher = fetcher;
        }

        // repo comes from the remote catalog, so it is checked before it goes into a URL; a bad one yields no releases.
        // Throws FetchFailedException when GitHub cannot be reached and nothing is cached.
        public async Task<IReadOnlyList<GhRelease>> GetReleasesAsync(string repo, bool force, CancellationToken ct)
        {
            if (SafeUrl.GitHubRepo(repo) == null) return new List<GhRelease>();

            var url = Constants.GitHubApiBase + "/repos/" + repo.Trim() + "/releases?per_page=30";
            var result = await _fetcher.GetAsync(url, Constants.CacheMaxAge, force, ct, b => TryParse(b) != null)
                .ConfigureAwait(false);
            return TryParse(result.Body) ?? new List<GhRelease>();
        }

        // newest non-draft non-prerelease, else newest non-draft; GitHub's order is not relied on
        public static GhRelease Latest(IReadOnlyList<GhRelease> releases)
        {
            var live = (releases ?? new GhRelease[0]).Where(r => r != null && !r.Draft)
                .OrderByDescending(r => r.PublishedAt ?? DateTime.MinValue).ToList();
            return live.FirstOrDefault(r => !r.Prerelease) ?? live.FirstOrDefault();
        }

        private static List<GhRelease> TryParse(string body)
        {
            try
            {
                var list = JsonConvert.DeserializeObject<List<GhRelease>>(body, _json);
                if (list == null) return null;
                list.RemoveAll(r => r == null);
                foreach (var r in list)
                {
                    r.Assets = (r.Assets ?? new List<GhAsset>()).Where(a => a != null).ToList();
                    foreach (var a in r.Assets) a.BrowserDownloadUrl = SafeUrl.Https(a.BrowserDownloadUrl);
                    r.Assets.RemoveAll(a => a.BrowserDownloadUrl == null);
                }
                return list;
            }
            catch (JsonException) { return null; }
        }
    }
}
