using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RecompNite.Common;

namespace RecompNite.Net
{
    public class FetchFailedException : Exception
    {
        public FetchFailedException(string message, Exception inner = null) : base(message, inner) { }
    }

    public class CachedFetcher
    {
        // Tuning
        private static readonly TimeSpan _firstBackOff = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan _maxBackOff = TimeSpan.FromHours(1);
        private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(30);

        private class CacheMeta
        {
            [JsonProperty("etag")] public string ETag { get; set; }
            [JsonProperty("fetchedUtc")] public DateTime FetchedUtc { get; set; }
            // the address that served the body; its ETag means nothing to another source. Null in caches from before mirrors.
            [JsonProperty("source")] public string Source { get; set; }
        }

        private class BackOff
        {
            public DateTime Until;
            public TimeSpan Delay;
        }

        private readonly string _cacheDir;
        private readonly Func<DateTime> _utcNow;
        private readonly HttpClient _http;
        // one back-off per host: a host that is rate limiting us is rate limiting every URL on it
        private readonly Dictionary<string, BackOff> _backOffs = new Dictionary<string, BackOff>();
        private readonly object _lock = new object();

        public CachedFetcher(string cacheDir, HttpMessageHandler handler, Func<DateTime> utcNow, string userAgent)
        {
            _cacheDir = cacheDir;
            _utcNow = utcNow;
            _http = new HttpClient(handler, false) { Timeout = _requestTimeout };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        }

        // isValid screens a 200 body before it replaces the cache; a rejected body counts as a failed fetch
        public Task<FetchResult> GetAsync(string url, TimeSpan maxAge, bool force, CancellationToken ct,
            Func<string, bool> isValid = null) => GetAsync(new[] { url }, maxAge, force, ct, isValid);

        // urls: the source, then mirrors of it. A mirror is asked only when the sources before it failed; all share the
        // first url's cache, so a mirror's answer is used until the next refresh like the source's.
        public async Task<FetchResult> GetAsync(IReadOnlyList<string> urls, TimeSpan maxAge, bool force, CancellationToken ct,
            Func<string, bool> isValid = null)
        {
            var (bodyPath, metaPath) = CachePaths(urls[0]);
            var cached = ReadCache(bodyPath, metaPath, out var meta);

            if (cached != null && !force && _utcNow() - meta.FetchedUtc < maxAge)
                return new FetchResult { Body = cached, FromCache = true, Source = meta.Source ?? urls[0] };

            var reasons = new List<string>();
            Exception inner = null;
            foreach (var url in urls)
            {
                var host = new Uri(url).Host;
                if (IsBackedOff(host))
                {
                    reasons.Add(host + ": backing off after an earlier failure");
                    continue;
                }

                // a cache from before mirrors were recorded came from the first url
                var etag = cached != null && (meta.Source ?? urls[0]) == url ? meta.ETag : null;
                HttpResponseMessage response;
                try
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, url);
                    if (!string.IsNullOrEmpty(etag)) request.Headers.TryAddWithoutValidation("If-None-Match", etag);
                    response = await _http.SendAsync(request, ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
                {
                    RecordFailure(host, null);
                    reasons.Add(host + ": " + ex.Message);
                    inner = ex;
                    continue;
                }

                using (response)
                {
                    if (response.StatusCode == HttpStatusCode.NotModified && etag != null)
                    {
                        meta.FetchedUtc = _utcNow();
                        WriteFile(metaPath, JsonConvert.SerializeObject(meta));
                        ClearBackOff(host);
                        return new FetchResult { Body = cached, FromCache = true, Source = url };
                    }

                    if (response.IsSuccessStatusCode)
                    {
                        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (isValid == null || isValid(body))
                        {
                            Directory.CreateDirectory(_cacheDir);
                            WriteFile(bodyPath, body);
                            WriteFile(metaPath, JsonConvert.SerializeObject(new CacheMeta
                            {
                                ETag = response.Headers.ETag?.ToString(),
                                FetchedUtc = _utcNow(),
                                Source = url
                            }));
                            ClearBackOff(host);
                            return new FetchResult { Body = body, Source = url };
                        }
                        RecordFailure(host, null);
                        reasons.Add(host + ": the response was not usable");
                        continue;
                    }

                    var code = (int)response.StatusCode;
                    if (code == 403 || code == 408 || code == 429 || code >= 500)
                        RecordFailure(host, RetryAfter(response));
                    reasons.Add(host + ": HTTP " + code);
                }
            }

            return StaleOrThrow(cached, meta?.Source ?? urls[0], urls[0], string.Join("; ", reasons), inner);
        }

        // whether a copy of url is on disk, however old
        public bool HasCache(string url)
        {
            var (bodyPath, metaPath) = CachePaths(url);
            return File.Exists(bodyPath) && File.Exists(metaPath);
        }

        private (string Body, string Meta) CachePaths(string url)
        {
            string key;
            using (var sha = SHA1.Create()) key = ToHex(sha.ComputeHash(Encoding.UTF8.GetBytes(url)));
            return (Path.Combine(_cacheDir, key + ".body"), Path.Combine(_cacheDir, key + ".meta.json"));
        }

        private FetchResult StaleOrThrow(string cached, string cachedSource, string url, string reason, Exception inner)
        {
            if (cached != null) return new FetchResult { Body = cached, FromCache = true, Stale = true, Source = cachedSource, Reason = reason };
            throw new FetchFailedException("Could not fetch " + url + " and nothing is cached: " + reason, inner);
        }

        private bool IsBackedOff(string host)
        {
            lock (_lock) return _backOffs.TryGetValue(host, out var b) && _utcNow() < b.Until;
        }

        private void ClearBackOff(string host)
        {
            lock (_lock) _backOffs.Remove(host);
        }

        private void RecordFailure(string host, TimeSpan? retryAfter)
        {
            lock (_lock)
            {
                _backOffs.TryGetValue(host, out var b);
                var delay = b == null ? _firstBackOff : TimeSpan.FromTicks(Math.Min(b.Delay.Ticks * 2, _maxBackOff.Ticks));
                var wait = retryAfter.HasValue && retryAfter.Value > delay ? retryAfter.Value : delay;
                _backOffs[host] = new BackOff { Delay = delay, Until = _utcNow() + wait };
            }
        }

        private TimeSpan? RetryAfter(HttpResponseMessage response)
        {
            var h = response.Headers.RetryAfter;
            if (h == null) return null;
            if (h.Delta.HasValue) return h.Delta;
            if (h.Date.HasValue) return h.Date.Value.UtcDateTime - _utcNow();
            return null;
        }

        private static string ReadCache(string bodyPath, string metaPath, out CacheMeta meta)
        {
            meta = null;
            try
            {
                if (!File.Exists(bodyPath) || !File.Exists(metaPath)) return null;
                meta = JsonConvert.DeserializeObject<CacheMeta>(File.ReadAllText(metaPath));
                if (meta == null) return null;
                meta.FetchedUtc = DateTime.SpecifyKind(meta.FetchedUtc, DateTimeKind.Utc);
                return File.ReadAllText(bodyPath);
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException)
            {
                // an unreadable cache is no cache
                meta = null;
                return null;
            }
        }

        private static void WriteFile(string path, string text)
        {
            try { AtomicFile.WriteAllText(path, text); }
            catch (IOException) { /* caching is best effort */ }
        }

        private static string ToHex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }
}
