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

        public CatalogService(CachedFetcher fetcher, string bundledCuratedPath)
        {
            _fetcher = fetcher;
            _bundledCuratedPath = bundledCuratedPath;
        }

        // Catalog is null when it cannot be had (offline with no cache, or unreadable); never throws for network reasons.
        // Curated comes from the network, then the cache, then the copy bundled with the add-on.
        public async Task<(RlCatalog Catalog, CuratedList Curated)> LoadAsync(bool force, CancellationToken ct)
        {
            return (await LoadCatalogAsync(force, ct).ConfigureAwait(false),
                    await LoadCuratedAsync(force, ct).ConfigureAwait(false));
        }

        private async Task<RlCatalog> LoadCatalogAsync(bool force, CancellationToken ct)
        {
            try
            {
                var result = await _fetcher.GetAsync(Constants.CatalogUrl, Constants.CacheMaxAge, force, ct, body =>
                {
                    try { CatalogParser.Parse(body); return true; }
                    catch (CatalogFormatException) { return false; }
                }).ConfigureAwait(false);
                return CatalogParser.Parse(result.Body);
            }
            catch (Exception ex) when (ex is FetchFailedException || ex is CatalogFormatException)
            {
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
