using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Library;
using RecompNite.Net;
using RecompNite.Playnite;
using RecompNite.Tests.Net;

namespace RecompNite.Tests.Playnite
{
    [TestFixture]
    public class InstallControllerTests
    {
        private string _root;
        private FakeDialogs _dialogs;
        private PortHost _host;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _dialogs = new FakeDialogs();
            _host = new PortHost
            {
                Dialogs = _dialogs,
                Installs = new InstallStore(Path.Combine(_root, "installs.json")),
                InstallRoot = () => _root
            };
        }

        [TearDown]
        public void TearDown() => FolderRemover.Delete(_root);

        private static LibraryEntry Entry(RlApp app) => new LibraryEntry { GameId = "g", Name = "Game", Projects = new List<RlApp> { app }, DefaultProjectId = app.Id };

        // about half the ports name no program in the catalog
        [Test]
        public void Locate_CatalogNamesNoProgram_AsksForIt()
        {
            var app = new RlApp { Id = "someport", Name = "Some Port" };
            var folder = Path.Combine(_root, "Games", "Some Port");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "port.exe"), "");
            File.WriteAllText(Path.Combine(folder, "settings.exe"), "");
            _dialogs.Folders.Enqueue(folder);
            _dialogs.Files.Enqueue(Path.Combine(folder, "port.exe"));

            var record = RecompNiteInstallController.Locate(_host, Entry(app), app, "Game");

            Assert.That(record?.Program, Is.EqualTo("port.exe"));
            Assert.That(_dialogs.Files, Is.Empty, "the player was asked");
            Assert.That(record.Located, Is.True);
            Assert.That(_host.Installs.Get(app.Id)?.Folder, Is.EqualTo(folder));
        }

        [Test]
        public void InstallProject_FolderAlreadyHoldsFiles_PlayerSaysNo_ChangesNothing()
        {
            var app = new RlApp { Id = "2ship2harkinian", Name = "2 Ship 2 Harkinian" };
            var folder = Path.Combine(_root, app.Id);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "mm.o2r"), "mine");
            _dialogs.Answer = MessageBoxResult.No;

            var record = RecompNiteInstallController.InstallProject(_host, Entry(app), app, "Game");

            Assert.That(record, Is.Null);
            Assert.That(_dialogs.Shown, Has.Count.EqualTo(1));
            StringAssert.Contains(folder, _dialogs.Shown[0]);
            Assert.That(Directory.GetFileSystemEntries(folder), Is.EqualTo(new[] { Path.Combine(folder, "mm.o2r") }));
            Assert.That(_host.Installs.Get(app.Id), Is.Null);
        }

        [Test]
        public void InstallProject_AskFolder_InstallsUnderThePickedOne()
        {
            var app = new RlApp { Id = "2ship2harkinian", Name = "2 Ship 2 Harkinian" };
            var picked = Path.Combine(_root, "Games");
            var folder = Path.Combine(picked, app.Id);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "mm.o2r"), "mine");
            _host.AskInstallFolder = () => true;
            _dialogs.Choices.Enqueue("Choose folder…");
            _dialogs.Folders.Enqueue(picked);

            Assert.That(RecompNiteInstallController.InstallProject(_host, Entry(app), app, "Game"), Is.Null);
            StringAssert.Contains(Path.Combine(_root, app.Id), _dialogs.Shown[0]);
            StringAssert.Contains(folder, _dialogs.Shown[1]);
        }

        // neither site lists it: nothing goes on before the player has read the warning and agreed
        [TestCase("Cancel", null)]
        [TestCase("View on GitHub", "https://github.com/maker/port")]
        [TestCase("Install anyway", null)]
        public void InstallProject_CommunityPort_AsksFirst(string answer, string opened)
        {
            var app = new RlApp { Id = "community-port", Name = "Port", Repo = "maker/port", Community = true };
            string url = null;
            _host.OpenUrl = u => url = u;
            _host.AskInstallFolder = () => true;
            _dialogs.Choices.Enqueue(answer);
            // the next question, reached only by agreeing
            _dialogs.Choices.Enqueue("Cancel");

            Assert.That(RecompNiteInstallController.InstallProject(_host, Entry(app), app, "Game"), Is.Null);

            Assert.That(_dialogs.Shown[0], Is.EqualTo("Port has not been scanned or tested by RecompNite.\nIt is not listed on RecompLauncher or RecompHaven.\nCheck the project yourself before installing."));
            Assert.That(_dialogs.Shown, Has.Count.EqualTo(answer == "Install anyway" ? 2 : 1));
            Assert.That(url, Is.EqualTo(opened));
        }

        // "Locate existing install…" downloads nothing and asks nothing, so the first update is where the player must agree
        [Test]
        public void Update_CommunityPortNeverAgreedTo_AsksFirst()
        {
            var app = new RlApp { Id = "community-port", Name = "Port", Repo = "maker/port", Community = true };
            _host.Installs.Put(new InstallRecord { AppId = app.Id, Folder = _root, Program = "port.exe", Tag = "v1" });
            var http = new FakeHandler().Reply(HttpStatusCode.OK, "[{\"tag_name\":\"v2\"}]");
            _host.Installer = new PortInstaller(new ReleasesClient(new CachedFetcher(Path.Combine(_root, "cache"), http, () => DateTime.UtcNow, "RecompNite/test"), new CachedFetcher(Path.Combine(_root, "cache"), http, () => DateTime.UtcNow, "RecompNite/test")),
                http, _root, "RecompNite/test");
            _dialogs.RunsProgress = true;
            _dialogs.Choices.Enqueue("Cancel");

            Assert.That(new UpdateActions(_host).Update(new global::Playnite.SDK.Models.Game("Game"), Entry(app), app), Is.False);

            StringAssert.EndsWith("Check the project yourself before updating.", _dialogs.Shown.Single());
            Assert.That(_host.Installs.Get(app.Id).Tag, Is.EqualTo("v1"));
        }

        [Test]
        public void ConfirmUnvettedUpdate_AgreedBefore_DoesNotAskAgain()
        {
            var app = new RlApp { Id = "community-port", Repo = "maker/port", Community = true };

            Assert.That(RecompNiteInstallController.ConfirmUnvettedUpdate(_host, app, new InstallRecord { UnscannedAccepted = true }, "Game"), Is.True);
            Assert.That(_dialogs.Shown, Is.Empty);
        }

        [Test]
        public void InstallProject_CommunityPortOnRecompHaven_DoesNotAsk()
        {
            var app = new RlApp { Id = "community-port", Name = "Port", Repo = "maker/port", Community = true, Haven = new HavenProject() };
            _host.AskInstallFolder = () => true;
            _dialogs.Choices.Enqueue("Cancel");

            RecompNiteInstallController.InstallProject(_host, Entry(app), app, "Game");

            StringAssert.StartsWith("Install Port in ", _dialogs.Shown.Single());
        }

        [Test]
        public void InstallProject_AskFolder_Cancelled_ChangesNothing()
        {
            var app = new RlApp { Id = "2ship2harkinian", Name = "2 Ship 2 Harkinian" };
            _host.AskInstallFolder = () => true;
            _dialogs.Choices.Enqueue("Cancel");

            Assert.That(RecompNiteInstallController.InstallProject(_host, Entry(app), app, "Game"), Is.Null);
            Assert.That(Directory.Exists(Path.Combine(_root, app.Id)), Is.False);
        }

        // some projects' own servers turn downloads down: the player gets the way to the project's page
        [Test]
        public void InstallProject_OwnServerRefuses_OffersTheProjectPage()
        {
            var app = new RlApp { Id = "vodka", Name = "VODKA", Repo = "forgejo:git.vodka.build/skuza/vodka", Tag = "v1",
                Files = new Dictionary<string, RlFile> { { "windows", new RlFile { Name = "vodka.zip", Scan = "green", Sha256 = "00" } } } };
            var http = new FakeHandler().Reply(HttpStatusCode.Forbidden, "");
            _host.Installer = new PortInstaller(new ReleasesClient(new CachedFetcher(Path.Combine(_root, "cache"), http, () => DateTime.UtcNow, "RecompNite/test"), new CachedFetcher(Path.Combine(_root, "cache"), http, () => DateTime.UtcNow, "RecompNite/test")),
                http, _root, "RecompNite/test");
            string url = null;
            _host.OpenUrl = u => url = u;
            _dialogs.RunsProgress = true;
            _dialogs.Choices.Enqueue("Open project page");

            Assert.That(RecompNiteInstallController.InstallProject(_host, Entry(app), app, "Game"), Is.Null);

            StringAssert.Contains("git.vodka.build could not be reached", _dialogs.Shown.Single());
            Assert.That(url, Is.EqualTo("https://git.vodka.build/skuza/vodka"));
        }
    }
}
