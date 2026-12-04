using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using RecompNite.Catalog;
using RecompNite.Net;

namespace RecompNite.Install
{
    public class ChecksumMismatchException : Exception
    {
        public ChecksumMismatchException(string fileName) : base("The downloaded file does not match its published checksum: " + fileName) { }
    }

    public class NoMatchingAssetException : Exception
    {
        public NoMatchingAssetException() : base("This release has no Windows download for the port.") { }
    }

    public class InstallResult
    {
        public string FilePath { get; set; }
        public GhAsset Asset { get; set; }
        // true only when the catalog published a checksum for this very file and it matched
        public bool Checked { get; set; }
    }

    public class PortInstaller
    {
        // Tuning
        // the download itself has no overall timeout (ports are large); this only covers waiting for the response to start
        private static readonly TimeSpan _responseStartTimeout = TimeSpan.FromSeconds(30);
        private const int CopyBufferSize = 81920;

        private readonly HttpClient _http;
        private readonly string _tempDir;

        public GitHubReleasesClient GitHub { get; }

        public PortInstaller(GitHubReleasesClient gh, HttpMessageHandler handler, string tempDir, string userAgent)
        {
            GitHub = gh;
            _tempDir = tempDir;
            _http = new HttpClient(handler, false) { Timeout = _responseStartTimeout };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        }

        public async Task<InstallResult> DownloadAsync(RlApp app, GhRelease release, IProgress<double> progress, CancellationToken ct)
        {
            string glob = null;
            app?.Assets?.TryGetValue("windows", out glob);
            var asset = AssetMatcher.Match(glob, release?.Assets);
            if (asset == null) throw new NoMatchingAssetException();

            var dir = Path.Combine(_tempDir, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, SafeFileName(asset.Name));
            try
            {
                await DownloadToAsync(asset.BrowserDownloadUrl, path, progress, ct).ConfigureAwait(false);

                RlFile published = null;
                app.Files?.TryGetValue("windows", out published);
                var checkable = published != null && string.Equals(published.Name, asset.Name, StringComparison.Ordinal)
                    && !string.IsNullOrWhiteSpace(published.Sha256);
                if (checkable && !await Task.Run(() => ChecksumVerifier.Verify(path, published.Sha256)).ConfigureAwait(false))
                    throw new ChecksumMismatchException(asset.Name);

                return new InstallResult { FilePath = path, Asset = asset, Checked = checkable };
            }
            catch
            {
                try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
        }

        // programName comes from the catalog, so only a plain file name is accepted
        public void PlaceSingleProgram(string file, string folder, string programName)
        {
            if (string.IsNullOrWhiteSpace(programName) || programName == "." || programName == ".."
                || programName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("The program name is not a plain file name: " + programName, nameof(programName));
            Directory.CreateDirectory(folder);
            File.Copy(file, Path.Combine(folder, programName), true);
        }

        private async Task DownloadToAsync(string url, string path, IProgress<double> progress, CancellationToken ct)
        {
            var part = path + ".part";
            try
            {
                using (var response = await _http.SendAsync(new HttpRequestMessage(HttpMethod.Get, url), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    // GitHub redirects to its CDN, and .NET Framework may follow a redirect down to http
                    var finalUri = response.RequestMessage?.RequestUri ?? new Uri(url);
                    if (finalUri.Scheme != Uri.UriSchemeHttps)
                        throw new InvalidOperationException("The download was redirected to an insecure address.");

                    var total = response.Content.Headers.ContentLength;
                    using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = File.Create(part))
                    {
                        var buffer = new byte[CopyBufferSize];
                        long done = 0;
                        int n;
                        while ((n = await input.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            await output.WriteAsync(buffer, 0, n, ct).ConfigureAwait(false);
                            done += n;
                            if (total > 0) progress?.Report(Math.Min(1.0, (double)done / total.Value));
                        }
                    }
                }
                File.Move(part, path);
            }
            catch
            {
                try { File.Delete(part); } catch (IOException) { }
                throw;
            }
        }

        // asset names come from GitHub; anything that is not a plain file name becomes "download" plus its extension if that is plain too
        private static string SafeFileName(string assetName)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var name = (assetName ?? "").Replace('\\', '/');
            name = name.Substring(name.LastIndexOf('/') + 1);
            if (name.Length > 0 && name != "." && name != ".." && name.IndexOfAny(invalid) < 0) return name;

            var dot = name.LastIndexOf('.');
            var ext = dot >= 0 ? name.Substring(dot) : "";
            return "download" + (ext.Length > 1 && ext.Length <= 10 && ext.IndexOfAny(invalid) < 0 ? ext : "");
        }
    }
}
