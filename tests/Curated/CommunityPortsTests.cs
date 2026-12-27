using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Library;

namespace RecompNite.Tests.Curated
{
    [TestFixture]
    public class CommunityPortsTests
    {
        private static JObject Entry(string id = "community-port", string game = "A Game", string origin = "pc", string repo = "maker/port") => new JObject
        {
            ["id"] = id, ["name"] = "Port", ["game"] = game, ["origin"] = origin, ["repo"] = repo, ["asset"] = "Port-*-win64.zip", ["start"] = "port.exe"
        };

        private static RlApp Listed(string id, string repo, int stars = 0, bool windows = true) => new RlApp
        {
            Id = id, Name = id, Game = "A Game", Origin = "pc", Repo = repo, Stars = stars,
            Systems = new List<string> { windows ? "windows" : "linux" },
            Assets = new Dictionary<string, string> { [windows ? "windows" : "linux"] = id + ".zip" }
        };

        private static RlCatalog Catalog(params RlApp[] apps) => new RlCatalog { Apps = apps.ToList() };

        private static IReadOnlyList<LibraryEntry> Build(RlCatalog catalog) => LibraryBuilder.Build(catalog, new CuratedList(), true);

        [Test]
        public void Merge_APort_BecomesAnInstallableGame()
        {
            var catalog = Catalog();

            Assert.That(CommunityPorts.Merge(catalog, new JArray(Entry())), Is.Zero);

            var game = Build(catalog).Single();
            Assert.That((game.Name, game.CommunityOnly, game.DefaultProjectId), Is.EqualTo(("A Game", true, "community-port")));
        }

        // the list is fetched, and one bad entry must not cost the player the others
        [TestCase("name", null)]
        [TestCase("asset", "")]
        [TestCase("repo", "https://evil.example/x")]
        [TestCase("repo", "../..")]
        [TestCase("game", "!!!")]
        public void Merge_ABadEntry_IsLeftOut_TheOthersStay(string field, string value)
        {
            var bad = Entry("community-bad");
            bad[field] = value;
            var catalog = Catalog();

            Assert.That(CommunityPorts.Merge(catalog, new JArray(bad, "text", 5, null, Entry())), Is.EqualTo(4));
            Assert.That(catalog.Apps.Select(a => a.Id), Is.EqualTo(new[] { "community-port" }));
        }

        [TestCase("{\"titles\":[{\"app\":\"x\"}]}", 0)]
        [TestCase("{\"titles\":[{\"app\":\"x\"}],\"community\":null}", 0)]
        [TestCase("{\"titles\":[{\"app\":\"x\"}],\"community\":\"odd\"}", 1)]
        [TestCase("{\"titles\":[{\"app\":\"x\"}],\"community\":[{\"ai\":\"odd\"}]}", 1)]
        public void Merge_AnOddOrMissingList_KeepsTheCuratedPicks(string json, int skipped)
        {
            var curated = JsonConvert.DeserializeObject<CuratedList>(json);

            Assert.That(curated.Titles.Single().App, Is.EqualTo("x"));
            Assert.That(CommunityPorts.Merge(Catalog(), curated.Community), Is.EqualTo(skipped));
        }

        [Test]
        public void Merge_AnIdTheCatalogUses_IsLeftOut()
        {
            var catalog = Catalog(Listed("community-port", "someone/else"));

            Assert.That(CommunityPorts.Merge(catalog, new JArray(Entry())), Is.EqualTo(1));
            Assert.That(catalog.Apps.Single().Community, Is.False);
        }

        // RecompLauncher took the port in: its entry is used, and an install made here follows
        [Test]
        public void Merge_ARepoTheCatalogLists_GivesWay_AsARename()
        {
            var catalog = Catalog(Listed("port", "Maker/Port"));

            CommunityPorts.Merge(catalog, new JArray(Entry()));

            Assert.That(catalog.Apps.Select(a => a.Id), Is.EqualTo(new[] { "port" }));
            Assert.That(catalog.Replaced["community-port"], Is.EqualTo("port"));
        }

        [Test]
        public void Merge_ARepoListedWithoutAWindowsDownload_Stays()
        {
            var catalog = Catalog(Listed("port", "maker/port", windows: false));

            CommunityPorts.Merge(catalog, new JArray(Entry()));

            Assert.That(Build(catalog).Single().DefaultProjectId, Is.EqualTo("community-port"));
            Assert.That(catalog.Replaced, Is.Empty);
        }

        [Test]
        public void Merge_AGameTheCatalogHas_JoinsIt_AndIsNeverTheDefault()
        {
            var listed = Listed("listed", "a/b");
            // flagged by the scan, and still not passed over for a port nobody has scanned
            listed.Files = new Dictionary<string, RlFile> { ["windows"] = new RlFile { Scan = "red" } };
            var titled = Listed("titled", "c/d");
            titled.Game = "Titled Game";
            titled.Title = "titled-game";
            var catalog = Catalog(listed, titled);
            catalog.Titles.Add(new RlTitle { Id = "titled-game", Name = "Titled Game", Origin = "pc" });

            CommunityPorts.Merge(catalog, new JArray(Entry(), Entry("community-titled", "Titled Game", repo: "e/f")));

            var games = Build(catalog);
            Assert.That(games.Select(g => (g.Name, g.Projects.Count, g.DefaultProjectId, g.HasCommunity, g.CommunityOnly)),
                Is.EquivalentTo(new[] { ("A Game", 2, "listed", true, false), ("Titled Game", 2, "titled", true, false) }));
        }

        [Test]
        public void ForLibrary_TheFullList_LeavesCommunityOnlyGamesToThePlayer()
        {
            var other = Listed("other", "a/b");
            other.Game = "Other";
            var catalog = Catalog(other);
            CommunityPorts.Merge(catalog, new JArray(Entry()));
            var full = Build(catalog);

            Assert.That(full, Has.Count.EqualTo(2));
            Assert.That(LibraryBuilder.ForLibrary(full, true).Select(e => e.Name), Is.EqualTo(new[] { "Other" }));
            Assert.That(LibraryBuilder.ForLibrary(full, false), Is.Empty);
        }

        // the shipped list: every entry is used, and says whether AI wrote it
        [Test]
        public void TheShippedList_HasNoEntryLeftOut()
        {
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (!File.Exists(Path.Combine(dir.FullName, "RecompNite.sln"))) dir = dir.Parent;
            var curated = JsonConvert.DeserializeObject<CuratedList>(File.ReadAllText(Path.Combine(dir.FullName, "catalog", "curated.json")));
            var catalog = Catalog();

            Assert.That(CommunityPorts.Merge(catalog, curated.Community), Is.Zero);
            Assert.That(Build(catalog).Sum(e => e.Projects.Count), Is.EqualTo(catalog.Apps.Count));
            Assert.That(catalog.Apps.Where(a => a.Ai == null).Select(a => a.Id), Is.Empty);
        }
    }
}
