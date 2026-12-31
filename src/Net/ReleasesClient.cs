using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RecompNite.Catalog;
using RecompNite.Common;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.Net
{
    // a port's releases on GitHub, GitLab or a project's own Forgejo server, all in GitHub's shape
    public class ReleasesClient
    {
        private static readonly JsonSerializerSettings _json = new JsonSerializerSettings
        {
            DateTimeZoneHandling = DateTimeZoneHandling.Utc
        };

        private readonly CachedFetcher _fetcher;
        private readonly CachedFetcher _direct;

        // direct: a fetcher that follows no redirects. A project's own server must not be able to send the request on to an
        // address RepoAddress would have refused.
        public ReleasesClient(CachedFetcher fetcher, CachedFetcher direct)
        {
            _fetcher = fetcher;
            _direct = direct;
        }

        // repo comes from the remote catalog, so it is checked before it goes into a URL; a bad one yields no releases.
        // Throws FetchFailedException when its host cannot be reached and nothing is cached.
        public async Task<IReadOnlyList<GhRelease>> GetReleasesAsync(string repo, bool force, CancellationToken ct)
        {
            var address = RepoAddress.Parse(repo);
            if (address == null) return new List<GhRelease>();

            var gitLab = address.Host == RepoHost.GitLab;
            var fetcher = address.Host == RepoHost.Forgejo ? _direct : _fetcher;
            var result = await fetcher.GetAsync(address.ReleasesUrl, Constants.CacheMaxAge, force, ct, b => TryParse(b, gitLab) != null)
                .ConfigureAwait(false);
            return TryParse(result.Body, gitLab) ?? new List<GhRelease>();
        }

        // the release RecompNite installs and updates to; null when there is none
        public async Task<GhRelease> LatestAsync(RlApp app, CancellationToken ct) =>
            Latest(app, await GetReleasesAsync(app.Repo, false, ct).ConfigureAwait(false));

        // Off GitHub only the version RecompLauncher scanned counts: its checksum is what vouches for the download.
        public static GhRelease Latest(RlApp app, IReadOnlyList<GhRelease> releases) =>
            ScanPolicy.OnlyScannedVersion(app)
                ? releases?.FirstOrDefault(r => r != null && !r.Draft && UpdateService.SameTag(app.Tag, r.TagName))
                : Latest(releases);

        // newest non-draft non-prerelease, else newest non-draft; GitHub's order is not relied on
        public static GhRelease Latest(IReadOnlyList<GhRelease> releases)
        {
            var live = (releases ?? new GhRelease[0]).Where(r => r != null && !r.Draft)
                .OrderByDescending(r => r.PublishedAt ?? DateTime.MinValue).ToList();
            return live.FirstOrDefault(r => !r.Prerelease) ?? live.FirstOrDefault();
        }

        private static List<GhRelease> TryParse(string body, bool gitLab)
        {
            try
            {
                var list = gitLab ? JsonConvert.DeserializeObject<List<GitLabRelease>>(body, _json)?.Select(r => r?.ToRelease()).ToList()
                    : JsonConvert.DeserializeObject<List<GhRelease>>(body, _json);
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

        private class GitLabRelease
        {
            [JsonProperty("tag_name")] public string TagName { get; set; }
            [JsonProperty("name")] public string Name { get; set; }
            [JsonProperty("description")] public string Description { get; set; }
            [JsonProperty("released_at")] public DateTime? ReleasedAt { get; set; }
            [JsonProperty("assets")] public GitLabAssets Assets { get; set; }

            public GhRelease ToRelease() => new GhRelease
            {
                TagName = TagName, Name = Name, Body = Description, PublishedAt = ReleasedAt,
                Assets = (Assets?.Links ?? new List<GitLabLink>()).Where(l => l != null).SelectMany(l => l.ToAssets()).ToList()
            };
        }

        private class GitLabAssets
        {
            [JsonProperty("links")] public List<GitLabLink> Links { get; set; }
        }

        private class GitLabLink
        {
            [JsonProperty("name")] public string Name { get; set; }
            [JsonProperty("url")] public string Url { get; set; }

            // a link's name is free text, often not the file's: the file name in its address stands beside it
            public IEnumerable<GhAsset> ToAssets()
            {
                var file = Uri.TryCreate(Url, UriKind.Absolute, out var u) ? Uri.UnescapeDataString(u.Segments.Last()) : null;
                return new[] { Name, file }.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct()
                    .Select(n => new GhAsset { Name = n, BrowserDownloadUrl = Url });
            }
        }
    }
}
