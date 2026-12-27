using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using Newtonsoft.Json;
using NUnit.Framework;
using System.Linq;
using RecompNite.Catalog;
using RecompNite.Common;
using RecompNite.Curated;
using RecompNite.Net;
using RecompNite.Tests.Net;

namespace RecompNite.Tests.Catalog
{
    [TestFixture]
    public class CatalogServiceTests
    {
        private string _dir;
        private string _bundled;
        private FakeHandler _handler;
        private CatalogService _service;

        private static string RepoFile(params string[] parts)
        {
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "RecompNite.sln"))) dir = dir.Parent;
            return Path.Combine(dir.FullName, Path.Combine(parts));
        }

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            _handler = new FakeHandler();
            var fetcher = new CachedFetcher(_dir, _handler, () => new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc), "RecompNite/test");
            // the add-on's catalog folder, with curated.json and, only where a test ships one, no snapshot
            _bundled = _dir + "-bundled";
            Directory.CreateDirectory(_bundled);
            File.Copy(RepoFile("catalog", "curated.json"), Path.Combine(_bundled, "curated.json"));
            _service = new CatalogService(fetcher, _bundled);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            if (Directory.Exists(_bundled)) Directory.Delete(_bundled, true);
        }

        private static string Sample() => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "catalog-sample.json"));

        private void ShipSnapshot() => File.WriteAllText(Path.Combine(_bundled, "pc-catalog.json"), Sample());

        private (RlCatalog Catalog, CuratedList Curated) Load() =>
            _service.LoadAsync(false, CancellationToken.None).GetAwaiter().GetResult();

        [Test]
        public void Load_OfflineNoCache_UsesBundledCurated()
        {
            _handler.Throw(new HttpRequestException("offline")).Throw(new HttpRequestException("offline")).Throw(new HttpRequestException("offline"));

            var (catalog, curated) = Load();

            Assert.That(catalog, Is.Null);
            Assert.That(curated.Titles.Count, Is.EqualTo(BundledCount()));
        }

        // an online list from before community ports leaves the shipped ones in place; one that has the key decides, even empty
        [TestCase("{\"version\":1,\"titles\":[]}", true)]
        [TestCase("{\"version\":1,\"titles\":[],\"community\":[]}", false)]
        public void Load_CommunityPorts_OnlineListDecides_ElseTheShippedOnes(string online, bool shipped)
        {
            File.WriteAllText(Path.Combine(_bundled, "curated.json"), "{\"version\":1,\"titles\":[{\"app\":\"x\"}],\"community\":[{\"id\":\"community-port\","
                + "\"name\":\"Port\",\"game\":\"A Game\",\"origin\":\"pc\",\"repo\":\"maker/port\",\"asset\":\"Port-*.zip\"}]}");
            _handler.Reply(HttpStatusCode.OK, Sample()).Reply(HttpStatusCode.OK, online)
                .Throw(new HttpRequestException("offline")).Throw(new HttpRequestException("offline"));

            var (catalog, curated) = Load();

            Assert.That(catalog.Apps.Any(a => a.Id == "community-port"), Is.EqualTo(shipped));
            Assert.That(curated.Titles, Is.Empty, "the picks still come from the online list");
        }

        [Test]
        public void Load_Online_ReturnsCatalogAndNetworkCurated()
        {
            var sample = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "catalog-sample.json"));
            _handler.Reply(HttpStatusCode.OK, sample).Reply(HttpStatusCode.OK, "{\"version\":1,\"titles\":[{\"app\":\"x\"}]}");

            var (catalog, curated) = Load();

            Assert.That(catalog.Apps, Is.Not.Empty);
            Assert.That(curated.Titles.Count, Is.EqualTo(1));
        }

        [Test]
        public void Load_UnparseableCatalog_IsNullAndCuratedStillLoads()
        {
            _handler.Reply(HttpStatusCode.OK, "<html>captive portal</html>").Reply(HttpStatusCode.NotFound).Throw(new HttpRequestException("offline"));

            var (catalog, curated) = Load();

            Assert.That(catalog, Is.Null);
            Assert.That(curated.Titles.Count, Is.EqualTo(BundledCount()));
        }

        [Test]
        public void Load_NothingCached_UsesTheShippedSnapshots_WithoutFetchingTheCatalogOrRecompHaven()
        {
            ShipSnapshot();
            File.WriteAllText(Path.Combine(_bundled, Constants.BundledHavenFile), Haven("Zelda64Recomp/Zelda64Recomp"));
            _handler.Reply(HttpStatusCode.OK, "{\"version\":1,\"titles\":[]}");

            var (catalog, _) = Load();

            Assert.That(catalog.Apps.Single(a => a.Id == "zelda64recomp").Haven.Quality, Is.EqualTo("A"));
            Assert.That(_handler.Requests.Select(r => r.RequestUri.AbsoluteUri), Is.EqualTo(new[] { Constants.CuratedUrl }));
        }

        [Test]
        public void Load_RecompHavenUnreadable_TheCatalogStillLoadsWithoutGrades()
        {
            _handler.Reply(HttpStatusCode.OK, Sample()).Reply(HttpStatusCode.OK, "{\"version\":1,\"titles\":[]}")
                .Reply(HttpStatusCode.OK, "<html>maintenance</html>").Reply(HttpStatusCode.NotFound);

            var (catalog, _) = Load();

            Assert.That(catalog.Apps, Is.Not.Empty);
            Assert.That(catalog.Apps.All(a => a.Haven == null), Is.True);
        }

        [Test]
        public void Load_RecompHavenOnline_GradesThePortsItShares()
        {
            _handler.Reply(HttpStatusCode.OK, Sample()).Reply(HttpStatusCode.OK, "{\"version\":1,\"titles\":[]}")
                .Reply(HttpStatusCode.OK, Haven("https://github.com/zelda64recomp/zelda64recomp"));

            var (catalog, _) = Load();

            Assert.That(catalog.Apps.Single(a => a.Id == "zelda64recomp").Haven.Quality, Is.EqualTo("A"));
            Assert.That(catalog.Apps.Count(a => a.Haven != null), Is.EqualTo(1));
        }

        private static string Haven(string repo) =>
            "/* header */\nwindow.RECOMPHAVEN_META = {\"snapshot\": \"2026-12-10\"};\n\nwindow.RECOMPS = [\n" +
            "{\"id\": \"zelda\", \"title\": \"Majora's Mask\", \"repo\": \"" + repo + "\", \"stage\": \"released\", \"quality\": \"A\"}\n];\n";

        [Test]
        public void Load_FetchedCopy_WinsOverTheShippedSnapshot()
        {
            ShipSnapshot();
            _handler.Reply(HttpStatusCode.OK, "{\"catalogVersion\":1,\"apps\":[]}").Reply(HttpStatusCode.OK, "{\"version\":1,\"titles\":[],\"community\":[]}");
            _service.LoadAsync(true, CancellationToken.None).GetAwaiter().GetResult();

            var (catalog, _) = Load();

            Assert.That(catalog.Apps, Is.Empty);
        }

        [Test]
        public void Load_RecompLauncherDown_TheMirrorServes()
        {
            _handler.Reply(HttpStatusCode.ServiceUnavailable).Reply(HttpStatusCode.OK, Sample()).Reply(HttpStatusCode.OK, "{\"version\":1,\"titles\":[]}");

            var (catalog, _) = Load();

            Assert.That(catalog.Apps, Is.Not.Empty);
            Assert.That(_handler.Requests[1].RequestUri.AbsoluteUri, Is.EqualTo(Constants.CatalogMirrorUrl));
        }

        [Test]
        public void BundledCurated_EveryEntryNamesAnAppOrATitle()
        {
            var curated = JsonConvert.DeserializeObject<CuratedList>(File.ReadAllText(RepoFile("catalog", "curated.json")));

            Assert.That(curated.Version, Is.EqualTo(1));
            Assert.That(curated.Titles, Is.Not.Empty);
            Assert.That(curated.Titles.All(t => !string.IsNullOrEmpty(t.App) || !string.IsNullOrEmpty(t.Title)), Is.True);
        }

        [Test]
        public void Curated_DeserialisesWithEveryField()
        {
            var curated = JsonConvert.DeserializeObject<CuratedList>(
                "{\"version\":1,\"titles\":[{\"app\":\"opentricky\",\"pick\":\"opentricky\"},{\"title\":\"super-mario-64\",\"addProjects\":[\"sm64coopdx\"]}]}");

            Assert.That(curated.Version, Is.EqualTo(1));
            Assert.That(curated.Titles[0].App, Is.EqualTo("opentricky"));
            Assert.That(curated.Titles[0].Pick, Is.EqualTo("opentricky"));
            Assert.That(curated.Titles[1].Title, Is.EqualTo("super-mario-64"));
            Assert.That(curated.Titles[1].AddProjects, Is.EqualTo(new[] { "sm64coopdx" }));
        }

        // the shipped list's size, so these tests follow the owner's picks instead of pinning them
        private static int BundledCount() =>
            JsonConvert.DeserializeObject<CuratedList>(File.ReadAllText(RepoFile("catalog", "curated.json"))).Titles.Count;
    }
}
