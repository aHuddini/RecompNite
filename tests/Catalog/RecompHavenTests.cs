using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Library;

namespace RecompNite.Tests.Catalog
{
    [TestFixture]
    public class RecompHavenTests
    {
        private const string Script =
            "/*\n * RecompHaven data [with brackets] in the header\n */\n" +
            "window.RECOMPHAVEN_META = {\"snapshot\": \"2026-12-10\"};\n\n" +
            "window.RECOMPS = [\n" +
            "{\"id\": \"mm\", \"title\": \"Majora's Mask\", \"repo\": \"https://github.com/Zelda64Recomp/Zelda64Recomp\", \"stage\": \"released\", \"quality\": \"S\", \"ai\": false},\n" +
            "{\"id\": \"hidden\", \"title\": \"Hidden\", \"repo\": \"https://github.com/a/b\", \"romFiles\": [\"game.z64\"]},\n" +
            "{\"id\": \"odd\", \"ai\": \"maybe\"},\n" +
            "{\"id\": \"gl\", \"title\": \"Elsewhere\", \"repo\": \"https://gitlab.com/x/y\", \"quality\": \"B\", \"ai\": true}\n" +
            "];\n";

        [Test]
        public void Parse_ReadsTheListInsideTheScript_LeavesOutWhatTheSiteHidesAndWhatCannotBeRead()
        {
            var projects = RecompHaven.Parse(Script);

            Assert.That(projects.Select(p => p.Id), Is.EqualTo(new[] { "mm", "gl" }));
            Assert.That(projects[0].Grade, Is.EqualTo("Definitive"));
            Assert.That(projects[1].Ai, Is.True);
        }

        [TestCase("<html>maintenance</html>")]
        [TestCase("window.RECOMPS = [\n];\n")]
        [TestCase("window.RECOMPS = [{\"id\": \"a\",")]
        public void Parse_NoUsableList_Throws(string script)
        {
            Assert.Throws<CatalogFormatException>(() => RecompHaven.Parse(script));
        }

        [TestCase("Zelda64Recomp/Zelda64Recomp", "zelda64recomp/zelda64recomp")]
        [TestCase("https://github.com/Zelda64Recomp/Zelda64Recomp", "zelda64recomp/zelda64recomp")]
        [TestCase("https://www.github.com/a/b.git", "a/b")]
        [TestCase("https://github.com/a/b/", "a/b")]
        [TestCase("https://gitlab.com/a/b", null)]
        [TestCase("https://github.com/a/b/tree/main", null)]
        [TestCase("", null)]
        public void RepoKey(string repo, string key)
        {
            Assert.That(RecompHaven.RepoKey(repo), Is.EqualTo(key));
        }

        [Test]
        public void Attach_GivesEachAppTheEntryForItsRepository()
        {
            var shared = new RlApp { Id = "mm", Repo = "zelda64recomp/zelda64recomp" };
            var alone = new RlApp { Id = "other", Repo = "someone/else" };
            var catalog = new RlCatalog { Apps = new List<RlApp> { shared, alone } };

            RecompHaven.Attach(catalog, RecompHaven.Parse(Script));

            Assert.That(shared.Haven.Id, Is.EqualTo("mm"));
            Assert.That(alone.Haven, Is.Null);
        }

        // the cases tools/build_pages.py names, so the link lands on the game's page
        [TestCase("Madden Football 64", "madden-football-64")]
        [TestCase("Daytona USA (Arcade)", "daytona-usa")]
        [TestCase("Sonic the Hedgehog (2006)", "sonic-the-hedgehog-2006")]
        [TestCase("Majora's Mask", "majoras-mask")]
        [TestCase("Pokémon Snap", "pokemon-snap")]
        [TestCase("Dr. Mario 64", "dr-mario-64")]
        public void PageUrl_IsTheSitesSlugOfTheTitle(string title, string slug)
        {
            Assert.That(new HavenProject { Title = title }.PageUrl, Is.EqualTo("https://recomphaven.com/games/" + slug + "/"));
        }

        [Test]
        public void GradeBadge_NamesRecompHaven_TheStage_AndLinksTheGamesPage()
        {
            var app = new RlApp { Haven = new HavenProject { Quality = "a", Stage = "beta", Title = "Majora's Mask", Ai = true } };

            var badge = ScoreBadges.For(new LibraryEntry(), app).Single();

            Assert.That((badge.Score, badge.Label, badge.Source, badge.Grade), Is.EqualTo(("A", "Complete", "RecompHaven", "A")));
            Assert.That(badge.Tooltip, Is.EqualTo("Graded by RecompHaven · Beta · Flags AI-generated code"));
            Assert.That(badge.Url, Is.EqualTo("https://recomphaven.com/games/majoras-mask/"));
            Assert.That(ScoreBadges.For(new LibraryEntry(), new RlApp { Haven = new HavenProject { Quality = "?" } }), Is.Empty);
            Assert.That(ScoreBadges.For(new LibraryEntry(), new RlApp()), Is.Empty);
        }

        [Test]
        public void Ai_RecompHavenSpeaksOnlyWhereRecompLauncherIsSilent_AndIsNamed()
        {
            var flagged = new HavenProject { Ai = true };

            var d = AiUsageFormatter.Describe(new RlApp { Haven = flagged }, null);
            Assert.That(d.Source, Is.EqualTo(AiSource.RecompHaven));
            Assert.That(d.Sentence, Is.EqualTo("AI used for code — flagged by RecompHaven"));

            d = AiUsageFormatter.Describe(new RlApp { Haven = new HavenProject { Ai = false } }, null);
            Assert.That(d.Source, Is.EqualTo(AiSource.NotStated));

            var art = new RlApp { Ai = new RlAi { Uses = new List<string> { "art" }, By = "developer" }, Haven = flagged };
            d = AiUsageFormatter.Describe(art, null);
            Assert.That(d.Source, Is.EqualTo(AiSource.Developer));
            Assert.That(d.Sentence, Does.EndWith("RecompHaven flags AI-generated code"));
        }
    }
}
