using System.Collections.Generic;
using NUnit.Framework;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class LibrarySyncTests
    {
        private static HashSet<string> Ids(params string[] ids) => new HashSet<string>(ids);

        [Test]
        public void Plan_FullListOff_RemovesUninstalledFullListGames_KeepsCurated()
        {
            var plan = LibrarySync.Plan(new[] { ("curated", false, false), ("extra", false, false) }, Ids("curated"), Ids("curated", "extra"));

            Assert.That(plan.Remove, Is.EqualTo(new[] { "extra" }));
            Assert.That(plan.MarkDelisted, Is.Empty);
        }

        [Test]
        public void Plan_InstalledGame_IsNeverRemoved()
        {
            var plan = LibrarySync.Plan(new[] { ("extra", true, false) }, Ids(), Ids("extra"));

            Assert.That(plan.Remove, Is.Empty);
        }

        [Test]
        public void Plan_GameInNeitherBuild_IsKeptAndMarked_EvenWhenInstalled()
        {
            var plan = LibrarySync.Plan(new[] { ("gone", false, false), ("goneInstalled", true, false), ("alreadyMarked", false, true) }, Ids(), Ids());

            Assert.That(plan.Remove, Is.Empty);
            Assert.That(plan.MarkDelisted, Is.EqualTo(new[] { "gone", "goneInstalled" }));
        }

        [Test]
        public void Plan_RelistedGame_IsUnmarked()
        {
            var plan = LibrarySync.Plan(new[] { ("back", false, true), ("stillGone", false, true) }, Ids("back"), Ids("back"));

            Assert.That(plan.Unmark, Is.EqualTo(new[] { "back" }));
            Assert.That(plan.MarkDelisted, Is.Empty);
        }

        [Test]
        public void Plan_TaggedGameBackOnlyInFullList_IsRemoved_NotUnmarked()
        {
            var plan = LibrarySync.Plan(new[] { ("x", false, true) }, Ids(), Ids("x"));

            Assert.That(plan.Remove, Is.EqualTo(new[] { "x" }));
            Assert.That(plan.Unmark, Is.Empty);
        }

        [Test]
        public void Missing_SkipsGamesInTheLibraryAndExcludedOnes_OncePerId_InOrder()
        {
            var missing = LibrarySync.Missing(new[] { "b", "have", "a", "excluded", "b" }, Ids("have"), Ids("excluded"));

            Assert.That(missing, Is.EqualTo(new[] { "b", "a" }));
        }
    }
}
