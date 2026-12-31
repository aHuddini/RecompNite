using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Net;
using RecompNite.Tests.Net;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class PortInstallerTests
    {
        private const string Body = "pretend this is a zip";
        private string _dir;
        private string _temp;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            _temp = Path.Combine(_dir, "temp");
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_dir, true);

        private class Collect : IProgress<double>
        {
            public List<double> Values { get; } = new List<double>();
            public void Report(double value) => Values.Add(value);
        }

        private class FinalUrlHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(Body),
                    RequestMessage = new HttpRequestMessage(HttpMethod.Get, "http://cdn.example/Game.zip")
                });
        }

        private static string Sha(string text) =>
            BitConverter.ToString(SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");

        private static RlApp App(string fileName = "Game-win64.zip", string sha = null, string tag = "v1") => new RlApp
        {
            Tag = tag,
            Assets = new Dictionary<string, string> { { "windows", "Game-*win64.zip" } },
            Files = new Dictionary<string, RlFile> { { "windows", new RlFile { Name = fileName, Sha256 = sha } } }
        };

        private static GhRelease Release(string assetName = "Game-win64.zip", string tag = "v1") => new GhRelease
        {
            TagName = tag,
            Assets = new List<GhAsset> { new GhAsset { Name = assetName, BrowserDownloadUrl = "https://github.com/o/r/releases/download/v1/" + assetName, Size = Body.Length } }
        };

        private PortInstaller Installer(HttpMessageHandler handler) => new PortInstaller(null, handler, _temp, "RecompNite/0.0.0-test");

        [Test]
        public async Task Download_ChecksumMatches_IsChecked_AndReportsProgress()
        {
            var progress = new Collect();
            var result = await Installer(new FakeHandler().Reply(HttpStatusCode.OK, Body))
                .DownloadAsync(App("Game-1.0-win64.zip", Sha(Body).ToLowerInvariant()), Release("Game-1.0-win64.zip"), progress, CancellationToken.None);

            Assert.That(result.Checked, Is.True);
            Assert.That(File.ReadAllText(result.FilePath), Is.EqualTo(Body));
            Assert.That(Path.GetFileName(result.FilePath), Is.EqualTo("Game-1.0-win64.zip"));
            Assert.That(progress.Values[progress.Values.Count - 1], Is.EqualTo(1.0));
        }

        [Test]
        public void Download_ChecksumMismatch_DeletesAndThrows()
        {
            var installer = Installer(new FakeHandler().Reply(HttpStatusCode.OK, Body));

            Assert.ThrowsAsync<ChecksumMismatchException>(() =>
                installer.DownloadAsync(App(sha: new string('0', 64)), Release(), null, CancellationToken.None));

            Assert.That(Directory.GetFiles(_temp, "*", SearchOption.AllDirectories), Is.Empty);
        }

        // GitHub's own checksum: enough to refuse a broken file, not enough to call the port checked
        [Test]
        public async Task Download_CommunityPort_ComparedWithGitHubsChecksum_NeverChecked()
        {
            var app = App();
            app.Files = null;
            app.Community = true;
            var release = Release();
            release.Assets[0].Digest = "sha256:" + Sha(Body).ToLowerInvariant();

            var result = await Installer(new FakeHandler().Reply(HttpStatusCode.OK, Body)).DownloadAsync(app, release, null, CancellationToken.None);
            Assert.That((result.Checked, result.MatchedGitHub), Is.EqualTo((false, true)));
            Directory.Delete(_temp, true);

            release.Assets[0].Digest = "sha256:" + new string('0', 64);
            Assert.ThrowsAsync<ChecksumMismatchException>(() =>
                Installer(new FakeHandler().Reply(HttpStatusCode.OK, Body)).DownloadAsync(app, release, null, CancellationToken.None));
            Assert.That(Directory.GetFiles(_temp, "*", SearchOption.AllDirectories), Is.Empty);
        }

        [Test]
        public async Task Download_NamesDiffer_NotChecked()
        {
            var result = await Installer(new FakeHandler().Reply(HttpStatusCode.OK, Body))
                .DownloadAsync(App(fileName: "Other.zip", sha: new string('0', 64)), Release(), null, CancellationToken.None);

            Assert.That(result.Checked, Is.False);
            Assert.That(File.Exists(result.FilePath), Is.True);
        }

        [Test]
        public async Task Download_SameNameNewerRelease_NotChecked_NoThrow()
        {
            // the catalog's hash belongs to its own release; a later release reuses the asset name
            var result = await Installer(new FakeHandler().Reply(HttpStatusCode.OK, Body))
                .DownloadAsync(App(sha: new string('0', 64), tag: "v1"), Release(tag: "v2"), null, CancellationToken.None);

            Assert.That(result.Checked, Is.False);
            Assert.That(File.Exists(result.FilePath), Is.True);
        }

        [Test]
        public void Download_SameNameSameTagIgnoringV_WrongHash_Throws()
        {
            var installer = Installer(new FakeHandler().Reply(HttpStatusCode.OK, Body));

            Assert.ThrowsAsync<ChecksumMismatchException>(() =>
                installer.DownloadAsync(App(sha: new string('0', 64), tag: "1"), Release(tag: "V1"), null, CancellationToken.None));
        }

        [Test]
        public void Download_NoMatchingAsset_Throws()
        {
            var installer = Installer(new FakeHandler());

            Assert.ThrowsAsync<NoMatchingAssetException>(() =>
                installer.DownloadAsync(App(), Release("Game-linux.tar.gz"), null, CancellationToken.None));
        }

        [Test]
        public void Download_RedirectedToHttp_Throws()
        {
            var installer = Installer(new FinalUrlHandler());

            Assert.ThrowsAsync<InvalidOperationException>(() =>
                installer.DownloadAsync(App(), Release(), null, CancellationToken.None));
            Assert.That(Directory.GetFiles(_temp, "*", SearchOption.AllDirectories), Is.Empty);
        }

        [Test]
        public async Task Download_UnsafeAssetName_FallsBackToPlainFileName()
        {
            var app = App();
            app.Assets["windows"] = "*";
            var result = await Installer(new FakeHandler().Reply(HttpStatusCode.OK, Body))
                .DownloadAsync(app, Release("..\\evil|.zip"), null, CancellationToken.None);

            Assert.That(Path.GetFileName(result.FilePath), Is.EqualTo("download.zip"));
            Assert.That(Path.GetFullPath(result.FilePath), Does.StartWith(Path.GetFullPath(_temp)));
        }

        [Test]
        public async Task Download_PrefersAssetNamedInCatalog()
        {
            var handler = new FakeHandler().Reply(HttpStatusCode.OK, Body);
            var release = Release("Game-evil-win64.zip");
            release.Assets.Add(new GhAsset { Name = "Game-1.0-win64.zip", BrowserDownloadUrl = "https://github.com/o/r/releases/download/v1/Game-1.0-win64.zip" });

            var result = await Installer(handler).DownloadAsync(App("Game-1.0-win64.zip", Sha(Body)), release, null, CancellationToken.None);

            Assert.That(result.Asset.Name, Is.EqualTo("Game-1.0-win64.zip"));
            Assert.That(handler.Requests[0].RequestUri.AbsolutePath, Does.EndWith("/Game-1.0-win64.zip"));
        }

        // a stream that stalls inside Read and, like a real socket, ignores the token until it is disposed
        private class StallingStream : Stream
        {
            public ManualResetEventSlim Reading { get; } = new ManualResetEventSlim();
            private readonly ManualResetEventSlim _disposed = new ManualResetEventSlim();
            // some stacks report the disposed connection as end of data instead of an error
            public bool EndsOnDispose { get; set; }

            public override int Read(byte[] buffer, int offset, int count)
            {
                Reading.Set();
                _disposed.Wait();
                if (EndsOnDispose) return 0;
                throw new ObjectDisposedException("stream");
            }

            protected override void Dispose(bool disposing) { _disposed.Set(); base.Dispose(disposing); }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        private class StallingHandler : HttpMessageHandler
        {
            public StallingStream Stream { get; } = new StallingStream();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(Stream) });
        }

        [Test]
        public async Task Download_CancelledMidRead_Throws_AndRemovesFolder()
        {
            var handler = new StallingHandler();
            var cts = new CancellationTokenSource();
            var task = Installer(handler).DownloadAsync(App(), Release(), null, cts.Token);

            Assert.That(handler.Stream.Reading.Wait(TimeSpan.FromSeconds(10)), Is.True);
            cts.Cancel();

            Assert.CatchAsync<OperationCanceledException>(async () => await task);
            Assert.That(Directory.GetDirectories(_temp), Is.Empty);
            await Task.CompletedTask;
        }

        [Test]
        public async Task Download_CancelledAndReadEndsEarly_Throws_AndRemovesFolder()
        {
            var handler = new StallingHandler();
            handler.Stream.EndsOnDispose = true;
            var cts = new CancellationTokenSource();
            var task = Installer(handler).DownloadAsync(App(), Release(), null, cts.Token);

            Assert.That(handler.Stream.Reading.Wait(TimeSpan.FromSeconds(10)), Is.True);
            cts.Cancel();

            Assert.CatchAsync<OperationCanceledException>(async () => await task);
            Assert.That(Directory.GetDirectories(_temp), Is.Empty);
            await Task.CompletedTask;
        }

        private class ShortBodyHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                var content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes("abc")));
                content.Headers.ContentLength = 100;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
            }
        }

        [Test]
        public void Download_BodyShorterThanContentLength_Throws_AndRemovesFolder()
        {
            var installer = Installer(new ShortBodyHandler());

            Assert.ThrowsAsync<InvalidDataException>(() => installer.DownloadAsync(App(), Release(), null, CancellationToken.None));
            Assert.That(Directory.GetDirectories(_temp), Is.Empty);
        }

        // HttpClient reports its own timeout as a cancellation the player never asked for
        [Test]
        public void Download_TimedOut_IsReportedAsATimeout()
        {
            var installer = Installer(new FakeHandler().Throw(new TaskCanceledException()));

            var error = Assert.CatchAsync<OperationCanceledException>(() => installer.DownloadAsync(App(), Release(), null, CancellationToken.None));

            StringAssert.Contains("did not answer in time", PortInstaller.FailureReason(error, null));
        }

        [Test]
        public void PlaceSingleProgram_CopiesFile_AndOverwrites()
        {
            var src = Path.Combine(_dir, "Game.exe");
            File.WriteAllText(src, "new");
            var folder = Path.Combine(_dir, "install");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Game.exe"), "old");

            Installer(new FakeHandler()).PlaceSingleProgram(src, folder, "Game.exe");

            Assert.That(File.ReadAllText(Path.Combine(folder, "Game.exe")), Is.EqualTo("new"));
        }

        [TestCase("..\\Game.exe")]
        [TestCase("sub/Game.exe")]
        [TestCase("..")]
        [TestCase("C:Game.exe")]
        [TestCase("")]
        public void PlaceSingleProgram_RejectsPathInName(string name)
        {
            var src = Path.Combine(_dir, "Game.exe");
            File.WriteAllText(src, "x");

            Assert.Throws<ArgumentException>(() => Installer(new FakeHandler()).PlaceSingleProgram(src, Path.Combine(_dir, "install"), name));
            Assert.That(Directory.Exists(Path.Combine(_dir, "install")), Is.False);
        }

        // GitLab's link name may lack the file's ending; the file is kept under the scanned name
        [Test]
        public async Task Download_OffGitHub_ScannedFile_IsChecked()
        {
            var app = App("Game-win64.zip", Sha(Body));
            app.Repo = "gitlab:g/p";

            var result = await Installer(new FakeHandler().Reply(HttpStatusCode.OK, Body)).DownloadAsync(app, Release("Game-win64"), null, CancellationToken.None);

            Assert.That((result.Checked, Path.GetFileName(result.FilePath)), Is.EqualTo((true, "Game-win64.zip")));
        }

        // on GitHub each of these would still install, unchecked
        [TestCase("Game-win64.zip", "v2", true)]
        [TestCase("Game-2-win64.zip", "v1", true)]
        [TestCase("Game-win64.zip", "v1", false)]
        public void Download_OffGitHub_AnythingButTheScannedFile_IsRefusedBeforeDownloading(string assetName, string tag, bool hasChecksum)
        {
            var app = App(sha: hasChecksum ? Sha(Body) : null);
            app.Repo = "forgejo:git.example.org/o/p";
            var http = new FakeHandler().Reply(HttpStatusCode.OK, Body);

            Assert.ThrowsAsync<ScannedVersionMissingException>(() =>
                Installer(http).DownloadAsync(app, Release(assetName, tag), null, CancellationToken.None));
            Assert.That(http.Requests, Is.Empty);
        }
    }
}
