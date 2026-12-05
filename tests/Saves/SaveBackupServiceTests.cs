using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using RecompNite.Install;
using RecompNite.Saves;
using RecompNite.Tests.Install;

namespace RecompNite.Tests.Saves
{
    [TestFixture]
    public class SaveBackupServiceTests
    {
        private string _dir;
        private string _game;
        private string _saves;
        private string _backups;
        private DateTime _clock;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            _game = Path.Combine(_dir, "RecompNite", "port");
            _saves = Path.Combine(_game, "recompdata");
            _backups = Path.Combine(_dir, "RecompNite", "_saves");
            Directory.CreateDirectory(_saves);
            _clock = new DateTime(2026, 12, 4, 10, 0, 0);
        }

        [TearDown]
        public void TearDown() => FolderRemover.Delete(_dir);

        private SaveBackupService Service(long? cap = null)
        {
            Func<DateTime> tick = () => _clock = _clock.AddSeconds(1);
            return cap.HasValue ? new SaveBackupService(_backups, tick, cap.Value) : new SaveBackupService(_backups, tick);
        }

        private string Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            return path;
        }

        private IEnumerable<string> BackedUpNames(string appId, SaveBackup backup) =>
            Directory.GetFiles(Path.Combine(_backups, appId, backup.Id, "files"), "*", SearchOption.AllDirectories).Select(Path.GetFileName).OrderBy(n => n);

        [Test]
        public void Backup_SkipsCacheAndLargeFiles()
        {
            Write(Path.Combine(_saves, "saves", "slot1.sav"), "one");
            Write(Path.Combine(_saves, "cache", "shaders.bin"), "cache");
            Write(Path.Combine(_saves, "saves", "cache", "kept.sav"), "not the data cache");
            using (var big = File.Create(Path.Combine(_saves, "saves", "huge.sav"))) big.SetLength(64L * 1024 * 1024 + 1);

            var backup = Service().Backup("port", new[] { _saves });

            CollectionAssert.AreEqual(new[] { "kept.sav", "slot1.sav" }, BackedUpNames("port", backup));
            Assert.AreEqual("one".Length + "not the data cache".Length, backup.Bytes);
        }

        [Test]
        public void Backup_KeepsNewest10()
        {
            Write(Path.Combine(_saves, "a.sav"), "x");
            var service = Service();
            var made = Enumerable.Range(0, 12).Select(_ => service.Backup("port", new[] { _saves }).Id).ToList();

            var listed = service.List("port").Select(b => b.Id).ToList();

            CollectionAssert.AreEqual(Enumerable.Reverse(made).Take(10), listed);
            Assert.AreEqual(new DateTime(2026, 12, 4, 10, 0, 12), service.List("port")[0].Created);
        }

        [Test]
        public void Backup_SameSecondGetsASuffix()
        {
            Write(Path.Combine(_saves, "a.sav"), "x");
            var service = new SaveBackupService(_backups, () => _clock);

            var first = service.Backup("port", new[] { _saves });
            var second = service.Backup("port", new[] { _saves });

            Assert.AreEqual("2026-12-04_100000", first.Id);
            Assert.AreNotEqual(first.Id, second.Id);
            Assert.AreEqual(2, service.List("port").Count);
            Assert.AreEqual(second.Id, service.List("port")[0].Id);
        }

        [Test]
        public void Backup_NothingToCopy_ReturnsNullAndLeavesNoFolder()
        {
            Assert.IsNull(Service().Backup("port", new[] { _saves, Path.Combine(_game, "missing", "*.sav") }));
            Assert.IsFalse(Directory.Exists(Path.Combine(_backups, "port")) && Directory.EnumerateFileSystemEntries(Path.Combine(_backups, "port")).Any());
        }

        [Test]
        public void Backup_PastTheTotalCap_AbortsLeavingNothing()
        {
            Write(Path.Combine(_saves, "a.sav"), new string('a', 600));
            Write(Path.Combine(_saves, "b.sav"), new string('b', 600));
            var service = Service(1000);

            var ex = Assert.Throws<SaveBackupException>(() => service.Backup("port", new[] { _saves }));

            StringAssert.Contains("too large", ex.Message);
            Assert.IsEmpty(service.List("port"));
            Assert.IsFalse(Directory.Exists(Path.Combine(_backups, "port")) && Directory.EnumerateFileSystemEntries(Path.Combine(_backups, "port")).Any());
        }

        [Test]
        public void Backup_DoesNotFollowLinks()
        {
            var outside = Path.Combine(_dir, "outside");
            Write(Path.Combine(outside, "secret.txt"), "secret");
            Write(Path.Combine(_saves, "own.sav"), "mine");
            UninstallPlanTests.Junction(Path.Combine(_saves, "linked"), outside);

            var backup = Service().Backup("port", new[] { _saves, Path.Combine(_saves, "linked") });

            CollectionAssert.AreEqual(new[] { "own.sav" }, BackedUpNames("port", backup));
        }

        [Test]
        public void Backup_WildcardCopiesMatchesOnly()
        {
            Write(Path.Combine(_game, "a.eeprom"), "a");
            Write(Path.Combine(_game, "b.eeprom"), "b");
            Write(Path.Combine(_game, "c.exe"), "c");

            var backup = Service().Backup("port", new[] { Path.Combine(_game, "*.eeprom") });

            CollectionAssert.AreEqual(new[] { "a.eeprom", "b.eeprom" }, BackedUpNames("port", backup));
        }

        [TestCase("_saves")]
        [TestCase("a/b")]
        [TestCase("..")]
        [TestCase("")]
        public void Backup_RefusesAnAppIdThatIsNotAPlainFolderName(string appId)
        {
            Write(Path.Combine(_saves, "a.sav"), "x");
            Assert.Throws<ArgumentException>(() => Service().Backup(appId, new[] { _saves }));
        }

        [Test]
        public void Restore_BacksUpCurrentFirst()
        {
            var file = Write(Path.Combine(_saves, "saves", "slot1.sav"), "old");
            var service = Service();
            var old = service.Backup("port", new[] { _saves });
            File.WriteAllText(file, "new");

            var written = service.Restore("port", old.Id, new[] { _saves });

            Assert.AreEqual(1, written);
            Assert.AreEqual("old", File.ReadAllText(file));
            var listed = service.List("port");
            Assert.AreEqual(2, listed.Count);
            var safety = Directory.GetFiles(Path.Combine(_backups, "port", listed[0].Id, "files"), "slot1.sav", SearchOption.AllDirectories).Single();
            Assert.AreEqual("new", File.ReadAllText(safety));
        }

        [Test]
        public void Restore_PutsBackFilesThatWereDeleted()
        {
            var file = Write(Path.Combine(_saves, "saves", "slot1.sav"), "old");
            var service = Service();
            var old = service.Backup("port", new[] { _saves });
            FolderRemover.Delete(Path.Combine(_saves, "saves"));

            service.Restore("port", old.Id, new[] { _saves });

            Assert.AreEqual("old", File.ReadAllText(file));
        }

        [Test]
        public void Restore_NeverPrunesTheBackupItRestores()
        {
            Write(Path.Combine(_saves, "a.sav"), "x");
            var service = Service();
            var oldest = service.Backup("port", new[] { _saves });
            for (var i = 0; i < 9; i++) service.Backup("port", new[] { _saves });

            service.Restore("port", oldest.Id, new[] { _saves });

            Assert.IsTrue(service.List("port").Any(b => b.Id == oldest.Id));
        }

        [Test]
        public void Restore_TamperedMap_WritesNothingOutsideTheResolvedPaths()
        {
            var inside = Write(Path.Combine(_saves, "a.sav"), "real");
            var service = Service();
            var backup = service.Backup("port", new[] { _saves });
            var folder = Path.Combine(_backups, "port", backup.Id);
            var copied = Directory.GetFiles(Path.Combine(folder, "files"), "a.sav", SearchOption.AllDirectories).Single();
            var rel = copied.Substring(Path.Combine(folder, "files").Length + 1);

            var outsideTarget = Path.Combine(_dir, "outside", "evil.txt");
            var escapeSource = Write(Path.Combine(_dir, "outside", "stolen.txt"), "from outside the backup");
            var traversal = Path.Combine("..", "..", "..", "..", "..", "outside", "stolen.txt");
            var map = new Dictionary<string, string>
            {
                [inside] = rel,
                [outsideTarget] = rel,                                  // original outside the save paths
                [Path.Combine(_saves, "..", "escaped.sav")] = rel,      // original climbs out with ..
                [Path.Combine(_saves, "taken.sav")] = traversal,        // copied path climbs out of the backup
                [Path.Combine(_saves, "abs.sav")] = escapeSource         // copied path is absolute
            };
            File.WriteAllText(Path.Combine(folder, "map.json"), JsonConvert.SerializeObject(map));
            File.WriteAllText(inside, "changed");

            var written = service.Restore("port", backup.Id, new[] { _saves });

            Assert.AreEqual(1, written);
            Assert.AreEqual("real", File.ReadAllText(inside));
            Assert.IsFalse(File.Exists(outsideTarget));
            Assert.IsFalse(File.Exists(Path.Combine(_game, "escaped.sav")));
            Assert.IsFalse(File.Exists(Path.Combine(_saves, "taken.sav")));
            Assert.IsFalse(File.Exists(Path.Combine(_saves, "abs.sav")));
        }

        [Test]
        public void Restore_OverwritesAReadOnlyFile()
        {
            var file = Write(Path.Combine(_saves, "a.sav"), "old");
            var service = Service();
            var backup = service.Backup("port", new[] { _saves });
            File.WriteAllText(file, "new");
            File.SetAttributes(file, FileAttributes.ReadOnly);

            service.Restore("port", backup.Id, new[] { _saves });

            Assert.AreEqual("old", File.ReadAllText(file));
        }

        [Test]
        public void Restore_UnknownBackup_Throws()
        {
            Assert.Throws<SaveBackupException>(() => Service().Restore("port", "2026-01-01_000000", new[] { _saves }));
            Assert.Throws<SaveBackupException>(() => Service().Restore("port", @"..\port", new[] { _saves }));
        }
    }
}
