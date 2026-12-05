using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class BrowseTests
    {
        private static LibraryEntry Entry(string id, string name, int stars, bool curated = false, string origin = "n64", string project = null) =>
            new LibraryEntry
            {
                GameId = id, Name = name, Origin = origin, IsCurated = curated, Curated = curated ? new CuratedEntry() : null,
                Projects = new[] { new RlApp { Id = id + "-p", Name = project ?? name, Stars = stars } }, DefaultProjectId = id + "-p"
            };

        [Test]
        public void Order_CuratedInTheirOrder_ThenTheRestByStars()
        {
            var built = new[] { Entry("c2", "Curated B", 1, true), Entry("c1", "Curated A", 5, true), Entry("low", "Low", 10), Entry("high", "High", 900) };

            Assert.That(Browse.Order(built).Select(e => e.GameId), Is.EqualTo(new[] { "c2", "c1", "high", "low" }));
        }

        [Test]
        public void Matches_SearchIgnoresCaseAndPunctuation_AndFindsProjectNames()
        {
            var zelda = Entry("mm", "The Legend of Zelda: Majora's Mask", 1, project: "Zelda 64: Recompiled");

            Assert.That(Browse.Matches(zelda, false, false, "majoras MASK", BrowseShow.All, null), Is.True);
            Assert.That(Browse.Matches(zelda, false, false, "recompiled", BrowseShow.All, null), Is.True);
            Assert.That(Browse.Matches(zelda, false, false, "mario", BrowseShow.All, null), Is.False);
        }

        [Test]
        public void Matches_FiltersByListLibraryInstalledAndPlatform()
        {
            var full = Entry("x", "X", 1, origin: "xbox");
            var curated = Entry("c", "C", 1, true);

            Assert.That(Browse.Matches(full, false, false, "", BrowseShow.Curated, null), Is.False);
            Assert.That(Browse.Matches(curated, false, false, "", BrowseShow.Curated, null), Is.True);
            Assert.That(Browse.Matches(full, false, false, "", BrowseShow.InLibrary, null), Is.False);
            Assert.That(Browse.Matches(full, true, false, "", BrowseShow.InLibrary, null), Is.True);
            Assert.That(Browse.Matches(full, true, false, "", BrowseShow.Installed, null), Is.False);
            Assert.That(Browse.Matches(full, true, true, "", BrowseShow.Installed, null), Is.True);
            Assert.That(Browse.Matches(full, false, false, "", BrowseShow.All, "n64"), Is.False);
            Assert.That(Browse.Matches(full, false, false, "", BrowseShow.All, "xbox"), Is.True);
        }

        [Test]
        public void Rows_FillAsManyTilesAsTheWidthHolds_LastRowShort()
        {
            Assert.That(Browse.PerRow(1000, 190), Is.EqualTo(5));
            Assert.That(Browse.PerRow(100, 190), Is.EqualTo(1));

            var rows = Browse.Rows(Enumerable.Range(0, 7).ToList(), 3);

            Assert.That(rows.Select(r => r.Count), Is.EqualTo(new[] { 3, 3, 1 }));
            Assert.That(rows[2][0], Is.EqualTo(6));
        }

        [TestCase(-1, 1, 0, 0, TestName = "Move_NothingCurrent_GoesToTheFirst")]
        [TestCase(2, 1, 0, 3, TestName = "Move_RightAtARowEnd_WrapsToTheNextRow")]
        [TestCase(0, -1, 0, 0, TestName = "Move_LeftAtTheFirst_Stays")]
        [TestCase(1, 0, 1, 4, TestName = "Move_Down_GoesOneRow")]
        [TestCase(5, 0, 1, 6, TestName = "Move_DownBelowTheShortLastRow_GoesToTheLast")]
        [TestCase(6, 0, 1, 6, TestName = "Move_DownOnTheLastRow_Stays")]
        [TestCase(1, 0, -1, 1, TestName = "Move_UpOnTheFirstRow_Stays")]
        public void Move(int from, int dx, int dy, int expected)
        {
            // 7 tiles, 3 a row
            Assert.That(Browse.Move(from, dx, dy, 7, 3), Is.EqualTo(expected));
        }

        [Test]
        public void Actions_FollowWhereTheGameStands()
        {
            Assert.That(Browse.Actions(false, false, false), Is.EqualTo(new[] { BrowseAction.Install, BrowseAction.AddToLibrary }));
            Assert.That(Browse.Actions(true, false, false), Is.EqualTo(new[] { BrowseAction.Install, BrowseAction.ShowInLibrary }));
            Assert.That(Browse.Actions(true, true, false), Is.EqualTo(new[] { BrowseAction.Play, BrowseAction.ShowInLibrary }));
            Assert.That(Browse.Actions(true, true, true), Is.EqualTo(new[] { BrowseAction.Play, BrowseAction.Update, BrowseAction.ShowInLibrary }));
        }

        [Test]
        public void Platforms_TheOriginsPresent_ByName_UnnamedShowTheirId()
        {
            var entries = new[] { Entry("a", "A", 1, origin: "xbox"), Entry("b", "B", 1, origin: "n64"), Entry("c", "C", 1, origin: "n64"), Entry("d", "D", 1, origin: "odd") };
            var names = new Dictionary<string, string> { ["xbox"] = "Xbox", ["n64"] = "Nintendo 64" };

            var platforms = Browse.Platforms(entries, names);

            Assert.That(platforms.Select(p => p.Key), Is.EqualTo(new[] { "n64", "odd", "xbox" }));
            Assert.That(platforms.Select(p => p.Value), Is.EqualTo(new[] { "Nintendo 64", "odd", "Xbox" }));
        }

        [Test]
        public void TilePills_StateThenRating_AtMostThree()
        {
            var app = new RlApp
            {
                Id = "p", Stars = 1, Files = new Dictionary<string, RlFile> { ["windows"] = new RlFile { Scan = "red" } },
                Boot = new RlBoot { Multiplayer = "online" }
            };
            var entry = new LibraryEntry
            {
                GameId = "g", Name = "G", IsCurated = true,
                Curated = new CuratedEntry { Rating = "Playable", Ai = new RlAi { Uses = new List<string>() } },
                Title = new RlTitle { Why = "97% from players" }, Projects = new[] { app }, DefaultProjectId = "p"
            };
            var record = new InstallRecord { AppId = "p", Tag = "v1" };

            Assert.That(PillBuilder.ForTile(entry, app, null, false, null).Select(p => p.Text), Is.EqualTo(new[] { "Playable", "Scan: red", "No AI" }));
            Assert.That(PillBuilder.ForTile(entry, app, record, true, null).Select(p => p.Text), Is.EqualTo(new[] { "Installed", "Playable", "Scan: red" }));
            Assert.That(PillBuilder.ForTile(entry, app, record, true, "v2")[0].Text, Is.EqualTo("Update"));
        }
    }
}
