using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Install;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class LauncherLibraryTests
    {
        // the shape RecompLauncher's library.rs writes, trimmed; a player-added folder ("own-x") and a broken entry too
        private const string Json = @"{ ""format"": 3, ""installed"": {
            ""zelda64recomp"": { ""id"": ""zelda64recomp"", ""name"": ""Zelda 64"", ""tag"": ""v1.2.0"", ""path"": ""C:\\Recomp Library\\zelda64recomp"",
                ""exe"": ""Zelda64Recompiled.exe"", ""verified"": true, ""played_secs"": 5400, ""last_played"": 1764979200,
                ""set_up"": ""v1.2.0"", ""setup_inputs"": { ""game"": ""D:\\roms\\mm.z64"" } },
            ""sm64"": { ""id"": ""sm64"", ""name"": ""SM64"", ""tag"": ""v2"", ""path"": ""C:\\Recomp Library\\sm64"", ""set_up"": ""v1"", ""played_secs"": 18446744073709551615 },
            ""own-x"": { ""id"": ""own-x"", ""name"": ""Mine"", ""tag"": """", ""path"": ""C:\\Mine"" },
            ""broken"": [] },
            ""settings"": { ""library_dir"": ""C:\\Recomp Library"" } }";

        [Test]
        public void Read_TakesWhatRecompNiteNeeds()
        {
            var list = LauncherLibrary.Read(Json);
            Assert.That(list.Select(i => i.Id), Is.EqualTo(new[] { "zelda64recomp", "sm64", "own-x" }));
            var zelda = list[0];
            Assert.That((zelda.Tag, zelda.Folder, zelda.Program, zelda.GameFile, zelda.SetUp, zelda.Verified, zelda.PlayedSeconds),
                Is.EqualTo(("v1.2.0", @"C:\Recomp Library\zelda64recomp", "Zelda64Recompiled.exe", @"D:\roms\mm.z64", true, true, 5400L)));
            Assert.That((list[1].SetUp, list[1].Program, list[1].PlayedSeconds), Is.EqualTo((false, (string)null, 0L)));
        }

        // an empty list would drop every install picked up before, so a file that is not a library must say so
        [Test]
        public void Read_NotALibrary_IsNull()
        {
            Assert.IsNull(LauncherLibrary.Read("{cut short"));
            Assert.IsEmpty(LauncherLibrary.Read("{}"));
        }

        private static readonly RlApp Zelda = new RlApp { Id = "zelda64recomp", Name = "Zelda 64: Recompiled" };
        private static readonly LauncherInstall Installed = new LauncherInstall
            { Id = "zelda64recomp", Tag = "v1.2.0", Folder = @"C:\RL\zelda64recomp", Program = "z.exe", Verified = true, SetUp = true, PlayedSeconds = 60 };

        private static LauncherSyncPlan Plan(IReadOnlyList<LauncherInstall> launcher, params InstallRecord[] records) =>
            LauncherLibrary.Plan(launcher, records, id => id == Zelda.Id ? Zelda : null, f => f.StartsWith(@"C:\RL"), (a, f) => null);

        [Test]
        public void Plan_NewInstall_RecordedAsLauncherAndNeverDeleted()
        {
            var plan = Plan(new[] { Installed, new LauncherInstall { Id = "own-x", Folder = @"C:\RL\own" } });

            var record = plan.Put.Single();
            Assert.That((record.Folder, record.Program, record.Tag, record.Checked, record.Located, record.Launcher, record.PrepareDoneForTag),
                Is.EqualTo((@"C:\RL\zelda64recomp", "z.exe", "v1.2.0", true, true, true, "v1.2.0")));
            Assert.That(plan.New.Single().PlayedSeconds, Is.EqualTo(60));
            Assert.IsEmpty(plan.Drop);
        }

        [Test]
        public void Plan_SeenBefore_OnlyChangesCount_AndPlayTimeIsNotAddedAgain()
        {
            var first = Plan(new[] { Installed }).Put.Single();
            Assert.That(Plan(new[] { Installed }, first).IsEmpty);

            var updated = Plan(new[] { new LauncherInstall { Id = Installed.Id, Tag = "v1.3.0", Folder = Installed.Folder, Program = "z.exe" } }, first);
            Assert.That(updated.Put.Single().Tag, Is.EqualTo("v1.3.0"));
            Assert.IsEmpty(updated.New);
        }

        [Test]
        public void Plan_RecompNitesOwnInstall_Wins()
        {
            var own = new InstallRecord { AppId = Zelda.Id, Folder = @"C:\Users\me\RecompNite\zelda64recomp", Program = "z.exe" };
            Assert.That(Plan(new[] { Installed }, own).IsEmpty);
        }

        [Test]
        public void Plan_GoneFromTheLibraryOrDisk_OrProgramOutsideTheFolder_IsDropped()
        {
            var first = Plan(new[] { Installed }).Put.Single();
            Assert.That(Plan(new LauncherInstall[0], first).Drop, Is.EqualTo(new[] { Zelda.Id }));
            Assert.That(Plan(new[] { new LauncherInstall { Id = Zelda.Id, Folder = @"D:\gone", Program = "z.exe" } }, first).Drop, Is.EqualTo(new[] { Zelda.Id }));
            Assert.That(Plan(new[] { new LauncherInstall { Id = Zelda.Id, Folder = Installed.Folder, Program = @"..\..\evil.exe" } }, first).Drop,
                Is.EqualTo(new[] { Zelda.Id }));
        }
    }
}
