using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using Newtonsoft.Json;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Net;
using RecompNite.Tests.Net;

namespace RecompNite.Tests.Catalog
{
    [TestFixture]
    public class CatalogServiceTests
    {
        private string _dir;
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
            _service = new CatalogService(fetcher, RepoFile("catalog", "curated.json"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private (RlCatalog Catalog, CuratedList Curated) Load() =>
            _service.LoadAsync(false, CancellationToken.None).GetAwaiter().GetResult();

        [Test]
        public void Load_OfflineNoCache_UsesBundledCurated()
        {
            _handler.Throw(new HttpRequestException("offline")).Throw(new HttpRequestException("offline"));

            var (catalog, curated) = Load();

            Assert.That(catalog, Is.Null);
            Assert.That(curated.Titles.Count, Is.EqualTo(3));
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
            _handler.Reply(HttpStatusCode.OK, "<html>captive portal</html>").Throw(new HttpRequestException("offline"));

            var (catalog, curated) = Load();

            Assert.That(catalog, Is.Null);
            Assert.That(curated.Titles.Count, Is.EqualTo(3));
        }

        [Test]
        public void BundledCurated_DeserialisesWithEveryField()
        {
            var curated = JsonConvert.DeserializeObject<CuratedList>(File.ReadAllText(RepoFile("catalog", "curated.json")));

            Assert.That(curated.Version, Is.EqualTo(1));
            Assert.That(curated.Titles[0].App, Is.EqualTo("opentricky"));
            Assert.That(curated.Titles[0].Pick, Is.EqualTo("opentricky"));
            Assert.That(curated.Titles[1].Title, Is.EqualTo("super-mario-64"));
            Assert.That(curated.Titles[1].AddProjects, Is.EqualTo(new[] { "sm64coopdx" }));
        }
    }
}
