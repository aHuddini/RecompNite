using System;
using System.IO;
using NUnit.Framework;
using RecompNite.Install;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class FolderRemoverTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown() => FolderRemover.Delete(_dir);

        [Test]
        public void Delete_RemovesReadOnlyFiles()
        {
            var folder = Path.Combine(_dir, "port");
            var file = Path.Combine(folder, "data", "game.cfg");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, "x");
            File.SetAttributes(file, FileAttributes.ReadOnly);

            FolderRemover.Delete(folder);

            Assert.IsFalse(Directory.Exists(folder));
        }

        [Test]
        public void Delete_LeavesJunctionTargetAlone()
        {
            var outside = Path.Combine(_dir, "outside");
            Directory.CreateDirectory(outside);
            var kept = Path.Combine(outside, "save.dat");
            File.WriteAllText(kept, "x");
            File.SetAttributes(kept, FileAttributes.ReadOnly);
            var folder = Path.Combine(_dir, "port");
            Directory.CreateDirectory(folder);
            UninstallPlanTests.Junction(Path.Combine(folder, "saves"), outside);

            FolderRemover.Delete(folder);

            Assert.IsFalse(Directory.Exists(folder));
            Assert.IsTrue(File.Exists(kept));
            Assert.IsTrue(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly), "attributes behind a junction are not touched");
            File.SetAttributes(kept, FileAttributes.Normal);
        }
    }
}
