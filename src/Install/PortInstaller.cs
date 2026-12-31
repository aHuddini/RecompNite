using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using RecompNite.Catalog;
using RecompNite.Library;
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

    // off GitHub only the scanned file will do, and the project no longer offers it
    public class ScannedVersionMissingException : Exception
    {
        public ScannedVersionMissingException() : base("The project no longer offers the version RecompLauncher scanned.") { }
    }

    public class InstallResult
    {
        public string FilePath { get; set; }
        public GhAsset Asset { get; set; }
        // true only when the catalog published a checksum for this very file and it matched
        public bool Checked { get; set; }
        // a community port whose file matched GitHub's checksum: it arrived whole, which says nothing about what is in it
        public bool MatchedGitHub { get; set; }
    }

    public class PortInstaller
    {
        // Tuning
        // the download itself has no overall timeout (ports are large); this only covers waiting for the response to start
        private static readonly TimeSpan _responseStartTimeout = TimeSpan.FromSeconds(30);
        private const int CopyBufferSize = 81920;
        // progress is reported per whole percent so a fast download does not flood the UI thread
        private const double ProgressStep = 0.01;

        private const string DigestPrefix = "sha256:";

        private readonly HttpClient _http;
        private readonly string _tempDir;

        public ReleasesClient Releases { get; }

        public PortInstaller(ReleasesClient releases, HttpMessageHandler handler, string tempDir, string userAgent)
        {
            Releases = releases;
            _tempDir = tempDir;
            _http = new HttpClient(handler, false) { Timeout = _responseStartTimeout };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        }

        public async Task<InstallResult> DownloadAsync(RlApp app, GhRelease release, IProgress<double> progress, CancellationToken ct)
        {
            RlFile published = null;
            app?.Files?.TryGetValue("windows", out published);
            string glob = null;
            app?.Assets?.TryGetValue("windows", out glob);
            // the file the catalog vouches for wins over whatever else the glob would also pick in this release
            var asset = published?.Name == null ? null
                : release?.Assets?.FirstOrDefault(a => a != null && string.Equals(a.Name, published.Name, StringComparison.Ordinal));
            // the catalog's hash belongs to the release it lists; a later release may reuse the file name
            var scanned = !string.IsNullOrWhiteSpace(published?.Sha256) && UpdateService.SameTag(app.Tag, release?.TagName);
            if (ScanPolicy.OnlyScannedVersion(app))
            {
                asset = asset ?? WithoutEnding(published?.Name, release);
                if (asset == null || !scanned) throw new ScannedVersionMissingException();
            }
            asset = asset ?? AssetMatcher.Match(glob, release?.Assets);
            if (asset == null) throw new NoMatchingAssetException();

            var dir = Path.Combine(_tempDir, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, SafeFileName(asset.Name));
            try
            {
                await DownloadToAsync(asset.BrowserDownloadUrl, path, progress, ct).ConfigureAwait(false);

                var checkable = scanned && string.Equals(published.Name, asset.Name, StringComparison.Ordinal);
                if (checkable && !await Task.Run(() => ChecksumVerifier.Verify(path, published.Sha256)).ConfigureAwait(false))
                    throw new ChecksumMismatchException(asset.Name);

                // no catalog vouches for a community port's file, so GitHub's checksum is what there is to compare
                var digest = app.Community && asset.Digest?.StartsWith(DigestPrefix, StringComparison.OrdinalIgnoreCase) == true
                    ? asset.Digest.Substring(DigestPrefix.Length) : null;
                if (digest != null && !await Task.Run(() => ChecksumVerifier.Verify(path, digest)).ConfigureAwait(false))
                    throw new ChecksumMismatchException(asset.Name);

                return new InstallResult { FilePath = path, Asset = asset, Checked = checkable, MatchedGitHub = digest != null };
            }
            catch
            {
                try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
        }

        // what the player is told when a download did not finish; a cancellation they did not ask for is a timeout
        public static string FailureReason(Exception error, RlApp app)
        {
            var host = RepoAddress.Parse(app?.Repo)?.HostName ?? "GitHub";
            return error is FetchFailedException ? host + " could not be reached. Check the connection and try again."
                : error is HttpRequestException ? "The download failed. Check the connection and try again."
                : error is OperationCanceledException ? host + " did not answer in time. Check the connection and try again."
                : error.Message;
        }

        // GitLab's link names are free text: some are the file's name without its ending
        private static GhAsset WithoutEnding(string fileName, GhRelease release)
        {
            var link = fileName == null ? null
                : release?.Assets?.FirstOrDefault(a => a?.Name != null && a.Name + Path.GetExtension(fileName) == fileName);
            return link == null ? null : new GhAsset { Name = fileName, BrowserDownloadUrl = link.BrowserDownloadUrl };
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
                    // on .NET Framework a read blocked on a stalled socket ignores the token; disposing the response is what ends it
                    using (ct.Register(() => response.Dispose()))
                    using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = File.Create(part))
                    {
                        var buffer = new byte[CopyBufferSize];
                        long done = 0;
                        double reported = 0;
                        int n;
                        while ((n = await input.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            await output.WriteAsync(buffer, 0, n, ct).ConfigureAwait(false);
                            done += n;
                            if (total > 0)
                            {
                                var fraction = Math.Min(1.0, (double)done / total.Value);
                                if (fraction - reported >= ProgressStep) { reported = fraction; progress?.Report(fraction); }
                            }
                        }
                        // a disposed response can end the read as plain end-of-data, which must not pass as a finished download
                        ct.ThrowIfCancellationRequested();
                        if (total.HasValue && done != total.Value)
                            throw new InvalidDataException("The download ended before the whole file arrived.");
                        if (total > 0) progress?.Report(1.0);
                    }
                }
                File.Move(part, path);
            }
            catch (Exception ex)
            {
                try { File.Delete(part); } catch (IOException) { }
                // the disposed response surfaces as ObjectDisposed or IO errors; the caller asked for a cancel
                if (ct.IsCancellationRequested && !(ex is OperationCanceledException)) throw new OperationCanceledException(ct);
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
