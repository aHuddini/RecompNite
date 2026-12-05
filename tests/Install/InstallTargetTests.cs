using System;
using System.IO;
using System.Net.Http;
using System.Text;
using NUnit.Framework;
using RecompNite.Install;
using RecompNite.Library;
using SharpCompress.Common;
using SharpCompress.Writers;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class InstallTargetTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 4, 10, 11, 12);
        private string _root;
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            _folder = Path.Combine(_root, "port");
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown() => FolderRemover.Delete(_root);

        private static PortInstaller Installer() => new PortInstaller(null, new HttpClientHandler(), Path.GetTempPath(), "test");

        private string Zip(params string[] nameThenContent)
        {
            var zip = Path.Combine(_root, "new.zip");
            using (var fs = File.Create(zip))
            using (var w = WriterFactory.Open(fs, ArchiveType.Zip, new WriterOptions(CompressionType.Deflate)))
                for (var i = 0; i < nameThenContent.Length; i += 2)
                    w.Write(nameThenContent[i], new MemoryStream(Encoding.UTF8.GetBytes(nameThenContent[i + 1])), null);
            return zip;
        }

        private string Read(string relative) => File.ReadAllText(Path.Combine(_folder, relative));

        [Test]
        public void Undo_FolderWithFiles_PutsReplacedFilesBack_AndRemovesAddedOnes()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "Game.exe"), "old");
            File.WriteAllText(Path.Combine(_folder, "save.dat"), "mine");
            var target = new InstallTarget(_folder);

            target.Place(Installer(), DownloadKind.Archive, Zip("Game.exe", "new", "data/x.bin", "bin"), null, Now);
            Assert.That(target.HeldFiles, Is.True);
            Assert.That(Read("Game.exe"), Is.EqualTo("new"));

            target.Undo(_root);

            Assert.That(Read("Game.exe"), Is.EqualTo("old"));
            Assert.That(Read("save.dat"), Is.EqualTo("mine"));
            Assert.That(Directory.GetFileSystemEntries(_folder), Has.Length.EqualTo(2));
        }

        [Test]
        public void Place_FolderWithFiles_KeepsACopyOfWhatItReplaces()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "Game.exe"), "old");
            var download = Path.Combine(_root, "Game.exe");
            File.WriteAllText(download, "new");

            new InstallTarget(_folder).Place(Installer(), DownloadKind.SingleProgram, download, null, Now);

            Assert.That(Read("Game.exe"), Is.EqualTo("new"));
            var copies = Directory.GetFiles(Path.Combine(_folder, ".recompnite-backup"), "Game.exe", SearchOption.AllDirectories);
            Assert.That(copies, Has.Length.EqualTo(1));
            Assert.That(File.ReadAllText(copies[0]), Is.EqualTo("old"));
        }

        // the unpack fails and the original cannot be put back either: its copy is the player's only one
        [Test]
        public void Undo_AfterAFailedPlace_KeepsACopyThatCouldNotBeRestored()
        {
            Directory.CreateDirectory(_folder);
            var game = Path.Combine(_folder, "Game.exe");
            File.WriteAllText(game, "old");
            var target = new InstallTarget(_folder);

            using (new FileStream(game, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Catch<IOException>(() => target.Place(Installer(), DownloadKind.Archive, Zip("Game.exe", "new"), null, Now));
                target.Undo(_root);
            }

            var copies = Directory.GetFiles(Path.Combine(_folder, ".recompnite-backup"), "Game.exe", SearchOption.AllDirectories);
            Assert.That(copies, Has.Length.EqualTo(1));
            Assert.That(File.ReadAllText(copies[0]), Is.EqualTo("old"));
        }

        [Test]
        public void Undo_BackupFolderIsAJunction_LeavesWhatItPointsAt()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "Game.exe"), "old");
            var outside = Path.Combine(_root, "outside");
            Directory.CreateDirectory(Path.Combine(outside, "before-install-20261204-101112"));
            File.WriteAllText(Path.Combine(outside, "before-install-20261204-101112", "keep.txt"), "theirs");
            UninstallPlanTests.Junction(Path.Combine(_folder, ".recompnite-backup"), outside);
            var target = new InstallTarget(_folder);

            Assert.Throws<InvalidOperationException>(() => target.Place(Installer(), DownloadKind.Archive, Zip("Game.exe", "new"), null, Now));
            target.Undo(_root);

            Assert.That(File.Exists(Path.Combine(outside, "before-install-20261204-101112", "keep.txt")), Is.True);
            Assert.That(Read("Game.exe"), Is.EqualTo("old"));
        }

        [Test]
        public void Undo_CreatedFolder_WithReadOnlyFile_IsRemoved()
        {
            var target = new InstallTarget(_folder);
            target.Place(Installer(), DownloadKind.Archive, Zip("Game.exe", "new"), null, Now);
            File.SetAttributes(Path.Combine(_folder, "Game.exe"), FileAttributes.ReadOnly);

            Assert.That(target.HeldFiles, Is.False);
            target.Undo(_root);

            Assert.That(Directory.Exists(_folder), Is.False);
        }
    }
}
