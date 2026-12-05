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
        public void PerRow_OnlyWholeTilesThatFit_AtLeastOne()
        {
            Assert.That(Browse.PerRow(184 * 5, 184), Is.EqualTo(5));
            Assert.That(Browse.PerRow(184 * 5 - 0.5, 184), Is.EqualTo(4));
            Assert.That(Browse.PerRow(100, 184), Is.EqualTo(1));
            // before the first layout the viewport is 0, or NaN in some hosts
            Assert.That(Browse.PerRow(0, 184), Is.EqualTo(1));
            Assert.That(Browse.PerRow(double.NaN, 184), Is.EqualTo(1));
        }

        [Test]
        public void Sections_CuratedThenAllGames_HeadersOwnRows_EmptySectionsLeftOut()
        {
            var rows = Browse.Sections(new[] { 1, 2, 3 }, new[] { 4, 5 }, 2);

            Assert.That(rows.Select(r => r.Header), Is.EqualTo(new[] { "Curated", null, null, "All games", null }));
            Assert.That(rows.Where(r => r.Header == null).Select(r => r.Items.Count), Is.EqualTo(new[] { 2, 1, 2 }));
            Assert.That(Browse.Sections(new int[0], new[] { 4 }, 2).Select(r => r.Header), Is.EqualTo(new[] { "All games", null }));
            Assert.That(Browse.Sections(new int[0], new int[0], 2), Is.Empty);
        }

        // tile rows only, headers left out: a short curated row of 2, then rows of 3, 3 and 1
        private static readonly int[] Lengths = { 2, 3, 3, 1 };

        [TestCase(-1, -1, 1, 0, 0, 0, TestName = "Move_NothingCurrent_GoesToTheFirst")]
        [TestCase(0, 1, 1, 0, 1, 0, TestName = "Move_RightAtARowEnd_GoesOnToTheNextRow")]
        [TestCase(1, 0, -1, 0, 0, 1, TestName = "Move_LeftAtARowStart_GoesToThePreviousRowsLast")]
        [TestCase(0, 0, -1, 0, 0, 0, TestName = "Move_LeftAtTheFirst_Stays")]
        [TestCase(1, 2, 0, -1, 0, 1, TestName = "Move_UpIntoAShortRow_LandsOnItsLast")]
        [TestCase(0, 1, 0, 1, 1, 1, TestName = "Move_DownAcrossASectionHeader_KeepsTheColumn")]
        [TestCase(2, 2, 0, 1, 3, 0, TestName = "Move_DownIntoTheShortLastRow_LandsOnItsLast")]
        [TestCase(3, 0, 0, 1, 3, 0, TestName = "Move_DownOnTheLastRow_Stays")]
        [TestCase(3, 0, 1, 0, 3, 0, TestName = "Move_RightOnTheLastTile_Stays")]
        public void Move(int row, int column, int dx, int dy, int expectedRow, int expectedColumn)
        {
            Assert.That(Browse.Move(Lengths, row, column, dx, dy), Is.EqualTo((expectedRow, expectedColumn)));
        }

        [Test]
        public void TopBar_OneLineOnlyWhenTheSearchKeepsItsMinimum()
        {
            Assert.That(Browse.TopBarOnOneLine(500, 200, 300), Is.True);
            Assert.That(Browse.TopBarOnOneLine(499, 200, 300), Is.False);
        }

        [Test]
        public void CaptionInset_ClearsWindowButtonsOverTheBar_OnlyWhenTheyOverlapIt()
        {
            // bar 16..48 high in a 1000 wide pane; Playnite's buttons 3..35 high from x 850
            Assert.That(Browse.CaptionInset(1000, 16, 48, 850, 3, 35), Is.EqualTo(150));
            // the buttons sit above the bar
            Assert.That(Browse.CaptionInset(1000, 40, 72, 850, 3, 35), Is.EqualTo(0));
            // the details panel pushed the bar left of them
            Assert.That(Browse.CaptionInset(600, 16, 48, 850, 3, 35), Is.EqualTo(0));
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
