using System.IO;
using System.Linq;
using NUnit.Framework;
using RecompNite.Catalog;

namespace RecompNite.Tests.Catalog
{
    [TestFixture]
    public class CatalogParserTests
    {
        private static RlCatalog LoadSample()
        {
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "catalog-sample.json");
            return CatalogParser.Parse(File.ReadAllText(path));
        }

        [Test]
        public void Parse_Sample_ReadsTitlesAndApps()
        {
            var catalog = LoadSample();

            Assert.That(catalog.Titles.Single(t => t.Id == "super-mario-64").Pick, Is.EqualTo("pc:ghostship"));
            var tricky = catalog.Apps.Single(a => a.Id == "opentricky");
            Assert.That(tricky.Origin, Is.EqualTo("xbox"));
            Assert.That(tricky.Title, Is.Null);
            Assert.That(tricky.Files["windows"].Scan, Is.EqualTo("green"));
            Assert.That(tricky.Boot.Start, Is.EqualTo("OpenTricky.exe"));
            Assert.That(tricky.Players, Is.EqualTo("127"));
            Assert.That(catalog.Origins.Any(o => o.Id == "xbox"), Is.True);
        }

        [Test]
        public void Parse_ManifestBlock()
        {
            var launcher = LoadSample().Apps.Single(a => a.Id == "skate3recomp").Launcher;

            Assert.That(launcher.Start.Env["SKATE3_INSTALL_ISO"], Is.EqualTo("{game}"));
            Assert.That(launcher.Prepare.Timeout, Is.EqualTo(1800));
            Assert.That(launcher.Saves, Contains.Item("{install}/saves"));
        }

        [Test]
        public void Parse_AppWithNoOptionalBlocks_Loads()
        {
            var bare = LoadSample().Apps.Single(a => a.Id == "bare-app");

            Assert.That(bare.Boot, Is.Null);
            Assert.That(bare.Ai, Is.Null);
            Assert.That(bare.Launcher, Is.Null);
            Assert.That(bare.Tags ?? new System.Collections.Generic.List<string>(), Is.Empty);
        }

        [Test]
        public void Parse_ShapeVariations_AreTolerated()
        {
            var apps = LoadSample().Apps;

            // assets published as an empty array, start.program published as a bare string
            Assert.That(apps.Single(a => a.Id == "brawl").Assets, Is.Empty);
            Assert.That(apps.Single(a => a.Id == "rac-its-how-you-use-it").Launcher.Start.Program,
                Is.EqualTo(new[] { "RaC Its How You Use It/RaC Its How You Use It.exe" }));
        }

        [Test]
        public void Parse_OneMalformedApp_DoesNotLoseTheOthers()
        {
            const string json = @"{""catalogVersion"":1,""apps"":[
                {""id"":""a"",""name"":""A"",""stars"":null,""saves"":""x"",""tags"":""solo"",""soon"":null},
                {""id"":""b"",""name"":""B"",""boot"":7},
                {""id"":""c"",""name"":""C"",""stars"":5}]}";

            var catalog = CatalogParser.Parse(json);

            Assert.That(catalog.Apps.Select(a => a.Id), Is.EqualTo(new[] { "a", "c" }));
            Assert.That(catalog.Apps[0].Stars, Is.EqualTo(0));
            Assert.That(catalog.Apps[0].Tags, Is.EqualTo(new[] { "solo" }));
            Assert.That(catalog.Apps[1].Stars, Is.EqualTo(5));
            Assert.That(catalog.SkippedEntries, Is.EqualTo(1));
        }

        [Test]
        public void Parse_WrongVersion_Throws()
        {
            Assert.Throws<CatalogFormatException>(() => CatalogParser.Parse("{\"catalogVersion\":2,\"apps\":[]}"));
        }

        [Test]
        public void Parse_MissingApps_Throws()
        {
            Assert.Throws<CatalogFormatException>(() => CatalogParser.Parse("{\"catalogVersion\":1}"));
        }

        [Test]
        public void Parse_NotJson_Throws()
        {
            Assert.Throws<CatalogFormatException>(() => CatalogParser.Parse("<html>"));
        }

        // RecompLauncher puts ports only its newer versions can handle in a list of their own
        [Test]
        public void Parse_NewerApps_JoinTheRest_WhenRecompNiteCanInstallThem()
        {
            string App(string id, string extra) => "{\"id\":\"" + id + "\",\"systems\":[\"windows\"],\"assets\":{\"windows\":\"a.zip\"}," + extra + "}";
            var catalog = CatalogParser.Parse("{\"catalogVersion\":1,\"apps\":["
                + App("main", "\"repo\":\"o/main\"") + "," + App("lab", "\"repo\":\"g/lab\",\"host\":\"gitlab\"") + "],\"apps_min\":["
                + "{\"min\":\"0.90.0-beta.44\",\"apps\":["
                + App("longshot", "\"repo\":\"git.magicbean.dev/M/Longshot\",\"host\":\"forgejo\"") + ","
                + App("main", "\"repo\":\"o/other\"") + "," + App("elsewhere", "\"repo\":\"o/x\",\"host\":\"unknown\"") + ","
                + "{\"id\":\"linux-only\",\"repo\":\"o/l\",\"systems\":[\"linux\"]}, 7]},"
                + "{\"min\":\"99.0.0\",\"apps\":[" + App("held-back", "\"repo\":\"o/h\"") + "]}, null]}");

            Assert.That(catalog.Apps.Select(a => (a.Id, a.Repo)), Is.EqualTo(new[]
            {
                ("main", "o/main"), ("lab", "gitlab:g/lab"), ("longshot", "forgejo:git.magicbean.dev/M/Longshot")
            }));
        }
    }
}
