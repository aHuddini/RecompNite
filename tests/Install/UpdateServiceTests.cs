using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Library;
using RecompNite.Net;
using SharpCompress.Common;
using SharpCompress.Writers;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class UpdateServiceTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 4, 10, 11, 12);
        private string _dir;
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            _folder = Path.Combine(_dir, "port");
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown() => FolderRemover.Delete(_dir);

        private static InstallRecord Rec(string tag) => new InstallRecord { AppId = "a", Tag = tag };
        private static GhRelease Rel(string tag) => new GhRelease { TagName = tag };

        [Test]
        public void IsUpdate_IgnoresLeadingV()
        {
            Assert.IsFalse(UpdateService.IsUpdate(Rec("v1.2.2"), Rel("1.2.2")));
            Assert.IsFalse(UpdateService.IsUpdate(Rec("1.2.2"), Rel("V1.2.2")));
        }

        [Test]
        public void IsUpdate_NewTag_True() => Assert.IsTrue(UpdateService.IsUpdate(Rec("v1.2.2"), Rel("v1.3.0")));

        [Test]
        public void IsUpdate_NoLatest_False() => Assert.IsFalse(UpdateService.IsUpdate(Rec("v1"), null));

        [Test]
        public void IsUpdate_LocatedInstallWithNoTag_True()
        {
            Assert.IsTrue(UpdateService.IsUpdate(Rec(null), Rel("v1.0")));
            Assert.IsFalse(UpdateService.IsUpdate(Rec(null), null));
        }

        [Test]
        public void NotificationText_ShowsBothTags_ExceptForLocatedInstalls()
        {
            Assert.AreEqual("Update available: Game v1 → v2", UpdateService.NotificationText("Game", Rec("v1"), Rel("v2")));
            Assert.AreEqual("Update available: Game → v2", UpdateService.NotificationText("Game", Rec(null), Rel("v2")));
        }

        [TestCase("v1.2", "v1.2")]
        [TestCase("v1/2", "v1_2")]
        [TestCase("a:b", "a_b")]
        [TestCase("a\\..\\b", "a_.._b")]
        [TestCase("1.0. ", "1.0")]
        [TestCase("con", "_con")]
        [TestCase("..", "unknown-20261204-101112")]
        [TestCase("  ", "unknown-20261204-101112")]
        [TestCase(null, "unknown-20261204-101112")]
        public void BackupFolderName_IsOneSafeSegment(string tag, string expected) =>
            Assert.AreEqual(expected, UpdateService.BackupFolderName(tag, Now));

        [Test]
        public void BackupDir_StaysInsideTheBackupFolder()
        {
            foreach (var tag in new[] { "v1", "v1/2", "../../x", "..", "a:b", "con", null })
            {
                var dir = UpdateService.BackupDir(_folder, tag, Now);
                var inside = InstallPaths.RelativeInside(Path.Combine(_folder, ".recompnite-backup"), dir);
                Assert.IsNotNull(inside, tag);
                Assert.IsFalse(inside.Contains(Path.DirectorySeparatorChar.ToString()), tag + " -> " + inside);
            }
        }

        private string Backups => Path.Combine(_folder, ".recompnite-backup");

        private void Backup(string name, int age)
        {
            var dir = Path.Combine(Backups, name);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "x.bin"), name);
            var when = Now.AddDays(-age);
            Directory.SetCreationTime(dir, when);
            Directory.SetLastWriteTime(dir, when);
        }

        [Test]
        public void PruneBackups_KeepsTwo()
        {
            Backup("v1", 3); Backup("v2", 2); Backup("v3", 1);
            File.WriteAllText(Path.Combine(_folder, "save.dat"), "s");

            UpdateService.PruneBackups(_folder, 2);

            CollectionAssert.AreEquivalent(new[] { "v2", "v3" }, Directory.GetDirectories(Backups).Select(Path.GetFileName));
            Assert.IsTrue(File.Exists(Path.Combine(_folder, "save.dat")));
        }

        [Test]
        public void PruneBackups_NoBackupFolder_DoesNothing()
        {
            UpdateService.PruneBackups(_folder, 2);
            Assert.IsTrue(Directory.Exists(_folder));
        }

        [Test]
        public void PruneBackups_JunctionChild_IsRemovedAsALink()
        {
            var outside = Path.Combine(_dir, "outside");
            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(outside, "keep.txt"), "k");
            // a link's own times cannot be set (that reaches the target), so the real folders are made newer than it: the
            // link takes the wall clock's time, so they are dated years past both it and the fixed Now
            var link = Path.Combine(Backups, "v1");
            Directory.CreateDirectory(Backups);
            UninstallPlanTests.Junction(link, outside);
            Backup("v2", -3651); Backup("v3", -3650);

            UpdateService.PruneBackups(_folder, 2);

            Assert.IsFalse(Directory.Exists(link));
            Assert.IsTrue(File.Exists(Path.Combine(outside, "keep.txt")));
        }

        [Test]
        public void PruneBackups_BackupFolderIsAJunction_LeavesItsTargetAlone()
        {
            var outside = Path.Combine(_dir, "outside");
            Directory.CreateDirectory(Path.Combine(outside, "a"));
            Directory.CreateDirectory(Path.Combine(outside, "b"));
            Directory.CreateDirectory(Path.Combine(outside, "c"));
            UninstallPlanTests.Junction(Backups, outside);

            UpdateService.PruneBackups(_folder, 1);

            Assert.AreEqual(3, Directory.GetDirectories(outside).Length);
        }

        [Test]
        public void PruneBackups_EmptyFolders_DoNotCountTowardKeep()
        {
            // a rolled-back update leaves its backup folder empty
            Backup("v1", 3);
            Directory.CreateDirectory(Path.Combine(Backups, "v2", "sub"));
            Directory.CreateDirectory(Path.Combine(Backups, "unknown-1"));
            Directory.SetCreationTime(Path.Combine(Backups, "v2"), Now);
            Directory.SetCreationTime(Path.Combine(Backups, "unknown-1"), Now);

            UpdateService.PruneBackups(_folder, 2);

            Assert.IsTrue(File.Exists(Path.Combine(Backups, "v1", "x.bin")));
            Assert.IsFalse(Directory.Exists(Path.Combine(Backups, "v2")));
            Assert.IsFalse(Directory.Exists(Path.Combine(Backups, "unknown-1")));
        }

        [Test]
        public void BackupRefusal_NullForPlainFolders_SentenceForLinks()
        {
            Assert.IsNull(UpdateService.BackupRefusal(_folder, UpdateService.BackupDir(_folder, "v1", Now)));
            Backup("v0", 1);
            Assert.IsNull(UpdateService.BackupRefusal(_folder, Path.Combine(Backups, "v0")));

            var outside = Path.Combine(_dir, "outside");
            Directory.CreateDirectory(outside);
            UninstallPlanTests.Junction(Path.Combine(Backups, "v1"), outside);
            StringAssert.Contains("link", UpdateService.BackupRefusal(_folder, Path.Combine(Backups, "v1")));
            FolderRemover.Delete(Backups);

            UninstallPlanTests.Junction(Backups, outside);
            StringAssert.Contains("link", UpdateService.BackupRefusal(_folder, UpdateService.BackupDir(_folder, "v2", Now)));
        }

        [Test]
        public void ApplyFiles_BackupFolderIsAJunction_WritesNothing()
        {
            var outside = Path.Combine(_dir, "outside");
            Directory.CreateDirectory(outside);
            UninstallPlanTests.Junction(Backups, outside);
            File.WriteAllText(Path.Combine(_folder, "Game.exe"), "old");
            var download = Path.Combine(_dir, "Game.exe");
            File.WriteAllText(download, "new");

            Assert.Throws<InvalidOperationException>(() =>
                UpdateService.ApplyFiles(Installer(), DownloadKind.SingleProgram, download, _folder, "Game.exe", UpdateService.BackupDir(_folder, "v1", Now)));

            Assert.AreEqual("old", File.ReadAllText(Path.Combine(_folder, "Game.exe")));
            Assert.IsEmpty(Directory.GetFileSystemEntries(outside));
        }

        private static PortInstaller Installer() => new PortInstaller(null, new HttpClientHandler(), Path.GetTempPath(), "test");

        [Test]
        public void ApplyFiles_Archive_BacksUpOverwrittenFiles_AndKeepsTheRest()
        {
            File.WriteAllText(Path.Combine(_folder, "Game.exe"), "old");
            File.WriteAllText(Path.Combine(_folder, "save.dat"), "mine");
            var zip = Path.Combine(_dir, "new.zip");
            using (var fs = File.Create(zip))
            using (var w = WriterFactory.Open(fs, ArchiveType.Zip, new WriterOptions(CompressionType.Deflate)))
                w.Write("Game.exe", new MemoryStream(Encoding.UTF8.GetBytes("new")), null);
            var backup = UpdateService.BackupDir(_folder, "v1", Now);

            UpdateService.ApplyFiles(Installer(), DownloadKind.Archive, zip, _folder, "Game.exe", backup);

            Assert.AreEqual("new", File.ReadAllText(Path.Combine(_folder, "Game.exe")));
            Assert.AreEqual("old", File.ReadAllText(Path.Combine(backup, "Game.exe")));
            Assert.AreEqual("mine", File.ReadAllText(Path.Combine(_folder, "save.dat")));
        }

        [Test]
        public void ApplyFiles_SingleProgram_BacksUpTheOldProgram()
        {
            File.WriteAllText(Path.Combine(_folder, "Game.exe"), "old");
            var download = Path.Combine(_dir, "Game.exe");
            File.WriteAllText(download, "new");
            var backup = UpdateService.BackupDir(_folder, "v1", Now);

            UpdateService.ApplyFiles(Installer(), DownloadKind.SingleProgram, download, _folder, "Game.exe", backup);

            Assert.AreEqual("new", File.ReadAllText(Path.Combine(_folder, "Game.exe")));
            Assert.AreEqual("old", File.ReadAllText(Path.Combine(backup, "Game.exe")));
        }

        private static RlApp App(string id, string repo) => new RlApp { Id = id, Repo = repo };

        [Test]
        public async Task CheckAsync_AsksOncePerRepo_SkipsNoRepo_SurvivesFailures()
        {
            var asked = new List<string>();
            var warned = 0;
            Task<GhRelease> Latest(RlApp app)
            {
                asked.Add(app.Repo);
                if (app.Repo == "o/broken") throw new FetchFailedException("offline");
                return Task.FromResult(Rel("v2"));
            }
            var installed = new[]
            {
                (Rec("v1"), App("a", "o/port")),
                (new InstallRecord { AppId = "b", Tag = "v2" }, App("b", "O/Port ")),
                (new InstallRecord { AppId = "c", Tag = "v1" }, App("c", null)),
                (new InstallRecord { AppId = "d", Tag = "v1" }, App("d", "o/broken")),
                (new InstallRecord { AppId = "e", Tag = null }, App("e", "o/port"))
            };

            var pending = await UpdateService.CheckAsync(installed, Latest, (t, ex) => warned++);

            CollectionAssert.AreEquivalent(new[] { "o/port", "o/broken" }, asked.Select(r => r.Trim().ToLowerInvariant()).Distinct());
            Assert.AreEqual(2, asked.Count);
            CollectionAssert.AreEquivalent(new[] { "a", "e" }, pending.Select(p => p.Record.AppId));
            Assert.AreEqual(1, warned);
        }
    }

    [TestFixture]
    public class ReleaseRowTests
    {
        [Test]
        public void Build_NewestFirst_DraftsLeftOut_PlainText()
        {
            var rows = ReleaseRow.Build(new[]
            {
                new GhRelease { TagName = "v1", Name = "First", Body = "old", PublishedAt = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc) },
                new GhRelease { TagName = "v3", Name = "v3", Body = "  **bold** <b>x</b>  ", PublishedAt = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Utc), Prerelease = true },
                new GhRelease { TagName = "v2", Name = "Second", Body = null, PublishedAt = new DateTime(2026, 2, 3, 0, 0, 0, DateTimeKind.Utc), Draft = true },
                new GhRelease { TagName = "v0", Name = null, Body = "", PublishedAt = null }
            });

            CollectionAssert.AreEqual(new[] { "v3", "v1", "v0" }, rows.Select(r => r.Tag));
            Assert.AreEqual("2026-03-04", rows[0].Date);
            Assert.AreEqual("**bold** <b>x</b>", rows[0].Body);
            Assert.IsNull(rows[0].Title, "a name that repeats the tag adds nothing");
            Assert.AreEqual("v3 · 2026-03-04 · Pre-release", rows[0].Heading);
            Assert.AreEqual("First", rows[1].Title);
            Assert.AreEqual("", rows[2].Date);
            Assert.AreEqual("", rows[2].Body);
            Assert.IsNull(rows[1].Excerpt, "only when asked for");

            var excerpted = ReleaseRow.Build(new[] { new GhRelease { TagName = "v1", Body = "## Notes\n**Faster**" }, new GhRelease { TagName = "v0", Body = "x" } }, 1);
            Assert.AreEqual("Faster", excerpted[0].Excerpt);
            Assert.IsNull(excerpted[1].Excerpt);
        }
    }
}
