using System;
using System.IO;
using NUnit.Framework;
using RecompNite.Install;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class UninstallerFinderTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_dir, true);

        [Test]
        public void FindUninstaller_PrefersUnins()
        {
            Assert.IsNull(UninstallerFinder.Find(_dir));

            Directory.CreateDirectory(Path.Combine(_dir, "sub"));
            File.WriteAllText(Path.Combine(_dir, "sub", "unins000.exe"), "");
            Assert.IsNull(UninstallerFinder.Find(_dir), "only the top level is searched");

            File.WriteAllText(Path.Combine(_dir, "Uninstall Game.exe"), "");
            Assert.AreEqual(Path.Combine(_dir, "Uninstall Game.exe"), UninstallerFinder.Find(_dir));

            File.WriteAllText(Path.Combine(_dir, "unins000.exe"), "");
            Assert.AreEqual(Path.Combine(_dir, "unins000.exe"), UninstallerFinder.Find(_dir));
        }
    }
}
