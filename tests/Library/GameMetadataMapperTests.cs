using System.IO;
using System.Linq;
using NUnit.Framework;
using Playnite.SDK.Models;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class GameMetadataMapperTests
    {
        private static RlCatalog Sample()
        {
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "catalog-sample.json");
            return CatalogParser.Parse(File.ReadAllText(path));
        }

        private static CuratedList Curated()
        {
            return new CuratedList { Titles = { new CuratedEntry { App = "opentricky", Pick = "opentricky", Rating = "Great" } } };
        }

        private static (LibraryEntry Entry, RlApp Project) Tricky(bool curated)
        {
            var entry = LibraryBuilder.Build(Sample(), curated ? Curated() : new CuratedList(), !curated).Single(e => e.GameId == "g:xbox:ssxtricky");
            return (entry, entry.Projects.Single(p => p.Id == entry.DefaultProjectId));
        }

        [Test]
        public void Map_OpenTricky_IsSsxTrickyOnXbox()
        {
            var (entry, project) = Tricky(true);

            var meta = GameMetadataMapper.Map(entry, project, null);

            Assert.That(meta.Name, Is.EqualTo("SSX Tricky"));
            Assert.That(meta.GameId, Is.EqualTo("g:xbox:ssxtricky"));
            Assert.That(((MetadataNameProperty)meta.Source).Name, Is.EqualTo("RecompNite"));
            Assert.That(meta.Platforms.OfType<MetadataSpecProperty>().Select(p => p.Id), Is.EqualTo(new[] { "xbox" }));
            Assert.That(meta.IsInstalled, Is.False);
            Assert.That(meta.CoverImage.Path, Does.StartWith("https://"));
            Assert.That(meta.Tags.OfType<MetadataNameProperty>().Select(t => t.Name), Does.Contain("RecompNite: Great"));
            Assert.That(meta.Links.Single(l => l.Name == "RecompLauncher").Url, Is.EqualTo("https://recomplauncher.com/game/opentricky"));
            Assert.That(meta.Description, Does.Contain("What you need").And.Not.Contain(Common.Constants.Attribution));
        }

        [Test]
        public void Map_CommunityOnly_IsNotCreditedToRecompLauncher()
        {
            var (entry, project) = Tricky(false);
            foreach (var p in entry.Projects) p.Community = true;

            var meta = GameMetadataMapper.Map(entry, project, null);

            Assert.That(((MetadataNameProperty)meta.Source).Name, Is.EqualTo("Community Discovered"));
            Assert.That(meta.Description, Does.Not.Contain("Catalog data from RecompLauncher"));
            Assert.That(meta.Links.Select(l => l.Name), Does.Not.Contain("RecompLauncher"));
        }

        [Test]
        public void LauncherPage_GameOfACollection_IsItsOwn_OnlyForThatCollection()
        {
            var halo = new RlSubGame { Id = "halo" };
            var collection = new RlApp { Id = "chupathingyce", Games = new System.Collections.Generic.List<RlSubGame> { halo } };
            var entry = new LibraryEntry { SubGame = halo };

            Assert.That(GameMetadataMapper.LauncherPage(entry, collection), Is.EqualTo("https://recomplauncher.com/game/chupathingyce--halo"));
            Assert.That(GameMetadataMapper.LauncherPage(entry, new RlApp { Id = "other-port" }), Is.EqualTo("https://recomplauncher.com/game/other-port"));
        }

        [Test]
        public void CorrectedLinks_ReplacesOnlyTheOldHomePageLink()
        {
            var (entry, project) = Tricky(true);
            var own = new Link("RecompLauncher", "https://recomplauncher.com/all");
            var links = new[] { new Link("Project", "https://github.com/a/b"), new Link("RecompLauncher", "https://recomplauncher.com"), own };

            Assert.That(GameMetadataMapper.CorrectedLinks(links, entry, project).Select(l => l.Url),
                Is.EqualTo(new[] { "https://github.com/a/b", "https://recomplauncher.com/game/opentricky", "https://recomplauncher.com/all" }));
            Assert.That(GameMetadataMapper.CorrectedLinks(new[] { own }, entry, project), Is.Null);

            project.Community = true;
            Assert.That(GameMetadataMapper.CorrectedLinks(links, entry, project).Select(l => l.Url), Does.Not.Contain("https://recomplauncher.com"));
        }

        [Test]
        public void CorrectedLinks_GitLabPort_ProjectLinkLeavesGitHub()
        {
            var (entry, project) = Tricky(true);
            project.Repo = "gitlab:g/p";
            var links = new[] { new Link("Project", "https://github.com/g/p"), new Link("Mine", "https://github.com/g/p") };

            Assert.That(GameMetadataMapper.CorrectedLinks(links, entry, project).Select(l => l.Url),
                Is.EqualTo(new[] { "https://gitlab.com/g/p", "https://github.com/g/p" }));
        }

        [Test]
        public void CopyText_ReplacesOnlyWhatTheCatalogStates()
        {
            var (entry, project) = Tricky(true);
            entry.Title = null;
            var details = GameMetadataMapper.Map(entry, project, null);
            details.ReleaseDate = null;
            var game = new Game("ssx tricky (old)")
            {
                Description = "mine", ReleaseDate = new ReleaseDate(2001), CommunityScore = 40, UserScore = 90, Favorite = true, Playtime = 60,
                Links = new System.Collections.ObjectModel.ObservableCollection<Link> { new Link("Guide", "https://example.org/guide"), new Link("Project", "https://example.org/old") }
            };

            GameMetadataMapper.CopyText(details, game);

            Assert.That((game.Name, game.Description), Is.EqualTo((details.Name, details.Description)));
            Assert.That((game.ReleaseDate, game.CommunityScore), Is.EqualTo(((ReleaseDate?)new ReleaseDate(2001), (int?)40)));
            Assert.That((game.UserScore, game.Favorite, game.Playtime), Is.EqualTo(((int?)90, true, 60ul)));
            Assert.That(game.Links.Select(l => l.Name), Is.EquivalentTo(details.Links.Select(l => l.Name).Concat(new[] { "Guide" })));
        }

        [Test]
        public void Map_FullListEntry_SourceRecompLauncher_HasAttribution()
        {
            var (entry, project) = Tricky(false);

            var meta = GameMetadataMapper.Map(entry, project, null);

            Assert.That(((MetadataNameProperty)meta.Source).Name, Is.EqualTo("RecompLauncher"));
            Assert.That(meta.Description, Does.Contain(Common.Constants.Attribution));
        }

        [Test]
        public void Map_CatalogText_IsHtmlEncoded()
        {
            var (entry, project) = Tricky(true);
            project.Blurb = "<script>alert(1)</script> & more";

            var meta = GameMetadataMapper.Map(entry, project, null);

            Assert.That(meta.Description, Does.Contain("&lt;script&gt;").And.Not.Contain("<script>"));
        }

        [Test]
        public void Map_Description_AboutTheGameFirst_ThenThePort_AllCatalogTextEncoded()
        {
            var (entry, project) = Tricky(true);
            project.About = new RlAbout
            {
                Summary = "A <b>snowboarding</b> game.", Released = "2001-11-05", Developer = "EA Canada",
                Genres = new System.Collections.Generic.List<string> { "Sport", " ", "Racing" }, Series = "SSX"
            };
            project.Features = new System.Collections.Generic.List<string> { "Widescreen <i>", "", "60 fps" };

            var html = GameMetadataMapper.Map(entry, project, null).Description;

            Assert.That(html, Does.StartWith("<h2>About the game</h2><p>A &lt;b&gt;snowboarding&lt;/b&gt; game.</p><p>2001 &#183; EA Canada &#183; Sport, Racing &#183; SSX</p><h2>This port</h2>"));
            Assert.That(html, Does.Contain("<ul><li>Widescreen &lt;i&gt;</li><li>60 fps</li></ul>"));
            Assert.That(html.IndexOf("<h2>This port</h2>"), Is.LessThan(html.IndexOf("What you need")));
        }

        [Test]
        public void Map_ReleaseDate_IsTheGames_NeverThePorts()
        {
            var (entry, project) = Tricky(true);
            project.Released = "2026-11-13";
            project.ReleasedAt = "2026-11-13T12:17:52Z";
            project.First = "2026-10-04";
            project.About = new RlAbout { Released = "2001-11-05" };

            Assert.That(GameMetadataMapper.Map(entry, project, null).ReleaseDate, Is.EqualTo(new ReleaseDate(2001, 11, 5)));

            project.About = new RlAbout { Name = "SSX Tricky" };

            Assert.That(GameMetadataMapper.Map(entry, project, null).ReleaseDate, Is.Null, "no game date: none, not the port's");
        }

        [Test]
        public void Map_Description_NoAboutData_NoEmptyHeadingsOrList()
        {
            var (entry, project) = Tricky(true);
            project.About = new RlAbout { Name = "SSX Tricky" };
            project.Features = null;
            project.Needs = " ";
            project.Boot = null;

            var html = GameMetadataMapper.Map(entry, project, null).Description;

            Assert.That(html, Does.Not.Contain("About the game").And.Not.Contain("<ul>").And.Not.Contain("What you need"));
            Assert.That(html, Does.StartWith("<h2>This port</h2>"));
        }

        [Test]
        public void Description_Tiles_LabelEveryFact_AndIgdbRatesTheGame()
        {
            var (entry, project) = Tricky(true);
            project.About = new RlAbout
            {
                Released = "2000-04-27", Developer = "Nintendo EAD", Publisher = "Nintendo", Genres = new System.Collections.Generic.List<string> { "Puzzle", "Adventure" },
                Series = "The Legend of Zelda", Modes = new System.Collections.Generic.List<string> { "Single player" }, Rating = 87.6,
                Url = "https://www.igdb.com/games/the-legend-of-zelda-majora-s-mask"
            };

            var d = GameDescription.For(entry, project);

            Assert.That(d.Tiles.Select(t => t.Label + ": " + t.Value), Is.EqualTo(new[]
            {
                "Released: 2000", "Developer: Nintendo EAD", "Publisher: Nintendo", "Genres: Puzzle, Adventure", "Series: The Legend of Zelda", "Modes: Single player"
            }));
            Assert.That((d.Rating.Score, d.Rating.Source, d.Rating.Url), Is.EqualTo(("88", "IGDB", "https://www.igdb.com/games/the-legend-of-zelda-majora-s-mask")));
            project.About.Url = "http://elsewhere.example/x";
            Assert.That(GameDescription.For(entry, project).Rating.Url, Is.Null);
        }

        [Test]
        public void Description_MissingFieldsAreNull_FactsSkipWhatIsMissing()
        {
            var (entry, project) = Tricky(true);
            project.About = new RlAbout { Released = "not a date", Series = "SSX" };
            project.Blurb = "";
            project.Features = new System.Collections.Generic.List<string> { "a", "A", "b" };

            var d = GameDescription.For(entry, project);

            Assert.That(d.Summary, Is.Null);
            Assert.That(d.Facts, Is.EqualTo("SSX"));
            Assert.That(d.Tiles.Select(t => t.Label), Is.EqualTo(new[] { "Series" }));
            Assert.That(d.Rating, Is.Null);
            Assert.That(d.HasAbout, Is.True);
            Assert.That(d.Blurb, Is.Null);
            Assert.That(d.Features, Is.EqualTo(new[] { "a", "b" }));
        }

        [Test]
        public void Map_Installed_SetsInstallDirectory()
        {
            var (entry, project) = Tricky(true);

            var meta = GameMetadataMapper.Map(entry, project, new InstallRecord { AppId = project.Id, Folder = @"C:\RecompNite\opentricky", Program = "Tricky.exe" },
                path => path == @"C:\RecompNite\opentricky\Tricky.exe");

            Assert.That(meta.IsInstalled, Is.True);
            Assert.That(meta.InstallDirectory, Is.EqualTo(@"C:\RecompNite\opentricky"));
        }

        // a folder deleted by hand or on an unplugged drive
        [Test]
        public void Map_RecordedProgramMissing_IsNotInstalled()
        {
            var (entry, project) = Tricky(true);

            var meta = GameMetadataMapper.Map(entry, project, new InstallRecord { AppId = project.Id, Folder = @"C:\RecompNite\opentricky", Program = "Tricky.exe" },
                path => false);

            Assert.That(meta.IsInstalled, Is.False);
        }

        [Test]
        public void Map_CuratedNote_IsLabelledAndEncoded_AndNoAiTagMatchesPill()
        {
            var (entry, project) = Tricky(true);
            entry.Curated.Note = "Needs <b>USA</b> disc";
            entry.Curated.Ai = new RlAi { Uses = new System.Collections.Generic.List<string>() };

            var meta = GameMetadataMapper.Map(entry, project, null);

            Assert.That(meta.Description, Does.Contain("RecompNite&#39;s note: Needs &lt;b&gt;USA&lt;/b&gt; disc").Or.Contain("RecompNite's note: Needs &lt;b&gt;USA&lt;/b&gt; disc"));
            Assert.That(meta.Tags.OfType<MetadataNameProperty>().Select(t => t.Name), Does.Contain("No AI"));
        }

        [Test]
        public void Map_UntrustedUrls_AreDropped()
        {
            var (entry, project) = Tricky(true);
            project.Repo = "x/../../y";
            project.Cover = "file:///C:/secret.png";
            project.Icon = @"\\server\share\i.png";
            project.About = new RlAbout { Url = "https://evil.com/games/x" };

            var meta = GameMetadataMapper.Map(entry, project, null);

            Assert.That(meta.Links.Select(l => l.Name), Is.EqualTo(new[] { "RecompLauncher" }));
            Assert.That(meta.CoverImage, Is.Null);
            Assert.That(meta.Icon, Is.Null);
        }
    }
}
