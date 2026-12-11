using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Install;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class ProgramResolverTests
    {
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
        public void TearDown() => Directory.Delete(_dir, true);

        private void Touch(string relative)
        {
            var path = Path.Combine(_folder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "");
        }

        [Test]
        public void CatalogTopFolders_NamesTheFirstFolderOfEveryInstallPath()
        {
            var app = new RlApp
            {
                Boot = new RlBoot { Start = "Root.exe" },
                Launcher = new RlManifest
                {
                    Prepare = new RlPrepare { Program = new List<string> { @"Setup\prep.exe" } },
                    Start = new RlStart { Args = new List<string> { "--data={install}/Data/x", "--fullscreen" } },
                    Saves = new List<string> { "{install}\\Saves\\*.sav" }
                }
            };

            var tops = ProgramResolver.CatalogTopFolders(app);

            Assert.That(tops, Is.EquivalentTo(new[] { "Setup", "Data", "Saves" }));
            Assert.That(tops.Contains("saves"), Is.True);
        }

        [Test]
        public void Resolve_ManifestProgramFirst()
        {
            Touch(@"bin\Game.exe");
            Touch("Boot.exe");
            var app = new RlApp
            {
                Launcher = new RlManifest { Start = new RlStart { Program = new List<string> { "Missing.exe", "bin/Game.exe" } } },
                Boot = new RlBoot { Start = "Boot.exe" }
            };

            Assert.AreEqual(@"bin\Game.exe", ProgramResolver.Resolve(app, _folder));
        }

        [Test]
        public void Resolve_FallsBackToBootStart()
        {
            Touch("Boot.exe");
            Touch("Then.exe");
            var app = new RlApp
            {
                Launcher = new RlManifest { Start = new RlStart { Program = new List<string> { "Missing.exe" } } },
                Boot = new RlBoot { Start = "Boot.exe", Installer = new RlBootInstaller { ThenStart = "Then.exe" } }
            };
            Assert.AreEqual("Boot.exe", ProgramResolver.Resolve(app, _folder));

            app.Boot.Start = null;
            Assert.AreEqual("Then.exe", ProgramResolver.Resolve(app, _folder));
        }

        [Test]
        public void Resolve_None_Null()
        {
            var app = new RlApp { Boot = new RlBoot { Start = "Missing.exe" } };
            Assert.IsNull(ProgramResolver.Resolve(app, _folder));
            Assert.IsNull(ProgramResolver.Resolve(new RlApp(), _folder));
        }

        [Test]
        public void Resolve_CatalogNamesNone_TakesTheExeNamedAfterThePort()
        {
            Touch("ccleste.exe");
            Touch("ccleste-fixedp.exe");
            Touch("ccleste-fixedp-balloonhack.exe");
            Touch(@"tools\other.exe");

            Assert.AreEqual("ccleste.exe", ProgramResolver.Resolve(new RlApp { Id = "ccleste", Repo = "lemon32767/ccleste" }, _folder));
        }

        [Test]
        public void Resolve_CatalogNamesNone_TakesALoneExe_ButNeverGuessesBetweenTwo()
        {
            Touch("OpenTricky.exe");
            Assert.AreEqual("OpenTricky.exe", ProgramResolver.Resolve(new RlApp { Id = "x" }, _folder));

            Touch("Editor.exe");
            Assert.IsNull(ProgramResolver.Resolve(new RlApp { Id = "x" }, _folder));
        }

        [Test]
        public void Resolve_IgnoresProgramOutsideFolder()
        {
            File.WriteAllText(Path.Combine(_dir, "evil.exe"), "");
            var app = new RlApp { Boot = new RlBoot { Start = @"..\evil.exe" } };
            Assert.IsNull(ProgramResolver.Resolve(app, _folder));
        }
    }
}
