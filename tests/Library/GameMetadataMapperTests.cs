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
            Assert.That(meta.Links.Select(l => l.Name), Does.Contain("RecompLauncher"));
            Assert.That(meta.Description, Does.Contain("What you need").And.Not.Contain(Common.Constants.Attribution));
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
