using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Net;

namespace RecompNite.Tests.Net
{
    [TestFixture]
    public class ReleasesClientTests
    {
        private string _dir;
        private FakeHandler _handler;
        // answers for projects' own servers
        private FakeHandler _direct;
        private ReleasesClient _client;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            _handler = new FakeHandler();
            var fetcher = new CachedFetcher(_dir, _handler, () => new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc), "RecompNite/0.0.0-test");
            _direct = new FakeHandler();
            _client = new ReleasesClient(fetcher, new CachedFetcher(_dir, _direct, () => new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc), "RecompNite/0.0.0-test"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private static GhRelease R(string tag, string published, bool pre = false, bool draft = false) =>
            new GhRelease { TagName = tag, PublishedAt = DateTime.Parse(published), Prerelease = pre, Draft = draft };

        [Test]
        public void Latest_SkipsPrereleaseAndDraft()
        {
            var stable = R("v1", "2026-01-01");
            var all = new[] { R("v3-draft", "2026-03-01", draft: true), R("v2-beta", "2026-02-01", pre: true), stable };

            Assert.That(ReleasesClient.Latest(all), Is.SameAs(stable));
        }

        [Test]
        public void Latest_OnlyPrereleases_TakesNewestNonDraft_AndIgnoresListOrder()
        {
            var newest = R("v2-beta", "2026-02-01", pre: true);
            var all = new[] { R("v1-beta", "2026-01-01", pre: true), newest, R("v3-draft", "2026-03-01", draft: true) };

            Assert.That(ReleasesClient.Latest(all), Is.SameAs(newest));
            Assert.That(ReleasesClient.Latest(new GhRelease[0]), Is.Null);
            Assert.That(ReleasesClient.Latest(null), Is.Null);
        }

        [Test]
        public void GetReleases_ParsesGitHubFields_AndDropsNonHttpsAssets()
        {
            _handler.Reply(HttpStatusCode.OK, @"[{""tag_name"":""v1.0"",""name"":""One"",""body"":""notes"",
                ""published_at"":""2026-02-01T10:00:00Z"",""prerelease"":false,""draft"":false,
                ""assets"":[{""name"":""a.zip"",""browser_download_url"":""https://github.com/o/r/a.zip"",""size"":42},
                           {""name"":""b.zip"",""browser_download_url"":""http://github.com/o/r/b.zip"",""size"":1},
                           {""name"":""c.zip"",""browser_download_url"":""file:///c.zip"",""size"":1}]}]");

            var rs = _client.GetReleasesAsync("o/r", false, CancellationToken.None).GetAwaiter().GetResult();

            var r = rs.Single();
            Assert.That(r.TagName, Is.EqualTo("v1.0"));
            Assert.That(r.Body, Is.EqualTo("notes"));
            Assert.That(r.PublishedAt, Is.EqualTo(new DateTime(2026, 2, 1, 10, 0, 0, DateTimeKind.Utc)));
            var a = r.Assets.Single();
            Assert.That(a.Name, Is.EqualTo("a.zip"));
            Assert.That(a.Size, Is.EqualTo(42));
            Assert.That(_handler.Requests.Single().RequestUri.AbsoluteUri,
                Is.EqualTo("https://api.github.com/repos/o/r/releases?per_page=30"));
        }

        [Test]
        public void GetReleases_InvalidRepo_NoRequest()
        {
            var rs = _client.GetReleasesAsync("o/r/../../x?y=z", false, CancellationToken.None).GetAwaiter().GetResult();

            Assert.That(rs, Is.Empty);
            Assert.That(_handler.Requests, Is.Empty);
        }

        [Test]
        public void GetReleases_DotDotRepo_NoRequest()
        {
            var rs = _client.GetReleasesAsync("o/..", false, CancellationToken.None).GetAwaiter().GetResult();

            Assert.That(rs, Is.Empty);
            Assert.That(_handler.Requests, Is.Empty);
        }

        [Test]
        public void GetReleases_NotAnArray_IsAFailedFetch()
        {
            _handler.Reply(HttpStatusCode.OK, @"{""message"":""API rate limit exceeded""}");

            Assert.Throws<FetchFailedException>(() =>
                _client.GetReleasesAsync("o/r", false, CancellationToken.None).GetAwaiter().GetResult());
        }

        // a link's name is free text, so the file name in its address counts too
        [Test]
        public void GetReleases_GitLab_ReadsLinksUnderBothNames()
        {
            _handler.Reply(HttpStatusCode.OK, @"[{""tag_name"":""v1"",""description"":""notes"",""released_at"":""2026-02-01T10:00:00Z"",
                ""assets"":{""links"":[{""name"":""Windows build"",""url"":""https://gitlab.com/files/Game%20win.zip?utm=1""},{""name"":""b"",""url"":""http://x.org/b.zip""}]}}]");

            var r = _client.GetReleasesAsync("gitlab:g/p", false, CancellationToken.None).GetAwaiter().GetResult().Single();

            Assert.That((r.TagName, r.Body), Is.EqualTo(("v1", "notes")));
            Assert.That(r.Assets.Select(a => a.Name), Is.EqualTo(new[] { "Windows build", "Game win.zip" }));
            Assert.That(_handler.Requests.Single().RequestUri.AbsoluteUri, Is.EqualTo("https://gitlab.com/api/v4/projects/g%2Fp/releases?per_page=100"));
        }

        // the fetcher that follows no redirects
        [Test]
        public void GetReleases_OwnServer_AskedDirectly()
        {
            _direct.Reply(HttpStatusCode.OK, @"[{""tag_name"":""v1""}]");

            Assert.That(_client.GetReleasesAsync("forgejo:git.example.org/o/p", false, CancellationToken.None).GetAwaiter().GetResult().Single().TagName, Is.EqualTo("v1"));
            Assert.That(_handler.Requests, Is.Empty);
        }

        [Test]
        public void Latest_OffGitHub_IsTheScannedVersion_NotTheNewest()
        {
            var scanned = R("v1.0", "2026-01-01");
            var all = new[] { R("v2.0", "2026-02-01"), scanned };

            Assert.That(ReleasesClient.Latest(new RlApp { Repo = "gitlab:g/p", Tag = "1.0" }, all), Is.SameAs(scanned));
            Assert.That(ReleasesClient.Latest(new RlApp { Repo = "gitlab:g/p", Tag = "v3.0" }, all), Is.Null);
            Assert.That(ReleasesClient.Latest(new RlApp { Repo = "g/p", Tag = "v1.0" }, all), Is.SameAs(all[0]));
        }
    }
}
