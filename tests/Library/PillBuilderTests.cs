using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class PillBuilderTests
    {
        private static RlCatalog Sample()
        {
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "catalog-sample.json");
            return CatalogParser.Parse(File.ReadAllText(path));
        }

        private static RlApp App(string scan, string sha) => new RlApp
        {
            Id = "p", Game = "G", Origin = "n64", Systems = new List<string> { "windows" },
            Assets = new Dictionary<string, string> { ["windows"] = "p.zip" },
            Files = new Dictionary<string, RlFile> { ["windows"] = new RlFile { Scan = scan, Sha256 = sha } }
        };

        private static LibraryEntry EntryFor(RlApp app, CuratedEntry curated = null) => new LibraryEntry
        {
            GameId = "g", Name = "G", IsCurated = curated != null, Curated = curated,
            Projects = new[] { app }, DefaultProjectId = app.Id
        };

        // a suggested port nobody has checked must not look vetted; on RecompHaven it reads as any unscanned port
        [Test]
        public void Pills_CommunityPort_Unscanned_UnlessRecompHavenListsIt_NeverRecommended()
        {
            var app = App(null, null);
            app.Files = null;
            app.Community = true;

            var pills = PillBuilder.For(EntryFor(app), app, null, null).Select(p => p.Text).ToList();
            var tile = PillBuilder.ForTile(EntryFor(app), app, "Nintendo 64", null, false, null);

            Assert.That(pills, Does.Contain("Unscanned").And.Not.Contain("Recommended").And.Not.Contain("Checked").And.Not.Contain("Scan: not clear"));
            Assert.That((tile[0].Text, tile[0].Kind), Is.EqualTo(("Unscanned", PillKind.Warn)));
            // the tile drops what does not fit, so a shelf's own pill comes after it
            Assert.That(PillBuilder.Lead(new Pill { Text = "Added Dec 9" }, tile).Take(2).Select(p => p.Text), Is.EqualTo(new[] { "Unscanned", "Added Dec 9" }));

            app.Haven = new HavenProject();
            Assert.That(PillBuilder.For(EntryFor(app), app, null, null).Select(p => p.Text), Does.Contain("Scan: not clear").And.Not.Contain("Unscanned"));
            var plain = PillBuilder.ForTile(EntryFor(app), app, "Nintendo 64", null, false, null);
            Assert.That(plain.Select(p => p.Text), Does.Not.Contain("Unscanned"));
            Assert.That(PillBuilder.Lead(new Pill { Text = "Added Dec 9" }, plain)[0].Text, Is.EqualTo("Added Dec 9"));
        }

        [Test]
        public void Pills_RedProject_HasScanRed_NoChecked()
        {
            var app = App("red", "abc");

            var pills = PillBuilder.For(EntryFor(app), app, null, null);

            Assert.That(pills.Single(p => p.Text == "Scan: red").Kind, Is.EqualTo(PillKind.Bad));
            Assert.That(pills.Any(p => p.Text == "Checked"), Is.False);
        }

        [Test]
        public void Pills_ClearWithChecksum_IsChecked_AndYellowIsNotClear()
        {
            var clear = App("green", "abc");
            var yellow = App("yellow", "abc");

            Assert.That(PillBuilder.For(EntryFor(clear), clear, null, null).Any(p => p.Text == "Checked"), Is.True);
            var pills = PillBuilder.For(EntryFor(yellow), yellow, null, null);
            Assert.That(pills.Single(p => p.Text == "Scan: not clear").Kind, Is.EqualTo(PillKind.Warn));
            Assert.That(pills.Any(p => p.Text == "Checked"), Is.False);
        }

        // a release newer than the catalog's is downloaded unchecked, whatever the catalog publishes
        [Test]
        public void Pills_Installed_CheckedFollowsTheRecord()
        {
            var clear = App("green", "abc");

            var unchecked_ = PillBuilder.For(EntryFor(clear), clear, new InstallRecord { AppId = "p", Tag = "v2" }, null);
            var verified = PillBuilder.For(EntryFor(clear), clear, new InstallRecord { AppId = "p", Tag = "v1", Checked = true }, null);

            Assert.That(unchecked_.Any(p => p.Text == "Checked"), Is.False);
            Assert.That(verified.Any(p => p.Text == "Checked"), Is.True);
        }

        [Test]
        public void Pills_Ghostship_RecommendedAndRated_PlayersAsABadge()
        {
            var entry = LibraryBuilder.Build(Sample(), new CuratedList { Titles = { new CuratedEntry { Title = "super-mario-64", Rating = "Great" } } }, false).Single();
            var ghostship = entry.Projects.Single(p => p.Id == "ghostship");

            var pills = PillBuilder.For(entry, ghostship, null, null);

            Assert.That(pills.Select(p => p.Text).Take(3), Is.EqualTo(new[] { "Curated", "Recommended", "Great" }));
            Assert.That(pills.Any(p => p.Text.Contains("%")), Is.False);
            var badge = ScoreBadges.For(entry, ghostship).Single();
            Assert.That((badge.Score, badge.Label, badge.Source), Is.EqualTo(("97%", "Positive", "RecompLauncher")));
        }

        [Test]
        public void Pills_FullListGame_NoSourcePill()
        {
            var app = App("green", "abc");
            Assert.That(PillBuilder.For(EntryFor(app), app, null, null).Any(p => p.Text == "RecompLauncher"), Is.False);
        }

        [Test]
        public void Pills_NonDefaultProject_NotRecommended()
        {
            var app = App("green", null);
            var other = App("green", null);
            other.Id = "other";
            var entry = EntryFor(app);
            entry.Projects = new[] { app, other };

            Assert.That(PillBuilder.For(entry, other, null, null).Any(p => p.Text == "Recommended"), Is.False);
        }

        [Test]
        public void Recommended_ReasonIsCuratedNoteElseTitleWhy()
        {
            var app = App("green", null);
            var entry = EntryFor(app, new CuratedEntry { Note = "Most complete port" });
            entry.Title = new RlTitle { Why = "Picked by the catalog" };
            Assert.AreEqual("Most complete port", PillBuilder.RecommendedReason(entry));
            Assert.AreEqual("Most complete port", PillBuilder.For(entry, app, null, null).Single(p => p.Text == "Recommended").Tooltip);

            entry.Curated.Note = " ";
            Assert.AreEqual("Picked by the catalog", PillBuilder.RecommendedReason(entry));

            entry.Title = null;
            Assert.IsNull(PillBuilder.RecommendedReason(entry));
        }

        [Test]
        public void Pills_UpdateAndStatus()
        {
            var app = App("green", null);
            app.Status = "ended";
            app.Archived = true;
            var installed = new InstallRecord { AppId = "p", Tag = "v1.2" };

            var pills = PillBuilder.For(EntryFor(app), app, installed, "v1.3");

            Assert.That(pills.Select(p => p.Text), Does.Contain("Ended").And.Contain("Archived").And.Contain("Update v1.2 \u2192 v1.3"));
            Assert.That(PillBuilder.For(EntryFor(app), app, installed, "v1.2").Any(p => p.Text.StartsWith("Update")), Is.False);
        }

        [Test]
        public void Pills_UpdateOfLocatedInstall_NamesOnlyTheNewTag()
        {
            var app = App("green", null);
            var located = new InstallRecord { AppId = "p", Tag = null, Located = true };

            var pills = PillBuilder.For(EntryFor(app), app, located, "v1.3");

            Assert.That(pills.Select(p => p.Text), Does.Contain("Update \u2192 v1.3"));
        }

        [Test]
        public void Pills_AiAndMultiplayer()
        {
            var app = App("green", null);
            app.Ai = new RlAi { Uses = new List<string> { "code" }, By = "developer" };
            app.Tags = new List<string> { "Online", "Split Screen" };

            var pills = PillBuilder.For(EntryFor(app), app, null, null);

            Assert.That(pills.Select(p => p.Text), Does.Contain("AI: code").And.Contain("Online + Local"));
            Assert.That(PillBuilder.For(EntryFor(App("green", null)), App("green", null), null, null).Any(p => p.Text == "Online" || p.Text == "Local"), Is.False);
        }

        [Test]
        public void Pills_Delisted_HasNoLongerListedWarn()
        {
            var app = App("green", null);

            var pill = PillBuilder.For(EntryFor(app), app, null, null, true).Single(p => p.Text == "No longer listed");

            Assert.That(pill.Kind, Is.EqualTo(PillKind.Warn));
            Assert.That(PillBuilder.For(EntryFor(app), app, null, null).Any(p => p.Text == "No longer listed"), Is.False);
        }
    }
}
