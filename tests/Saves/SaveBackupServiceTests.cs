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

        [Test]
        public void MoveBackups_RenamedProject_TakesItsBackupsAlong_UnlessTheNewIdHasSome()
        {
            Directory.CreateDirectory(Path.Combine(_backups, "old", "2026-12-04_100000"));
            Directory.CreateDirectory(Path.Combine(_backups, "taken", "2026-12-04_100000"));
            Directory.CreateDirectory(Path.Combine(_backups, "other", "2026-12-04_100000"));

            Assert.That(SaveBackupService.MoveBackups(_backups, "old", "new"), Is.True);
            Assert.That(Directory.Exists(Path.Combine(_backups, "new", "2026-12-04_100000")), Is.True);
            Assert.That(Directory.Exists(Path.Combine(_backups, "old")), Is.False);

            Assert.That(SaveBackupService.MoveBackups(_backups, "other", "taken"), Is.False);
            Assert.That(Directory.Exists(Path.Combine(_backups, "other", "2026-12-04_100000")), Is.True);
        }

        private SaveBackupService Service(long? cap = null, string[] bases = null)
        {
            Func<DateTime> tick = () => _clock = _clock.AddSeconds(1);
            return cap.HasValue ? new SaveBackupService(_backups, tick, cap.Value, bases) : new SaveBackupService(_backups, tick, bases);
        }

        // rewrites the map of a backup so that its one file claims to come from the given original path
        private void ClaimOriginal(string appId, SaveBackup backup, string original)
        {
            var folder = Path.Combine(_backups, appId, backup.Id);
            var copied = Directory.GetFiles(Path.Combine(folder, "files"), "*", SearchOption.AllDirectories).Single();
            var rel = copied.Substring(Path.Combine(folder, "files").Length + 1);
            File.WriteAllText(Path.Combine(folder, "map.json"), JsonConvert.SerializeObject(new Dictionary<string, string> { [original] = rel }));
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
        public void Backup_WildcardMatchesWhatRestoreWouldAccept()
        {
            Write(Path.Combine(_game, "x.sav"), "a");
            Write(Path.Combine(_game, "x.save"), "b");
            Write(Path.Combine(_game, "noext"), "c");

            var backup = Service().Backup("port", new[] { Path.Combine(_game, "*.sav") });

            CollectionAssert.AreEqual(new[] { "x.sav" }, BackedUpNames("port", backup));
        }

        [Test]
        public void Backup_NeverReadsThroughALinkAbovePath()
        {
            var outside = Path.Combine(_dir, "outside");
            Write(Path.Combine(outside, "saves", "secret.sav"), "secret");
            UninstallPlanTests.Junction(Path.Combine(_game, "link"), outside);

            Assert.IsNull(Service(bases: new[] { _game }).Backup("port", new[] { Path.Combine(_game, "link", "saves") }));
        }

        [Test]
        public void Restore_NeverWritesThroughALinkAboveTheSavePath()
        {
            var outside = Path.Combine(_dir, "outside");
            Directory.CreateDirectory(Path.Combine(outside, "saves"));
            var service = Service(bases: new[] { _game });
            var backup = service.Backup("port", new[] { Write(Path.Combine(_saves, "a.sav"), "real") }.Select(Path.GetDirectoryName).ToArray());
            UninstallPlanTests.Junction(Path.Combine(_game, "link"), outside);
            var through = Path.Combine(_game, "link", "saves");
            ClaimOriginal("port", backup, Path.Combine(through, "a.sav"));

            var written = service.Restore("port", backup.Id, new[] { through });

            Assert.AreEqual(0, written);
            Assert.IsFalse(File.Exists(Path.Combine(outside, "saves", "a.sav")));
        }

        [Test]
        public void Restore_NeverWritesIntoAFolderSwappedForALink()
        {
            var saves2 = Path.Combine(_game, "saves2");
            Write(Path.Combine(saves2, "a.sav"), "real");
            var service = Service(bases: new[] { _game });
            var backup = service.Backup("port", new[] { saves2 });
            FolderRemover.Delete(saves2);
            var victim = Path.Combine(_dir, "victim");
            Directory.CreateDirectory(victim);
            UninstallPlanTests.Junction(saves2, victim);

            var written = service.Restore("port", backup.Id, new[] { saves2 });

            Assert.AreEqual(0, written);
            Assert.IsEmpty(Directory.GetFiles(victim));
        }

        [Test]
        public void Restore_WorksWhenTheBaseItselfIsBehindALink()
        {
            var real = Path.Combine(_dir, "realgame");
            Write(Path.Combine(real, "saves", "a.sav"), "old");
            var linked = Path.Combine(_dir, "linkedgame");
            UninstallPlanTests.Junction(linked, real);
            var spec = Path.Combine(linked, "saves");
            var service = Service(bases: new[] { linked });
            var backup = service.Backup("port", new[] { spec });
            File.WriteAllText(Path.Combine(spec, "a.sav"), "new");

            Assert.AreEqual(1, service.Restore("port", backup.Id, new[] { spec }));
            Assert.AreEqual("old", File.ReadAllText(Path.Combine(spec, "a.sav")));
        }

        [Test]
        public void Backup_AnOldBackupThatCannotBeRemoved_IsLoggedNotFailed()
        {
            Write(Path.Combine(_saves, "a.sav"), "x");
            var warned = new List<string>();
            var service = Service();
            service.Warn = (text, ex) => warned.Add(text);
            var oldest = service.Backup("port", new[] { _saves });
            for (var i = 0; i < 9; i++) service.Backup("port", new[] { _saves });
            var held = Directory.GetFiles(Path.Combine(_backups, "port", oldest.Id), "a.sav", SearchOption.AllDirectories).Single();

            using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var made = service.Backup("port", new[] { _saves });
                Assert.IsNotNull(made);
                Assert.AreEqual(1, warned.Count);
                Assert.IsTrue(service.List("port").Any(b => b.Id == made.Id));
            }
        }

        [Test]
        public void Backup_ManyAtOnceOnOneProject_LoseAndDuplicateNothing()
        {
            Write(Path.Combine(_saves, "a.sav"), "x");
            var service = new SaveBackupService(_backups, () => _clock);

            var ids = Enumerable.Range(0, 8).Select(_ => System.Threading.Tasks.Task.Run(() => service.Backup("port", new[] { _saves }).Id)).ToArray()
                .Select(t => t.Result).ToList();

            CollectionAssert.AllItemsAreUnique(ids);
            CollectionAssert.AreEquivalent(ids, service.List("port").Select(b => b.Id));
            Assert.IsEmpty(Directory.GetDirectories(Path.Combine(_backups, "port"), ".tmp-*"));
        }

        [Test]
        public void Restore_UnknownBackup_Throws()
        {
            Assert.Throws<SaveBackupException>(() => Service().Restore("port", "2026-01-01_000000", new[] { _saves }));
            Assert.Throws<SaveBackupException>(() => Service().Restore("port", @"..\port", new[] { _saves }));
        }
    }
}
