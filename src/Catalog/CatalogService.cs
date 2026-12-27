using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RecompNite.Common;
using RecompNite.Curated;
using RecompNite.Net;

namespace RecompNite.Catalog
{
    public class CatalogService
    {
        private readonly CachedFetcher _fetcher;
        private readonly string _bundledCuratedPath;
        private readonly string _bundledCatalogPath;
        private readonly string _bundledHavenPath;
        private readonly Action<string> _log;

        // bundledFolder holds the curated list and the catalog snapshot shipped with the add-on; log gets one line when
        // the catalog came from somewhere other than RecompLauncher
        public CatalogService(CachedFetcher fetcher, string bundledFolder, Action<string> log = null)
        {
            _fetcher = fetcher;
            _bundledCuratedPath = Path.Combine(bundledFolder, Constants.BundledCuratedFile);
            _bundledCatalogPath = Path.Combine(bundledFolder, Constants.BundledCatalogFile);
            _bundledHavenPath = Path.Combine(bundledFolder, Constants.BundledHavenFile);
            _log = log ?? (_ => { });
        }

        // Catalog: RecompLauncher, then the mirror, then the cache, then the shipped snapshot; null only when none can be read.
        // RecompHaven's grades are attached from the same chain of its own; without them the catalog is used as it is.
        // Never throws for network reasons. Curated comes from the network, then the cache, then the copy bundled with the add-on.
        public async Task<(RlCatalog Catalog, CuratedList Curated)> LoadAsync(bool force, CancellationToken ct)
        {
            var catalog = await LoadSourceAsync("catalog", new[] { Constants.CatalogUrl, Constants.CatalogMirrorUrl },
                _bundledCatalogPath, CatalogParser.Parse, force, ct).ConfigureAwait(false);
            var curated = await LoadCuratedAsync(force, ct).ConfigureAwait(false);
            if (catalog != null)
            {
                // before the grades: whether RecompHaven lists a community port decides its warning
                var skipped = CommunityPorts.Merge(catalog, curated.Community);
                if (skipped > 0) _log(skipped + " of the community ports could not be read and were left out.");
                await AttachHavenAsync(catalog, force, ct).ConfigureAwait(false);
            }
            return (catalog, curated);
        }

        private async Task AttachHavenAsync(RlCatalog catalog, bool force, CancellationToken ct)
        {
            try
            {
                var projects = await LoadSourceAsync("RecompHaven list", new[] { Constants.RecompHavenUrl, Constants.RecompHavenMirrorUrl },
                    _bundledHavenPath, RecompHaven.Parse, force, ct).ConfigureAwait(false);
                if (projects != null) RecompHaven.Attach(catalog, projects);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                _log("RecompHaven's list could not be used: " + ex.Message);
            }
        }

        private async Task<T> LoadSourceAsync<T>(string name, string[] urls, string bundledPath, Func<string, T> parse, bool force,
            CancellationToken ct) where T : class
        {
            // Nothing fetched yet and no refresh asked for: the shipped snapshot, so the library appears without an 11 MB
            // download; the next refresh fetches. The snapshot is never copied into the cache, so it never hides a fetched copy.
            if (!force && !_fetcher.HasCache(urls[0]))
            {
                var snapshot = Bundled(name, bundledPath, parse);
                if (snapshot != null) return snapshot;
            }

            try
            {
                var result = await _fetcher.GetAsync(urls, Constants.CacheMaxAge, force, ct, body =>
                {
                    try { parse(body); return true; }
                    catch (CatalogFormatException) { return false; }
                }).ConfigureAwait(false);
                if (result.Stale) _log("The " + name + " could not be fetched (" + result.Reason + "); the saved copy stays in use.");
                else if (result.Source != urls[0] && !result.FromCache) _log("The " + name + " came from the mirror: " + result.Source);
                return parse(result.Body);
            }
            catch (Exception ex) when (ex is FetchFailedException || ex is CatalogFormatException)
            {
                _log(ex.Message + " Using the " + name + " shipped with the add-on.");
                return Bundled(name, bundledPath, parse);
            }
        }

        private T Bundled<T>(string name, string path, Func<string, T> parse) where T : class
        {
            try { return File.Exists(path) ? parse(File.ReadAllText(path)) : null; }
            catch (Exception ex) when (ex is CatalogFormatException || ex is IOException || ex is UnauthorizedAccessException)
            {
                _log("The " + name + " shipped with the add-on cannot be read: " + ex.Message);
                return null;
            }
        }

        private async Task<CuratedList> LoadCuratedAsync(bool force, CancellationToken ct)
        {
            try
            {
                var result = await _fetcher.GetAsync(Constants.CuratedUrl, Constants.CacheMaxAge, force, ct,
                    body => TryParseCurated(body) != null).ConfigureAwait(false);
                var curated = TryParseCurated(result.Body);
                if (curated != null)
                {
                    // the online list may be from before community ports; one that wants none says so with an empty list
                    if (curated.Community == null) curated.Community = BundledCurated().Community;
                    return curated;
                }
            }
            catch (FetchFailedException)
            {
            }
            return BundledCurated();
        }

        private CuratedList BundledCurated() =>
            (File.Exists(_bundledCuratedPath) ? TryParseCurated(File.ReadAllText(_bundledCuratedPath)) : null) ?? new CuratedList();

        private static CuratedList TryParseCurated(string body)
        {
            try { return JsonConvert.DeserializeObject<CuratedList>(body); }
            catch (JsonException) { return null; }
        }
    }
}
