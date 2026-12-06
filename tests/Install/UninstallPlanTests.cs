using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class UninstallPlanTests
    {
        private string _dir;
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            _root = Path.Combine(_dir, "RecompNite");
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown() => FolderRemover.Delete(_dir);

        internal static void Junction(string link, string target)
        {
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                p.WaitForExit();
                Assert.AreEqual(0, p.ExitCode, "mklink /J failed");
            }
        }

        private InstallRecord Record(string appId, string folder, DownloadKind kind = DownloadKind.Archive, bool located = false) =>
            new InstallRecord { AppId = appId, Folder = folder, Kind = kind, Located = located };

        [Test]
        public void For_OwnFolder_Deletes()
        {
            var own = Path.Combine(_root, "opentricky");
            Directory.CreateDirectory(own);
            Assert.AreEqual(UninstallAction.DeleteFolder, UninstallPlan.For(Record("opentricky", own), _root));
            Assert.AreEqual(UninstallAction.DeleteFolder, UninstallPlan.For(Record("opentricky", own + @"\"), _root + @"\"));
        }

        [Test]
        public void For_OwnFolderUnderTheRootItWentInto_DeletesThereOnly()
        {
            var picked = Path.Combine(_dir, "Games");
            var own = Path.Combine(picked, "opentricky");
            Directory.CreateDirectory(own);
            var record = Record("opentricky", own);
            record.Root = picked;
            Assert.AreEqual(UninstallAction.DeleteFolder, UninstallPlan.For(record, _root));
            record.Root = _root;
            Assert.AreEqual(UninstallAction.KeepFolder, UninstallPlan.For(record, picked));
        }

        [Test]
        public void For_LocatedInsideRoot_Keeps()
        {
            var own = Path.Combine(_root, "opentricky");
            Directory.CreateDirectory(own);
            Assert.AreEqual(UninstallAction.KeepFolder, UninstallPlan.For(Record("opentricky", own, located: true), _root));
        }

        [Test]
        public void For_FolderNotRootAppId_Keeps()
        {
            var other = Path.Combine(_root, "sm64");
            Directory.CreateDirectory(other);
            Assert.AreEqual(UninstallAction.KeepFolder, UninstallPlan.For(Record("opentricky", other), _root));
            Assert.AreEqual(UninstallAction.KeepFolder, UninstallPlan.For(Record("opentricky", _root), _root));
            Assert.AreEqual(UninstallAction.KeepFolder, UninstallPlan.For(Record("..", _dir), _root));
            Assert.AreEqual(UninstallAction.KeepFolder, UninstallPlan.For(Record("opentricky", Path.Combine(_dir, "opentricky")), _root));
        }

        [Test]
        public void For_InstallerKind_RunsUninstaller()
        {
            Assert.AreEqual(UninstallAction.RunUninstaller,
                UninstallPlan.For(Record("opentricky", Path.Combine(_root, "opentricky"), DownloadKind.Installer), _root));
        }

        [Test]
        public void For_ReparsePointFolder_Keeps()
        {
            var target = Path.Combine(_dir, "elsewhere");
            Directory.CreateDirectory(target);
            var own = Path.Combine(_root, "opentricky");
            Junction(own, target);
            Assert.AreEqual(UninstallAction.KeepFolder, UninstallPlan.For(Record("opentricky", own), _root));
        }

        [Test]
        public void Remaining_FindsAnotherInstalledProject()
        {
            var records = new Dictionary<string, InstallRecord> { ["b"] = Record("b", @"C:\b"), ["c"] = Record("c", @"C:\c") };
            InstallRecord Get(string id) => records.TryGetValue(id, out var r) ? r : null;

            Assert.AreEqual("b", UninstallPlan.Remaining(new[] { "a", "b", "c" }, "a", Get)?.AppId);
            Assert.AreEqual("c", UninstallPlan.Remaining(new[] { "b", "c" }, "b", Get)?.AppId);
            Assert.IsNull(UninstallPlan.Remaining(new[] { "a", "c" }, "c", Get));
        }
    }
}
