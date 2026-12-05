using System;
using System.IO;
using NUnit.Framework;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using RecompNite.Install;
using RecompNite.Playnite;

namespace RecompNite.Tests.Playnite
{
    [TestFixture]
    public class UninstallControllerTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown() => FolderRemover.Delete(_root);

        // a running port locks its program, so the rest of the folder would go and the uninstall would half fail
        [Test]
        public void Uninstall_WhileTheGameRuns_IsRefused()
        {
            var folder = Path.Combine(_root, "opentricky");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Tricky.exe"), "");
            var dialogs = new FakeDialogs { Answer = System.Windows.MessageBoxResult.Yes };
            var cancelled = false;
            var host = new PortHost
            {
                Dialogs = dialogs,
                Installs = new InstallStore(Path.Combine(_root, "installs.json")),
                InstallRoot = () => _root,
                UninstallCancelled = id => cancelled = true
            };
            host.Saves = new SaveActions(host);
            host.Installs.Put(new InstallRecord { AppId = "opentricky", Folder = folder, Program = "Tricky.exe" });
            host.Installs.SelectProject("g", "opentricky");
            var game = new Game("Tricky") { GameId = "g", IsRunning = true };

            new RecompNiteUninstallController(game, host).Uninstall(new UninstallActionArgs());

            Assert.That(dialogs.Shown, Is.EqualTo(new[] { "Close Tricky before uninstalling it." }));
            Assert.That(cancelled, Is.True);
            Assert.That(File.Exists(Path.Combine(folder, "Tricky.exe")), Is.True);
            Assert.That(host.Installs.Get("opentricky"), Is.Not.Null);
        }
    }
}
