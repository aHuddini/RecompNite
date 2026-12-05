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
        private readonly Action<string> _log;

        // bundledFolder holds the curated list and the catalog snapshot shipped with the add-on; log gets one line when
        // the catalog came from somewhere other than RecompLauncher
        public CatalogService(CachedFetcher fetcher, string bundledFolder, Action<string> log = null)
        {
            _fetcher = fetcher;
            _bundledCuratedPath = Path.Combine(bundledFolder, Constants.BundledCuratedFile);
            _bundledCatalogPath = Path.Combine(bundledFolder, Constants.BundledCatalogFile);
            _log = log ?? (_ => { });
        }

        // Catalog: RecompLauncher, then the mirror, then the cache, then the shipped snapshot; null only when none can be read.
        // Never throws for network reasons. Curated comes from the network, then the cache, then the copy bundled with the add-on.
        public async Task<(RlCatalog Catalog, CuratedList Curated)> LoadAsync(bool force, CancellationToken ct)
        {
            return (await LoadCatalogAsync(force, ct).ConfigureAwait(false),
                    await LoadCuratedAsync(force, ct).ConfigureAwait(false));
        }

        private async Task<RlCatalog> LoadCatalogAsync(bool force, CancellationToken ct)
        {
            // Nothing fetched yet and no refresh asked for: the shipped snapshot, so the library appears without an 11 MB
            // download; the next refresh fetches. The snapshot is never copied into the cache, so it never hides a fetched copy.
            if (!force && !_fetcher.HasCache(Constants.CatalogUrl))
            {
                var snapshot = Bundled();
                if (snapshot != null) return snapshot;
            }

            try
            {
                var result = await _fetcher.GetAsync(new[] { Constants.CatalogUrl, Constants.CatalogMirrorUrl }, Constants.CacheMaxAge, force, ct, body =>
                {
                    try { CatalogParser.Parse(body); return true; }
                    catch (CatalogFormatException) { return false; }
                }).ConfigureAwait(false);
                if (result.Stale) _log("The catalog could not be fetched (" + result.Reason + "); the saved copy stays in use.");
                else if (result.Source != Constants.CatalogUrl && !result.FromCache) _log("The catalog came from the mirror: " + result.Source);
                return CatalogParser.Parse(result.Body);
            }
            catch (Exception ex) when (ex is FetchFailedException || ex is CatalogFormatException)
            {
                _log(ex.Message + " Using the catalog shipped with the add-on.");
                return Bundled();
            }
        }

        private RlCatalog Bundled()
        {
            try { return File.Exists(_bundledCatalogPath) ? CatalogParser.Parse(File.ReadAllText(_bundledCatalogPath)) : null; }
            catch (Exception ex) when (ex is CatalogFormatException || ex is IOException || ex is UnauthorizedAccessException)
            {
                _log("The catalog shipped with the add-on cannot be read: " + ex.Message);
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
                if (curated != null) return curated;
            }
            catch (FetchFailedException)
            {
            }
            return (File.Exists(_bundledCuratedPath) ? TryParseCurated(File.ReadAllText(_bundledCuratedPath)) : null)
                ?? new CuratedList();
        }

        private static CuratedList TryParseCurated(string body)
        {
            try { return JsonConvert.DeserializeObject<CuratedList>(body); }
            catch (JsonException) { return null; }
        }
    }
}
