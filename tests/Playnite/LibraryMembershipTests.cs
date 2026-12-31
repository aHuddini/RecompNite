using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RecompNite.Install;
using RecompNite.Library;
using RecompNite.Playnite;

namespace RecompNite.Tests.Playnite
{
    [TestFixture]
    public class LibraryMembershipTests
    {
        private string _dir;
        // the library, catalog game id -> library id, and Playnite's import exclusions
        private Dictionary<string, Guid> _library;
        private HashSet<string> _excluded;
        private InstallStore _installs;
        private LibraryMembership _membership;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _library = new Dictionary<string, Guid>();
            _excluded = new HashSet<string>();
            _installs = new InstallStore(Path.Combine(_dir, "installs.json"));
            _membership = new LibraryMembership(_installs)
            {
                Find = id => _library.TryGetValue(id, out var g) ? g : (Guid?)null,
                Import = e => _library[e.GameId] = Guid.NewGuid(),
                Delete = g => _library.Remove(_library.Single(p => p.Value == g).Key),
                Exclude = e => _excluded.Add(e.GameId),
                Include = id => _excluded.Remove(id),
                IsExcluded = id => _excluded.Contains(id)
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private IReadOnlyList<string> Missing(params string[] current) =>
            LibrarySync.Missing(current, new HashSet<string>(_library.Keys), _excluded);

        [Test]
        public void Removed_IsExcluded_SoTheSyncLeavesItOut_AddedAgain_TheSyncKeepsIt()
        {
            var game = new LibraryEntry { GameId = "sm64", Name = "Super Mario 64" };
            _library["sm64"] = Guid.NewGuid();

            _membership.Remove(game);

            Assert.That(_library, Is.Empty);
            Assert.That(Missing("sm64"), Is.Empty, "a curated game the player took out is not added back");

            var id = _membership.Add(game);

            Assert.That(_library["sm64"], Is.EqualTo(id));
            Assert.That(_excluded, Is.Empty);
            // the full list off and the game only on it: kept, as the player added it
            var plan = LibrarySync.Plan(new[] { ("sm64", false, false) }, new HashSet<string>(), new HashSet<string> { "sm64" }, _installs.Kept());
            Assert.That(plan.Remove, Is.Empty);
        }

        [Test]
        public void FavoriteOrScore_OnAGameNotInTheLibrary_AddsItFirst_ThenSetsTheValueOnIt()
        {
            var game = new LibraryEntry { GameId = "sm64", Name = "Super Mario 64" };
            _excluded.Add("sm64");
            var favorites = new Dictionary<Guid, bool>();
            var scores = new Dictionary<Guid, int?>();
            _membership.SetFavorite = (g, on) => favorites[g] = on;
            _membership.SetScore = (g, s) => scores[g] = s;

            Assert.That(_membership.Favorite(game, true), Is.True, "added");

            var id = _library["sm64"];
            Assert.That(favorites[id], Is.True);
            Assert.That(_excluded, Is.Empty, "as Add to library: off the import exclusions");
            Assert.That(_installs.Kept(), Does.Contain("sm64"));

            Assert.That(_membership.Score(game, 80), Is.False, "already in the library");
            Assert.That(scores[id], Is.EqualTo(80));
            Assert.That(_library, Has.Count.EqualTo(1));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void AddForInstall_Undone_LeavesTheLibraryAsItWas(bool excluded, bool kept)
        {
            if (excluded) _excluded.Add("sm64");
            if (kept) _installs.Keep("sm64");

            var (id, undo) = _membership.AddForInstall(new LibraryEntry { GameId = "sm64" });
            Assert.That(_library["sm64"], Is.EqualTo(id));

            undo();

            Assert.That(_library, Is.Empty);
            Assert.That(_excluded.Contains("sm64"), Is.EqualTo(excluded));
            Assert.That(_installs.Kept().Contains("sm64"), Is.EqualTo(kept));
        }

        [Test]
        public void AddForInstall_AGameASyncJustAdded_IsNotTakenOut()
        {
            var existing = Guid.NewGuid();
            _library["sm64"] = existing;

            var (id, undo) = _membership.AddForInstall(new LibraryEntry { GameId = "sm64" });
            undo();

            Assert.That(id, Is.EqualTo(existing));
            Assert.That(_library["sm64"], Is.EqualTo(existing));
        }

        [Test]
        public void Add_AGameAlreadyInTheLibrary_IsNotImportedTwice()
        {
            var existing = Guid.NewGuid();
            _library["sm64"] = existing;

            Assert.That(_membership.Add(new LibraryEntry { GameId = "sm64" }), Is.EqualTo(existing));
            Assert.That(_library, Has.Count.EqualTo(1));
        }
    }
}
