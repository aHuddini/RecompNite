using System;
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
        public void Order_CuratedInTheirOrder_ThenTheRestByName()
        {
            var built = new[] { Entry("c2", "Curated B", 1, true), Entry("c1", "Curated A", 5, true), Entry("z", "zork", 900), Entry("b", "Banjo", 10) };

            Assert.That(Browse.Order(built).Select(e => e.GameId), Is.EqualTo(new[] { "c2", "c1", "b", "z" }));
        }

        [Test]
        public void ByName_IgnoresCaseAndALeadingThe()
        {
            var names = new[] { "zork", "The Legend of Zelda", "Theme Hospital", "banjo", "Mario" };

            Assert.That(Browse.ByName(names, n => n), Is.EqualTo(new[] { "banjo", "The Legend of Zelda", "Mario", "Theme Hospital", "zork" }));
        }

        [Test]
        public void Matches_SearchIgnoresCaseAndPunctuation_AndFindsProjectNames()
        {
            var zelda = Entry("mm", "The Legend of Zelda: Majora's Mask", 1, project: "Zelda 64: Recompiled");

            Assert.That(Browse.Matches(zelda, false, false, "majoras MASK", BrowseShow.All, null), Is.True);
            Assert.That(Browse.Matches(zelda, false, false, "recompiled", BrowseShow.All, null), Is.True);
            Assert.That(Browse.Matches(zelda, false, false, "mario", BrowseShow.All, null), Is.False);
            Assert.That((Browse.Matches(zelda, false, false, "", BrowseShow.New, null, false, true), Browse.Matches(zelda, false, false, "", BrowseShow.New, null)),
                Is.EqualTo((true, false)));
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

        // games as (name, origin); headings by origin
        private static readonly Func<string, string> Heading = o => o == "n64" ? "Nintendo 64" : o == "x360" ? "Xbox 360" : "Arcade";

        [Test]
        public void Group_InstalledNewCuratedCommunityYourUpdatesRecentlyUpdatedAllGamesThenPlatformsByCount_TiesByName()
        {
            var installed = new[] { ("Halo", "x360") };
            var fresh = new[] { ("Pong", "arcade") };
            var curated = new[] { ("Mm", "n64") };
            var community = new[] { ("Pong", "arcade") };
            var yours = new[] { ("Mm", "n64") };
            var recent = new[] { ("Halo", "x360"), ("Mm", "n64") };
            var byName = new[] { ("Banjo", "n64"), ("Halo", "x360"), ("Mm", "n64"), ("Pong", "arcade") };

            var sections = Browse.Group(installed, fresh, "New games added (December 2026)", curated, community, yours, recent, byName, g => g.Item2, Heading, false);

            Assert.That(sections.Select(s => s.Header), Is.EqualTo(new[] { "Installed", "New games added (December 2026)", "Curated", "Community Discovered", "Updates for your games", "Recently updated", "All games", "Nintendo 64", "Arcade", "Xbox 360" }));
            Assert.That(sections.Take(6).Select(s => s.Key), Is.EqualTo(new[] { Browse.InstalledKey, Browse.NewKey, Browse.CuratedKey, Browse.CommunityKey, Browse.YoursKey, Browse.RecentKey }));
            Assert.That(sections[6].Items.Count, Is.EqualTo(4));
            Assert.That(sections[7].Items.Select(g => g.Item1), Is.EqualTo(new[] { "Banjo", "Mm" }));
            // one platform chosen: its section alone
            Assert.That(Browse.Group(installed, fresh, "", curated, community, yours, recent, byName.Take(1).ToList(), g => g.Item2, Heading, true).Select(s => s.Header), Is.EqualTo(new[] { "Nintendo 64" }));
            // nothing installed and no updates for the player's games: no heading for either
            var empty = new (string, string)[0];
            var none = Browse.Group(empty, empty, "", curated, empty, empty, recent, byName, g => g.Item2, Heading, false);
            Assert.That(Browse.Sections(none, 4, k => false, k => false, false).Where(r => r.IsHeading).Select(r => r.Key),
                Does.Not.Contain(Browse.InstalledKey).And.Not.Contain(Browse.CommunityKey).And.Not.Contain(Browse.YoursKey).And.Not.Contain(Browse.NewKey));
        }

        // a game is new in the month it was first listed; a later port of it is not a new game
        [Test]
        public void New_GamesFirstListedThisMonth_NewestFirst_LastMonthOnTheFirst()
        {
            var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            var games = new[]
            {
                ("Old game, new port", (DateTime?)new DateTime(2026, 10, 2)),
                ("Fresh", new DateTime(2026, 12, 3)),
                ("Fresher", new DateTime(2026, 12, 9)),
                ("Undated", (DateTime?)null),
                ("Last month", new DateTime(2026, 11, 28))
            };
            var month = Browse.NewMonth(games.Select(g => g.Item2), now);
            Assert.That(month, Is.EqualTo(new DateTime(2026, 12, 1)));
            Assert.That(Browse.New(games, g => g.Item2, g => g.Item1, month).Select(g => g.Item1), Is.EqualTo(new[] { "Fresher", "Fresh" }));
            Assert.That(Browse.NewHeader(month), Is.EqualTo("New games added (December 2026)"));
            Assert.That(Browse.AddedOn(new DateTime(2026, 12, 9)), Is.EqualTo("Added Dec 9"));

            // the 1st, nothing new yet: last month's stay up
            var first = Browse.NewMonth(games.Where(g => g.Item2?.Month != 12).Select(g => g.Item2), new DateTime(2026, 12, 1));
            Assert.That(first, Is.EqualTo(new DateTime(2026, 11, 1)));
        }

        [Test]
        public void Added_IsTheDayTheGamesFirstPortWasListed()
        {
            var entry = new LibraryEntry
            {
                Projects = new List<RlApp> { new RlApp { Id = "late", Added = "2026-12-08" }, new RlApp { Id = "early", Added = "2026-11-02" }, new RlApp { Id = "undated" } }
            };
            Assert.That(Browse.Added(entry), Is.EqualTo(new DateTime(2026, 11, 2)));
        }

        [Test]
        public void Untold_OnlyGamesNoNotificationNamed()
        {
            Assert.That(Browse.Untold(new[] { "a", "b", "c" }, new HashSet<string> { "b" }), Is.EqualTo(new[] { "a", "c" }));
            Assert.That(Browse.Untold(new[] { "a" }, new HashSet<string> { "a" }), Is.Empty);
        }

        [Test]
        public void Yours_InTheLibrary_UpdatedInTheLastFortnight_NewestFirst_Uncapped()
        {
            var games = new (string Name, bool InLibrary, DateTime? At)[]
            {
                ("Library", true, Now.AddDays(-3)),
                ("Not in the library", false, Now.AddHours(-1)),
                ("Edge", true, Now.AddDays(-Browse.RecentDays)),
                ("Past the edge", true, Now.AddDays(-Browse.RecentDays).AddSeconds(-1)),
                ("Undated", true, null)
            };

            var yours = Browse.Yours(games, g => g.At, g => g.Name, g => g.InLibrary, Now);

            Assert.That(yours.Select(g => g.Name), Is.EqualTo(new[] { "Library", "Edge" }));
            var many = Enumerable.Range(0, Browse.RecentCount + 5).Select(i => (i, (DateTime?)Now.AddMinutes(-i))).ToList();
            Assert.That(Browse.Yours(many, g => g.Item2, g => "", g => true, Now).Count, Is.EqualTo(Browse.RecentCount + 5));
        }

        private static readonly DateTime Now = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void Recent_TheNewestFew_HoweverOld_NewestFirst_TiesByName()
        {
            var games = new (string Name, DateTime? At)[]
            {
                ("Old", Now.AddYears(-2)),
                ("Never", null),
                ("Zelda", Now.AddDays(-2)),
                ("The Banjo", Now.AddDays(-2)),
                ("Today", Now.AddHours(-1))
            };

            Assert.That(Browse.Recent(games, g => g.At, g => g.Name).Select(g => g.Name), Is.EqualTo(new[] { "Today", "The Banjo", "Zelda", "Old" }));

            var many = Enumerable.Range(0, Browse.RecentCount + 5).Select(i => ("Game " + i, (DateTime?)Now.AddDays(-i))).ToList();
            var capped = Browse.Recent(many, g => g.Item2, g => g.Item1);
            Assert.That(capped.Count, Is.EqualTo(Browse.RecentCount));
            Assert.That(capped.Last().Item1, Is.EqualTo("Game " + (Browse.RecentCount - 1)));
        }

        [Test]
        public void UpdatedAgo_WholeDaysSince_TodayUnderOne()
        {
            Assert.That(Browse.UpdatedAgo(Now.AddHours(-23), Now), Is.EqualTo("Updated today"));
            Assert.That(Browse.UpdatedAgo(Now.AddHours(1), Now), Is.EqualTo("Updated today"), "a clock behind GitHub's");
            Assert.That(Browse.UpdatedAgo(Now.AddHours(-25), Now), Is.EqualTo("Updated 1d ago"));
            Assert.That(Browse.UpdatedAgo(Now.AddDays(-14), Now), Is.EqualTo("Updated 14d ago"));
        }

        [Test]
        public void Updated_TheNewestReleaseOfAnyOfTheGamesPorts()
        {
            var game = new LibraryEntry
            {
                Projects = new List<RlApp>
                {
                    new RlApp { ReleasedAt = "2026-11-13T12:00:00Z" }, new RlApp { Released = "2026-12-01" }, new RlApp()
                }
            };

            Assert.That(Browse.Updated(game), Is.EqualTo(new DateTime(2026, 12, 1)));
            Assert.That(Browse.Updated(new LibraryEntry { Projects = new List<RlApp> { new RlApp() } }), Is.Null);
        }

        private static readonly BrowseSection<int>[] FourSections =
        {
            new BrowseSection<int> { Key = "curated", Header = "Curated", Items = new[] { 1, 2 } },
            new BrowseSection<int> { Key = "platform:n64", Header = "Nintendo 64", Items = new int[0] },
            new BrowseSection<int> { Key = "platform:x360", Header = "Xbox 360", Items = new[] { 4 } },
            new BrowseSection<int> { Key = "all", Header = "All games", Items = new[] { 1, 2, 3, 4, 5 } }
        };

        [Test]
        public void Sections_EachAHeadingWithItsCount_RowsUntilAShelfOverflows()
        {
            var rows = Browse.Sections(FourSections, 2, key => false, key => false, false);

            Assert.That(rows.Select(r => r.Header), Is.EqualTo(new[] { "Curated", null, "Xbox 360", null, "All games", null }));
            Assert.That(rows.Where(r => r.IsHeading).Select(r => r.Count), Is.EqualTo(new[] { 2, 1, 5 }));
            Assert.That(rows.Where(r => !r.IsHeading).Select(r => (r.Shelf, r.Items.Count)), Is.EqualTo(new[] { (false, 2), (false, 1), (true, 5) }));
            Assert.That(rows.Where(r => r.IsHeading).Select(r => r.CanExpand), Is.EqualTo(new[] { false, false, true }));
        }

        [Test]
        public void Sections_ShowAllWrapsIntoRows_ClosedKeepsOnlyItsHeading_PinnedIsAlwaysTheFullGrid()
        {
            var rows = Browse.Sections(FourSections, 2, key => key == "platform:x360", key => key == "all", false);

            Assert.That(rows.Select(r => r.Header), Is.EqualTo(new[] { "Curated", null, "Xbox 360", "All games", null, null, null }));
            Assert.That(rows.Where(r => r.Key == "all" && !r.IsHeading).Select(r => (r.Shelf, r.Items.Count)), Is.EqualTo(new[] { (false, 2), (false, 2), (false, 1) }));
            var all = rows.Single(r => r.Header == "All games");
            Assert.That((all.Expanded, all.CanExpand), Is.EqualTo((true, true)));
            // closed: nothing to show more of
            Assert.That(rows.Single(r => r.Header == "Xbox 360").CanExpand, Is.False);

            var pinned = Browse.Sections(FourSections.Skip(3), 2, key => true, key => false, true);
            Assert.That(pinned.Select(r => (r.Pinned, r.Collapsed, r.Shelf, r.Items.Count)),
                Is.EqualTo(new[] { (true, false, false, 0), (false, false, false, 2), (false, false, false, 2), (false, false, false, 1) }));
            Assert.That(pinned[0].CanExpand, Is.False);
        }

        [Test]
        public void Choices_CuratedRecentAndAllGamesStartOpen_PlatformsClosed_ThePlayersChoicesWin()
        {
            var none = new Dictionary<string, bool>();
            var chosen = new Dictionary<string, bool>();
            Browse.SetCollapsed(chosen, Browse.PlatformKey("N64"), false);
            Browse.SetCollapsed(chosen, Browse.CuratedKey, true);
            Browse.SetExpanded(chosen, Browse.AllGamesKey, true);

            Assert.That(Browse.IsCollapsed(Browse.PlatformKey("n64"), none), Is.True);
            Assert.That(Browse.IsCollapsed(Browse.InstalledKey, none), Is.False);
            Assert.That(Browse.IsCollapsed(Browse.CuratedKey, none), Is.False);
            Assert.That(Browse.IsCollapsed(Browse.RecentKey, none), Is.False);
            Assert.That(Browse.IsCollapsed(Browse.YoursKey, none), Is.False);
            Assert.That(Browse.IsCollapsed(Browse.CommunityKey, none), Is.False);
            Assert.That(Browse.IsCollapsed(Browse.AllGamesKey, none), Is.False);
            Assert.That(Browse.IsExpanded(Browse.AllGamesKey, none), Is.False);
            Assert.That(Browse.IsCollapsed(Browse.PlatformKey("n64"), chosen), Is.False);
            Assert.That(Browse.IsCollapsed(Browse.CuratedKey, chosen), Is.True);
            Assert.That(Browse.IsExpanded(Browse.AllGamesKey, chosen), Is.True);
            Assert.That(Browse.IsExpanded(Browse.PlatformKey("n64"), chosen), Is.False);
        }

        [Test]
        public void ShelfColumns_TwoTilesEach_ReadingDownThenAcross()
        {
            Assert.That(Browse.ShelfColumns(new[] { 1, 2, 3, 4, 5 }), Is.EqualTo(new[] { new[] { 1, 2 }, new[] { 3, 4 }, new[] { 5 } }));
            Assert.That(Browse.ShelfColumns(new int[0]), Is.Empty);
        }

        [Test]
        public void Lines_AShelfIsItsTopAndBottomTiles_AGridRowIsOne_HeadingsLeftOut()
        {
            var rows = new[]
            {
                new BrowseRow<int> { Key = "a", Header = "A" },
                new BrowseRow<int> { Key = "a", Shelf = true, Items = new[] { 1, 2, 3, 4, 5 } },
                new BrowseRow<int> { Key = "b", Shelf = true, Items = new[] { 6 } },
                new BrowseRow<int> { Key = "c", Items = new[] { 7, 8 } }
            };

            var lines = Browse.Lines(rows);

            Assert.That(lines.Select(l => (l.Row.Key, l.Tiles)), Is.EqualTo(new[]
            {
                ("a", (IReadOnlyList<int>)new[] { 1, 3, 5 }), ("a", new[] { 2, 4 }), ("b", new[] { 6 }), ("c", new[] { 7, 8 })
            }));
        }

        // a swipe from Windows: positive is a swipe right, which moves the content left
        [TestCase(0, 120, 100, 500, 100, TestName = "Swipe_Right_MovesAlong")]
        [TestCase(100, -60, 100, 500, 50, TestName = "Swipe_Left_MovesBack")]
        [TestCase(30, -120, 100, 500, 0, TestName = "Swipe_PastTheStart_StopsThere")]
        [TestCase(480, 240, 100, 500, 500, TestName = "Swipe_PastTheEnd_StopsThere")]
        public void Swipe(double offset, int delta, double stride, double scrollable, double expected)
        {
            Assert.That(Browse.Swipe(offset, delta, stride, scrollable), Is.EqualTo(expected));
        }

        [Test]
        public void ShelfAt_TheShelfUnderThePointer_NoneBetweenShelves()
        {
            var shelves = new[] { ("n64", new System.Windows.Rect(0, 100, 800, 500)), ("x360", new System.Windows.Rect(0, 660, 800, 500)) };

            Assert.That(Browse.ShelfAt(new System.Windows.Point(300, 700), shelves), Is.EqualTo("x360"));
            Assert.That(Browse.ShelfAt(new System.Windows.Point(300, 630), shelves), Is.Null);
        }

        // up and down between shelves keep the place on screen, not the place in the list
        [TestCase(0, 6, 1, 2, TestName = "Move_DownFromAScrolledShelf_SamePlaceOnScreen")]
        [TestCase(1, 2, -1, 6, TestName = "Move_UpIntoAScrolledShelf_SamePlaceOnScreen")]
        public void Move_BetweenShelves(int row, int column, int dy, int expectedColumn)
        {
            Assert.That(Browse.Move(new[] { 20, 20 }, row, column, 0, dy, new[] { 4, 0 }), Is.EqualTo((row + dy, expectedColumn)));
        }

        [Test]
        public void Move_DownIntoAShortShelf_LandsOnItsLast()
        {
            Assert.That(Browse.Move(new[] { 20, 3 }, 0, 10, 0, 1, new[] { 5, 0 }), Is.EqualTo((1, 2)));
        }

        // tiles 100 wide in a 350-wide shelf
        [TestCase(0, 0, 0, TestName = "ShelfOffset_AlreadyInView_Stays")]
        [TestCase(5, 0, 250, TestName = "ShelfOffset_RightOfView_EndsAtTheRight")]
        [TestCase(1, 250, 100, TestName = "ShelfOffset_LeftOfView_StartsAtTheLeft")]
        public void ShelfOffset_BringsATileIntoView(int index, double offset, double expected)
        {
            Assert.That(Browse.ShelfOffset(index, 100, offset, 350), Is.EqualTo(expected));
        }

        [Test]
        public void ShelfPage_WholeTilesAScreenAtATime_NeverBeforeTheStart_StartIsTheFirstMostlyShown()
        {
            Assert.That(Browse.ShelfPage(0, 350, 100, 1), Is.EqualTo(300));
            Assert.That(Browse.ShelfPage(130, 350, 100, 1), Is.EqualTo(400));
            Assert.That(Browse.ShelfPage(250, 350, 100, -1), Is.EqualTo(0));
            Assert.That(Browse.ShelfPage(0, 50, 100, 1), Is.EqualTo(100));
            Assert.That(Browse.ShelfStart(140, 100), Is.EqualTo(1));
            Assert.That(Browse.ShelfStart(160, 100), Is.EqualTo(2));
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
        public void CaptionTop_BelowTheCaptionRow_ElseItsButtons_ElseTheFallback()
        {
            Assert.That(Browse.CaptionTop(31, 29, 32), Is.EqualTo(31));
            Assert.That(Browse.CaptionTop(null, 29, 32), Is.EqualTo(29));
            Assert.That(Browse.CaptionTop(null, null, 32), Is.EqualTo(32));
            // a theme that already places the view below the row
            Assert.That(Browse.CaptionTop(-40, -42, 32), Is.EqualTo(0));
        }

        [Test]
        public void Actions_FollowWhereTheGameStands_InFixedSlots()
        {
            Assert.That(Browse.Actions(false, false, false), Is.EqualTo(new[] { BrowseAction.AddToLibrary, BrowseAction.Install }));
            Assert.That(Browse.Actions(true, false, false), Is.EqualTo(new[] { BrowseAction.RemoveFromLibrary, BrowseAction.Install, BrowseAction.ShowInLibrary }));
            Assert.That(Browse.Actions(true, true, false), Is.EqualTo(new[] { BrowseAction.Play, BrowseAction.Manage, BrowseAction.ShowInLibrary }));
            Assert.That(Browse.Actions(true, true, true), Is.EqualTo(new[] { BrowseAction.Play, BrowseAction.Update, BrowseAction.Manage, BrowseAction.ShowInLibrary }));
        }

        [Test]
        public void Stars_TheNearestWholeStarOfTheScore()
        {
            Assert.That(Browse.Stars(null), Is.EqualTo(0));
            Assert.That(Browse.Stars(0), Is.EqualTo(0));
            Assert.That(Browse.Stars(73), Is.EqualTo(4));
            Assert.That(Browse.Stars(70), Is.EqualTo(4), "a half star rounds up");
            Assert.That(Browse.Stars(100), Is.EqualTo(5));
        }

        [Test]
        public void ScoreAfterClick_SetsTheStars_TheStarsShownNowClear()
        {
            Assert.That(Browse.ScoreAfterClick(4, null), Is.EqualTo(80));
            Assert.That(Browse.ScoreAfterClick(5, 80), Is.EqualTo(100));
            Assert.That(Browse.ScoreAfterClick(4, 80), Is.Null);
            // a score set in Playnite: 73 shows 4 stars, so star 4 clears it
            Assert.That(Browse.ScoreAfterClick(4, 73), Is.Null);
            Assert.That(Browse.ScoreAfterClick(1, 0), Is.EqualTo(20));
        }

        [Test]
        public void Matches_Favorites_OnlyFavorites()
        {
            var game = Entry("g", "G", 1);

            Assert.That(Browse.Matches(game, true, false, "", BrowseShow.Favorites, null, favorite: false), Is.False);
            Assert.That(Browse.Matches(game, true, false, "", BrowseShow.Favorites, null, favorite: true), Is.True);
            Assert.That(Browse.Matches(game, true, false, "", BrowseShow.All, null, favorite: false), Is.True);
        }

        [Test]
        public void CaseStrip_FullWidthAtItsAspect_PushedArtStartsBelowIt()
        {
            Assert.That(Browse.CaseStrip(168, 252, 6, 0, true), Is.EqualTo((0.0, 28.0, 28.0)));
            Assert.That(Browse.CaseStrip(168, 252, 6, 0, false), Is.EqualTo((0.0, 28.0, 0.0)));
            Assert.That(Browse.CaseStrip(168, 252, 6, 0.25, true), Is.EqualTo((63.0, 28.0, 91.0)));
        }

        [Test]
        public void OpenTab_AlwaysAbout_PortWhenThereIsNoAbout()
        {
            Assert.That(Browse.OpenTab(true), Is.EqualTo(BrowseTab.About));
            Assert.That(Browse.OpenTab(false), Is.EqualTo(BrowseTab.Port));
        }

        [Test]
        public void PanelWidth_ItsWidest_ThenItsShareOfTheView_NeverUnderItsNarrowest()
        {
            Assert.That(Browse.PanelWidth(1400, 440, 560, 0.45), Is.EqualTo(560));
            Assert.That(Browse.PanelWidth(1100, 440, 560, 0.45), Is.EqualTo(495).Within(1e-9));
            Assert.That(Browse.PanelWidth(800, 440, 560, 0.45), Is.EqualTo(440));
        }

        [Test]
        public void Actions_AddingToTheLibrary_LeavesInstallInItsSlot()
        {
            var before = Browse.Actions(false, false, false).ToList();
            var after = Browse.Actions(true, false, false).ToList();

            Assert.That(after.IndexOf(BrowseAction.Install), Is.EqualTo(before.IndexOf(BrowseAction.Install)));
            Assert.That(after[0], Is.EqualTo(BrowseAction.RemoveFromLibrary), "the toggle keeps the first slot");
        }

        [Test]
        public void Platforms_TheOriginsPresent_ByShortName_UnknownShowTheirIdInCapitals()
        {
            var entries = new[] { Entry("a", "A", 1, origin: "x360"), Entry("b", "B", 1, origin: "n64"), Entry("c", "C", 1, origin: "N64"), Entry("d", "D", 1, origin: "odd") };

            var platforms = Browse.Platforms(entries);

            Assert.That(platforms.Select(p => p.Value), Is.EqualTo(new[] { "N64", "ODD", "Xbox 360" }));
            Assert.That(platforms.Select(p => p.Key), Is.EqualTo(new[] { "n64", "odd", "x360" }));
        }

        [TestCase("xbox", "Xbox")]
        [TestCase("X360", "Xbox 360")]
        [TestCase("gc", "GameCube")]
        [TestCase("ds", "NDS")]
        [TestCase("pc", "PC")]
        [TestCase(" newthing ", "NEWTHING")]
        [TestCase("", null)]
        [TestCase(null, null)]
        public void ShortName_KnownOrigins_UnknownInCapitals(string origin, string name)
        {
            Assert.That(PlatformMap.ShortName(origin), Is.EqualTo(name));
        }

        [Test]
        public void TilePills_PlatformThenFlaggedThenUpdate_NoLibraryStateRatingsOrAi()
        {
            var app = new RlApp { Id = "p", Stars = 1, Files = new Dictionary<string, RlFile> { ["windows"] = new RlFile { Scan = "red" } } };
            var clean = new RlApp { Id = "p", Stars = 1, Files = new Dictionary<string, RlFile> { ["windows"] = new RlFile { Scan = "clean" } } };
            var entry = new LibraryEntry
            {
                GameId = "g", Name = "G", Origin = "x360", IsCurated = true,
                Curated = new CuratedEntry { Rating = "Playable", Ai = new RlAi { Uses = new List<string>() } },
                Title = new RlTitle { Why = "97% from players" }, Projects = new[] { app }, DefaultProjectId = "p"
            };
            var record = new InstallRecord { AppId = "p", Tag = "v1" };
            IEnumerable<string> Texts(IEnumerable<Pill> pills) => pills.Select(p => p.Text);

            Assert.That(Texts(PillBuilder.ForTile(entry, clean, "Xbox 360", null, false, null)), Is.EqualTo(new[] { "Xbox 360" }));
            Assert.That(PillBuilder.ForTile(entry, clean, "Xbox 360", null, false, null)[0].Tooltip, Is.EqualTo("Xbox 360"));
            // installed is the cover's badge, not a pill
            Assert.That(Texts(PillBuilder.ForTile(entry, clean, null, record, true, null)), Is.EqualTo(new[] { "Xbox 360" }));
            Assert.That(Texts(PillBuilder.ForTile(entry, clean, null, record, true, "v2")), Is.EqualTo(new[] { "Xbox 360", "Update" }));
            // a flagged download says so before the update
            Assert.That(Texts(PillBuilder.ForTile(entry, app, null, record, true, "v2")), Is.EqualTo(new[] { "Xbox 360", "Flagged", "Update" }));
            Assert.That(PillBuilder.ForTile(entry, app, null, null, false, null)[1].Kind, Is.EqualTo(PillKind.Bad));
            // the same release is no update
            Assert.That(Texts(PillBuilder.ForTile(entry, clean, null, record, true, "v1")), Is.EqualTo(new[] { "Xbox 360" }));
        }

        [Test]
        public void TilePills_APlatformWithALabel_ShowsItOnThePlatformPillOnly()
        {
            var app = new RlApp { Id = "p" };
            var entry = new LibraryEntry { GameId = "g", Name = "G", Origin = "n64", Projects = new[] { app }, DefaultProjectId = "p" };
            var label = new PlatformLabel { Url = "https://recompstore.com/n64.png", Aspect = 5.7692 };

            var red = new RlApp { Id = "p", Files = new Dictionary<string, RlFile> { ["windows"] = new RlFile { Scan = "red" } } };

            var pills = PillBuilder.ForTile(entry, red, "Nintendo 64", null, false, null, label);

            Assert.That(pills.Select(p => (p.Text, p.Label)), Is.EqualTo(new[] { ("N64", label), ("Flagged", (PlatformLabel)null) }));
            Assert.That(pills[0].Tooltip, Is.EqualTo("Nintendo 64"));
        }
    }
}
