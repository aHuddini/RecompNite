using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;
using RecompNite.Install;
using SharpCompress.Common;
using SharpCompress.Writers;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class ArchiveExtractorTests
    {
        private string _dir;
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            _folder = Path.Combine(_dir, "install");
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_dir, true);

        private static KeyValuePair<string, string> E(string name, string content = "x") => new KeyValuePair<string, string>(name, content);

        private string Build(string fileName, ArchiveType type, CompressionType compression, params KeyValuePair<string, string>[] entries)
        {
            var path = Path.Combine(_dir, fileName);
            using (var fs = File.Create(path))
            using (var writer = WriterFactory.Open(fs, type, new WriterOptions(compression)))
                foreach (var e in entries)
                    writer.Write(e.Key, new MemoryStream(Encoding.UTF8.GetBytes(e.Value)), null);
            return path;
        }

        // entry names are written verbatim, which SharpCompress's writer may tidy away
        private string BuildRawZip(params string[] names)
        {
            var path = Path.Combine(_dir, "raw.zip");
            using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
                foreach (var n in names)
                    using (var w = new StreamWriter(zip.CreateEntry(n).Open())) w.Write("x");
            return path;
        }

        private string Read(params string[] parts) => File.ReadAllText(Path.Combine(new[] { _folder }.Concat(parts).ToArray()));

        [Test]
        public void Extract_SingleTopFolder_IsFlattened()
        {
            var zip = Build("a.zip", ArchiveType.Zip, CompressionType.Deflate, E("Game-1.0/Game.exe", "exe"), E("Game-1.0/data/x.bin", "bin"));

            var written = ArchiveExtractor.ExtractOver(zip, _folder, null);

            Assert.That(Read("Game.exe"), Is.EqualTo("exe"));
            Assert.That(Read("data", "x.bin"), Is.EqualTo("bin"));
            Assert.That(written, Is.EquivalentTo(new[] { "Game.exe", Path.Combine("data", "x.bin") }));
        }

        // shaped like rac-its-how-you-use-it: the catalog's program sits inside the archive's one top folder
        [Test]
        public void Extract_SingleTopFolder_TheCatalogNames_IsKept()
        {
            const string top = "RaC Its How You Use It";
            var zip = Build("rac.zip", ArchiveType.Zip, CompressionType.Deflate, E(top + "/" + top + ".exe", "exe"), E(top + "/data/x.bin", "bin"));
            var app = new RecompNite.Catalog.RlApp
            {
                Launcher = new RecompNite.Catalog.RlManifest { Start = new RecompNite.Catalog.RlStart { Program = new List<string> { top + "/" + top + ".exe" } } }
            };

            ArchiveExtractor.ExtractOver(zip, _folder, null, ProgramResolver.CatalogTopFolders(app));

            Assert.That(ProgramResolver.Resolve(app, _folder), Is.EqualTo(Path.Combine(top, top + ".exe")));
        }

        [Test]
        public void Extract_RootFiles_StayAtRoot()
        {
            var zip = Build("a.zip", ArchiveType.Zip, CompressionType.Deflate, E("Game.exe", "exe"), E("Game/data.bin", "bin"));

            ArchiveExtractor.ExtractOver(zip, _folder, null);

            Assert.That(Read("Game.exe"), Is.EqualTo("exe"));
            Assert.That(Read("Game", "data.bin"), Is.EqualTo("bin"));
        }

        [Test]
        public void ExtractOver_KeepsFilesNotInArchive_AndBacksUpOverwritten()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "saves"));
            File.WriteAllText(Path.Combine(_folder, "saves", "a.sav"), "save");
            File.WriteAllText(Path.Combine(_folder, "Game.exe"), "old");
            var backup = Path.Combine(_dir, "backup");
            var zip = Build("a.zip", ArchiveType.Zip, CompressionType.Deflate, E("Game-2.0/Game.exe", "new"), E("Game-2.0/readme.txt", "hi"));

            ArchiveExtractor.ExtractOver(zip, _folder, backup);

            Assert.That(Read("saves", "a.sav"), Is.EqualTo("save"));
            Assert.That(Read("Game.exe"), Is.EqualTo("new"));
            Assert.That(File.ReadAllText(Path.Combine(backup, "Game.exe")), Is.EqualTo("old"));
            Assert.That(File.Exists(Path.Combine(backup, "readme.txt")), Is.False);
        }

        [Test]
        public void Extract_TarGz_Works()
        {
            var tgz = Build("a.tar.gz", ArchiveType.Tar, CompressionType.GZip, E("Game-1.0/Game.exe", "exe"), E("Game-1.0/data/x.bin", "bin"));

            ArchiveExtractor.ExtractOver(tgz, _folder, null);

            Assert.That(Read("Game.exe"), Is.EqualTo("exe"));
            Assert.That(Read("data", "x.bin"), Is.EqualTo("bin"));
        }

        [Test]
        public void Extract_PathTraversal_Rejected()
        {
            var zip = BuildRawZip("Game/ok.txt", "Game/../../evil.txt");

            Assert.Throws<UnsafeArchiveException>(() => ArchiveExtractor.ExtractOver(zip, _folder, null));

            Assert.That(Directory.GetFileSystemEntries(_folder), Is.Empty);
            Assert.That(File.Exists(Path.Combine(_dir, "evil.txt")), Is.False);
        }

        [TestCase("/evil.txt")]
        [TestCase("\\evil.txt")]
        [TestCase("C:/evil.txt")]
        [TestCase("C:evil.txt")]
        public void Extract_RootedOrDriveEntry_Rejected_NothingWritten(string entry)
        {
            var zip = BuildRawZip("Game/ok.txt", entry);

            Assert.Throws<UnsafeArchiveException>(() => ArchiveExtractor.ExtractOver(zip, _folder, null));

            Assert.That(Directory.GetFileSystemEntries(_folder), Is.Empty);
        }

        [TestCase("game.tar.xz")]
        [TestCase("game.tar.bz2")]
        public void Extract_TarXzAndBz2_Work(string fixture)
        {
            var archive = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", fixture);

            ArchiveExtractor.ExtractOver(archive, _folder, null);

            Assert.That(Read("Game.exe"), Is.EqualTo("exe"));
        }

        [Test]
        public void Extract_TarPathTraversal_Rejected_NothingWritten()
        {
            var tar = Build("evil.tar.gz", ArchiveType.Tar, CompressionType.GZip, E("Game/ok.txt"), E("Game/../../evil.txt"));

            Assert.Throws<UnsafeArchiveException>(() => ArchiveExtractor.ExtractOver(tar, _folder, null));

            Assert.That(Directory.GetFileSystemEntries(_folder), Is.Empty);
            Assert.That(File.Exists(Path.Combine(_dir, "evil.txt")), Is.False);
        }

        [TestCase("Game/.. /evil.txt")]
        [TestCase("Game/...")]
        [TestCase("Game/... ")]
        public void Extract_WindowsStrippedNames_Rejected_NothingWritten(string entry)
        {
            var zip = BuildRawZip("Game/ok.txt", entry);

            Assert.Throws<UnsafeArchiveException>(() => ArchiveExtractor.ExtractOver(zip, _folder, null));

            Assert.That(Directory.GetFileSystemEntries(_folder), Is.Empty);
        }

        [Test]
        public void Extract_MacOsMetadataFolder_IsIgnored()
        {
            var zip = Build("a.zip", ArchiveType.Zip, CompressionType.Deflate, E("Game-1.0/Game.exe", "exe"), E("__MACOSX/Game-1.0/._Game.exe", "junk"));

            var written = ArchiveExtractor.ExtractOver(zip, _folder, null);

            Assert.That(Read("Game.exe"), Is.EqualTo("exe"));
            Assert.That(Directory.Exists(Path.Combine(_folder, "__MACOSX")), Is.False);
            Assert.That(written, Is.EqualTo(new[] { "Game.exe" }));
        }

        [Test]
        public void ExtractOver_ExistingBackup_NotOverwritten()
        {
            File.WriteAllText(Path.Combine(_folder, "Game.exe"), "updated once");
            var backup = Path.Combine(_dir, "backup");
            Directory.CreateDirectory(backup);
            File.WriteAllText(Path.Combine(backup, "Game.exe"), "original");
            var zip = Build("a.zip", ArchiveType.Zip, CompressionType.Deflate, E("Game.exe", "new"));

            ArchiveExtractor.ExtractOver(zip, _folder, backup);

            Assert.That(File.ReadAllText(Path.Combine(backup, "Game.exe")), Is.EqualTo("original"));
            Assert.That(Read("Game.exe"), Is.EqualTo("new"));
        }

        [Test]
        public void ExtractOver_FailureMidway_RollsBack()
        {
            File.WriteAllText(Path.Combine(_folder, "a.txt"), "old a");
            File.WriteAllText(Path.Combine(_folder, "c.txt"), "old c");
            var backup = Path.Combine(_dir, "backup");
            var zip = Build("a.zip", ArchiveType.Zip, CompressionType.Deflate, E("Game/a.txt", "new a"), E("Game/b.txt", "new b"), E("Game/c.txt", "new c"));

            // an exclusive lock stands in for the running game or a scanner holding a file
            using (new FileStream(Path.Combine(_folder, "c.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Catch<IOException>(() => ArchiveExtractor.ExtractOver(zip, _folder, backup));

            Assert.That(Read("a.txt"), Is.EqualTo("old a"));
            Assert.That(Read("c.txt"), Is.EqualTo("old c"));
            Assert.That(File.Exists(Path.Combine(_folder, "b.txt")), Is.False);
        }

        [TestCase("game-nonsolid.rar")]
        [TestCase("game-solid.rar")]
        public void Extract_Rar_Works(string fixture)
        {
            var archive = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", fixture);

            ArchiveExtractor.ExtractOver(archive, _folder, null);

            Assert.That(Read("Game.exe"), Is.EqualTo("exe"));
            Assert.That(Read("data", "x.bin"), Is.EqualTo("bin"));
        }

        [Test]
        public void ExtractOver_FailsTwice_SameBackupDir_RollsBackBothTimes()
        {
            File.WriteAllText(Path.Combine(_folder, "a.txt"), "old a");
            File.WriteAllText(Path.Combine(_folder, "c.txt"), "old c");
            var backup = Path.Combine(_dir, "backup");
            var zip = Build("a.zip", ArchiveType.Zip, CompressionType.Deflate, E("Game/a.txt", "new a"), E("Game/b.txt", "new b"), E("Game/c.txt", "new c"));

            for (var attempt = 0; attempt < 2; attempt++)
            {
                using (new FileStream(Path.Combine(_folder, "c.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                    Assert.Catch<IOException>(() => ArchiveExtractor.ExtractOver(zip, _folder, backup));

                Assert.That(Read("a.txt"), Is.EqualTo("old a"), "attempt " + attempt);
                Assert.That(Read("c.txt"), Is.EqualTo("old c"), "attempt " + attempt);
                Assert.That(File.Exists(Path.Combine(_folder, "b.txt")), Is.False, "attempt " + attempt);
            }
        }

        [Test]
        public void Extract_EntryInsideBackupFolder_Rejected_NothingWritten()
        {
            var backup = Path.Combine(_folder, ".recompnite-backup", "v1");
            var zip = Build("a.zip", ArchiveType.Zip, CompressionType.Deflate, E("Game/ok.txt"), E("Game/.recompnite-backup/v1/Game.exe"));

            Assert.Throws<UnsafeArchiveException>(() => ArchiveExtractor.ExtractOver(zip, _folder, backup));

            Assert.That(Directory.GetFileSystemEntries(_folder), Is.Empty);
        }
    }
}
