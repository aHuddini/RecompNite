using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class InstallStoreTests
    {
        private string _dir;
        private string _file;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _file = Path.Combine(_dir, "installs.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test]
        public void Keep_SurvivesAReload()
        {
            new InstallStore(_file).Keep("super-mario-64");

            Assert.That(new InstallStore(_file).Kept(), Is.EquivalentTo(new[] { "super-mario-64" }));
        }

        [Test]
        public void PutThenReload_RoundTrips()
        {
            new InstallStore(_file).Put(new InstallRecord
            {
                AppId = "sm64", Folder = @"C:\Ports\sm64", Tag = "v1.2", Program = "sm64.exe",
                Kind = DownloadKind.Archive, GameFilePath = @"C:\Roms\sm64.z64",
                PrepareDoneForTag = "v1.2", FirstRunNoteShown = true
            });

            var reloaded = new InstallStore(_file);
            var r = reloaded.Get("sm64");
            Assert.That(reloaded.All().Count, Is.EqualTo(1));
            Assert.That(r.Folder, Is.EqualTo(@"C:\Ports\sm64"));
            Assert.That(r.Tag, Is.EqualTo("v1.2"));
            Assert.That(r.Program, Is.EqualTo("sm64.exe"));
            Assert.That(r.Kind, Is.EqualTo(DownloadKind.Archive));
            Assert.That(r.GameFilePath, Is.EqualTo(@"C:\Roms\sm64.z64"));
            Assert.That(r.PrepareDoneForTag, Is.EqualTo("v1.2"));
            Assert.That(r.FirstRunNoteShown, Is.True);
            Assert.That(File.ReadAllText(_file), Does.Contain("\"Archive\""));

            reloaded.Remove("sm64");
            Assert.That(new InstallStore(_file).Get("sm64"), Is.Null);
        }

        // a project the catalog renamed (replaced: old -> new) keeps its install
        [Test]
        public void FollowRenames_MovesRecordAndSelection_Once()
        {
            var store = new InstallStore(_file);
            store.Put(new InstallRecord { AppId = "old", Folder = @"C:\Ports\old", Program = "game.exe" });
            store.SelectProject("game-1", "old");
            var replaced = new Dictionary<string, string> { ["old"] = "mid", ["mid"] = "new" };

            var moved = store.FollowRenames(replaced);

            Assert.That(moved, Is.EqualTo(new[] { new KeyValuePair<string, string>("old", "new") }));
            var reloaded = new InstallStore(_file);
            Assert.That(reloaded.Get("old"), Is.Null);
            Assert.That(reloaded.Get("new").Folder, Is.EqualTo(@"C:\Ports\old"));
            Assert.That(reloaded.SelectedProject("game-1"), Is.EqualTo("new"));
            Assert.That(reloaded.FollowRenames(replaced), Is.Empty);
        }

        [Test]
        public void FollowRenames_NewIdAlreadyInstalled_LeavesBoth()
        {
            var store = new InstallStore(_file);
            store.Put(new InstallRecord { AppId = "old", Folder = @"C:\Ports\old" });
            store.Put(new InstallRecord { AppId = "new", Folder = @"C:\Ports
ew" });

            Assert.That(store.FollowRenames(new Dictionary<string, string> { ["old"] = "new" }), Is.Empty);
            Assert.That(store.Get("old").Folder, Is.EqualTo(@"C:\Ports\old"));
            Assert.That(store.Get("new").Folder, Is.EqualTo(@"C:\Ports
ew"));
        }

        [Test]
        public void SelectProject_Persists()
        {
            var store = new InstallStore(_file);
            Assert.That(store.SelectedProject("game-1"), Is.Null);
            store.SelectProject("game-1", "oot");

            Assert.That(new InstallStore(_file).SelectedProject("game-1"), Is.EqualTo("oot"));
        }

        [Test]
        public void CorruptFile_StartsEmpty_KeepsBadCopy()
        {
            File.WriteAllText(_file, "{ not json");

            var store = new InstallStore(_file);

            Assert.That(store.All(), Is.Empty);
            Assert.That(File.ReadAllText(_file + ".bad"), Is.EqualTo("{ not json"));
            store.Put(new InstallRecord { AppId = "a" });
            Assert.That(new InstallStore(_file).All().Select(r => r.AppId), Is.EqualTo(new[] { "a" }));
        }
    }
}
