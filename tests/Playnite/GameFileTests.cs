using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Playnite;

namespace RecompNite.Tests.Playnite
{
    [TestFixture]
    public class GameFileTests
    {
        private string _root;
        private FakeDialogs _dialogs;
        private PortHost _host;
        private InstallRecord _record;

        private static readonly RlApp Port = new RlApp
        {
            Id = "discport", Name = "Disc Port",
            Launcher = new RlManifest { Start = new RlStart { Args = new List<string> { "--iso", "{game}" } }, Game = new RlGameInput { Kind = "iso" } }
        };

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            File.WriteAllText(Path.Combine(_root, "port.exe"), "");
            _dialogs = new FakeDialogs();
            _host = new PortHost { Dialogs = _dialogs, Installs = new InstallStore(Path.Combine(_root, "installs.json")) };
            _record = new InstallRecord { AppId = Port.Id, Folder = _root, Program = "port.exe" };
            _host.Installs.Put(_record);
        }

        [TearDown]
        public void TearDown() => FolderRemover.Delete(_root);

        [Test]
        public void Cancelled_ReturnsFalse_AndRecordsNothing()
        {
            Assert.That(RecompNitePlayController.EnsureGameFile(_host, "Game", Port, _record), Is.False);
            Assert.That(_host.Installs.Get(Port.Id).GameFilePath, Is.Null);
        }

        [Test]
        public void Chosen_IsRecorded_AndNotAskedAgain()
        {
            var iso = Path.Combine(_root, "game.iso");
            File.WriteAllText(iso, "");
            _dialogs.Files.Enqueue(iso);

            Assert.That(RecompNitePlayController.EnsureGameFile(_host, "Game", Port, _record), Is.True);
            Assert.That(_host.Installs.Get(Port.Id).GameFilePath, Is.EqualTo(iso));

            var asked = _dialogs.Shown.Count;
            Assert.That(RecompNitePlayController.EnsureGameFile(_host, "Game", Port, _host.Installs.Get(Port.Id)), Is.True);
            Assert.That(_dialogs.Shown.Count, Is.EqualTo(asked));
        }

        [Test]
        public void PlayedByRecompLauncher_NeverAsks()
        {
            _host.LauncherProgram = r => @"C:\RL\RecompLauncher.exe";
            Assert.That(RecompNitePlayController.EnsureGameFile(_host, "Game", Port, _record), Is.True);
            Assert.That(_dialogs.Shown, Is.Empty);
        }
    }
}
