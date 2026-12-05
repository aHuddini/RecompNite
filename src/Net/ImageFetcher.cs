using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RecompNite.Common;
using RecompNite.Library;

namespace RecompNite.Net
{
    // Downloads catalog images (icons, covers, heroes) into a byte cache on disk, for the icon badges and the Recomps
    // view. Only https, before and after redirects; replies are capped in size.
    public class ImageFetcher
    {
        // Tuning
        // catalog icons and covers are 80-250 KB; a larger reply is not an image worth drawing, and the cap bounds what a
        // hostile host can make RecompNite hold in memory
        private const int MaxImageBytes = 4 * 1024 * 1024;
        private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(30);

        private readonly string _cacheDir;
        private readonly HttpClient _http;

        public ImageFetcher(string cacheDir, HttpMessageHandler handler, string userAgent)
        {
            _cacheDir = cacheDir;
            _http = new HttpClient(handler) { Timeout = DownloadTimeout, MaxResponseContentBufferSize = MaxImageBytes };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        }

        // null when the link is not https or the host says the image is not there; throws on anything that may pass
        // (offline, timeout, server error)
        public async Task<byte[]> FetchAsync(string url, CancellationToken ct)
        {
            if (SafeUrl.Https(url) == null) return null;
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
                Directory.CreateDirectory(_cacheDir);
                AtomicFile.WriteAllBytes(path, bytes);
                return bytes;
            }
        }

        public void Forget(string url) => File.Delete(CachePath(url));

        // the oldest files go until the cache holds at most maxBytes
        public void Trim(long maxBytes)
        {
            if (!Directory.Exists(_cacheDir)) return;
            var files = new DirectoryInfo(_cacheDir).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            long total = 0;
            foreach (var f in files)
            {
                total += f.Length;
                if (total <= maxBytes) continue;
                try { f.Delete(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private string CachePath(string url)
        {
            using (var sha = SHA1.Create())
                return Path.Combine(_cacheDir, string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(url)).Select(b => b.ToString("x2"))));
        }
    }
}
