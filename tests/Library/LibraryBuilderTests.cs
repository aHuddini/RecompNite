using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class LibraryBuilderTests
    {
        private static RlCatalog Sample()
        {
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "catalog-sample.json");
            return CatalogParser.Parse(File.ReadAllText(path));
        }

        // the repo's curated.json: opentricky by app, super-mario-64 plus sm64coopdx, Majora's Mask
        private static CuratedList Curated()
        {
            return new CuratedList
            {
                Titles = new List<CuratedEntry>
                {
                    new CuratedEntry { App = "opentricky", Pick = "opentricky" },
                    new CuratedEntry { Title = "super-mario-64", AddProjects = new List<string> { "sm64coopdx" } },
                    new CuratedEntry { Title = "the-legend-of-zelda-majora-s-mask" }
                }
            };
        }

        private static RlApp App(string id, int stars, string scan = "green") => new RlApp
        {
            Id = id, Game = id, Origin = "n64", Stars = stars, Title = "t",
            Systems = new List<string> { "windows" },
            Assets = new Dictionary<string, string> { ["windows"] = id + ".zip" },
            Files = new Dictionary<string, RlFile> { ["windows"] = new RlFile { Scan = scan } }
        };

        [Test]
        public void Installed_LongshotFromAppsMin_ListedUnderItsTitle()
        {
            const string json = @"{""catalogVersion"":1,
                ""titles"":[{""id"":""the-legend-of-zelda-ocarina-of-time"",""name"":""The Legend of Zelda: Ocarina of Time"",""origin"":""switch2"",""pick"":""pc:longshot"",""pc"":[""longshot""]}],
                ""apps"":[{""id"":""mkw"",""name"":""MKW"",""game"":""Mario Kart World"",""origin"":""switch2"",""systems"":[""windows""],""assets"":{""windows"":""mkw.zip""}}],
                ""apps_min"":[{""min"":""0.90.0-beta.44"",""apps"":[{""id"":""longshot"",""name"":""Longshot"",""game"":""The Legend of Zelda: Ocarina of Time"",
                    ""title"":""the-legend-of-zelda-ocarina-of-time"",""origin"":""switch2"",""systems"":[""windows"",""linux""],
                    ""assets"":{""windows"":""longshot-builder-*-windows-x64-recomplauncher.zip""}}]}]}";

            var full = LibraryBuilder.Build(CatalogParser.Parse(json), null, true);
            var listed = LibraryBuilder.Installed(full, id => id == "longshot");

            Assert.That(full.Count, Is.EqualTo(2));
            Assert.That(listed.Select(e => (e.GameId, e.DefaultProjectId)),
                Is.EqualTo(new[] { ("the-legend-of-zelda-ocarina-of-time", "longshot") }));
        }

        [Test]
        public void Build_CuratedOnly_ReturnsCuratedInFileOrder()
        {
            var entries = LibraryBuilder.Build(Sample(), Curated(), false);

            Assert.That(entries.Select(e => e.GameId), Is.EqualTo(new[] { "g:xbox:ssxtricky", "super-mario-64", "the-legend-of-zelda-majora-s-mask" }));
            Assert.That(entries.All(e => e.IsCurated), Is.True);
        }

        [Test]
        public void Build_AddProjects_AttachesToTitle()
        {
            var mario = LibraryBuilder.Build(Sample(), Curated(), false).Single(e => e.GameId == "super-mario-64");

            Assert.That(mario.Projects.Select(p => p.Id), Does.Contain("ghostship").And.Contain("sm64coopdx"));
            Assert.That(mario.DefaultProjectId, Is.EqualTo("ghostship"));
        }

        [Test]
        public void Build_CuratedPickWins()
        {
            var curated = new CuratedList { Titles = { new CuratedEntry { Title = "super-mario-64", Pick = "super-mario-64-recomp" } } };

            var mario = LibraryBuilder.Build(Sample(), curated, false).Single();

            Assert.That(mario.DefaultProjectId, Is.EqualTo("super-mario-64-recomp"));
        }

        [Test]
        public void Build_FullList_AddsTitleLessGroups()
        {
            var ids = LibraryBuilder.Build(Sample(), Curated(), true).Select(e => e.GameId).ToList();

            Assert.That(ids, Does.Contain("g:gb:pokemonred"));
            Assert.That(ids.Any(i => i.StartsWith("g:pc:")), Is.True);
            Assert.That(ids.Count, Is.EqualTo(ids.Distinct().Count()), "a curated game must not be repeated by the full list");
            Assert.That(ids.Take(3), Is.EqualTo(new[] { "g:xbox:ssxtricky", "super-mario-64", "the-legend-of-zelda-majora-s-mask" }));
        }

        [Test]
        public void Build_FullList_NamesGroupsAndSubGames()
        {
            var entries = LibraryBuilder.Build(Sample(), Curated(), true);

            Assert.That(entries.Single(e => e.GameId == "g:gb:pokemonred").SubGame.Name, Is.EqualTo("Pokemon Red"));
            Assert.That(entries.Single(e => e.GameId == "g:n64:supermario64coopdx").Name, Is.EqualTo("Super Mario 64 [Co-op DX]"));
            Assert.That(entries.Single(e => e.GameId == "g:gb:pokemonblue").Projects.Single().Id, Is.EqualTo("gen1recomp"));
        }

        [Test]
        public void Build_RedProjectNeverDefault()
        {
            var catalog = new RlCatalog
            {
                Apps = { App("loud", 900, "red"), App("quiet", 5) },
                Titles = { new RlTitle { Id = "t", Name = "T", Origin = "n64", Pick = "pc:loud", Pc = { "loud", "quiet" } } }
            };

            var entry = LibraryBuilder.Build(catalog, new CuratedList(), true).Single();

            Assert.That(entry.DefaultProjectId, Is.EqualTo("quiet"));
        }

        [Test]
        public void Build_ReplacedProject_IsResolved()
        {
            var catalog = new RlCatalog
            {
                Apps = { App("new", 5) },
                Titles = { new RlTitle { Id = "t", Name = "T", Origin = "n64", Pc = { "old" } } },
                Replaced = { ["old"] = "new" }
            };

            Assert.That(LibraryBuilder.Build(catalog, new CuratedList(), true).Single().Projects.Single().Id, Is.EqualTo("new"));
        }

        [Test]
        public void Build_ProjectNamingItsTitle_JoinsTitleOutsideItsList()
        {
            var linked = App("linked", 5); // names title "t"
            var catalog = new RlCatalog
            {
                Apps = { App("listed", 9), linked },
                Titles = { new RlTitle { Id = "t", Name = "T", Origin = "ps2", Pc = { "listed" } } }
            };

            var entry = LibraryBuilder.Build(catalog, new CuratedList(), true).Single();

            Assert.That(entry.Projects.Select(p => p.Id), Is.EquivalentTo(new[] { "listed", "linked" }));
        }

        [Test]
        public void Build_NoInstallableProject_Dropped()
        {
            var ids = LibraryBuilder.Build(Sample(), Curated(), true).Select(e => e.GameId).ToList();

            Assert.That(ids, Does.Not.Contain("super-smash-bros-brawl"));
        }
    }
}
