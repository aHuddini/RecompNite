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

        // a game taken out of RecompLauncher keeps its time apart from the installs; an install's own wins
        [Test]
        public void ReadPlayed_TakesInstallsAndGamesTakenOut()
        {
            var json = @"{ ""installed"": { ""zelda64recomp"": { ""id"": ""zelda64recomp"", ""played_secs"": 5400, ""last_played"": 1764979200 },
                ""own-x"": { ""id"": ""own-x"" } },
              ""removed_play_history"": { ""sm64"": { ""played_secs"": 600, ""last_played"": 1700000000, ""sessions"": [[1, 600]] },
                ""zelda64recomp"": { ""played_secs"": 60 } } }";
            var played = LauncherLibrary.ReadPlayed(json);
            Assert.That(played.Keys.OrderBy(k => k), Is.EqualTo(new[] { "sm64", "zelda64recomp" }));
            Assert.That((played["zelda64recomp"].Seconds, played["sm64"].Seconds, played["sm64"].LastPlayed), Is.EqualTo((5400L, 600L, 1700000000L)));
            Assert.IsNull(LauncherLibrary.ReadPlayed("{cut short"));
        }

        [Test]
        public void Pull_AddsOnlyWhatIsNotCounted_AcrossTheGamesProjects()
        {
            var played = new Dictionary<string, LauncherPlay>
            {
                ["a"] = new LauncherPlay { AppId = "a", Seconds = 3600, LastPlayed = 10 },
                ["b"] = new LauncherPlay { AppId = "b", Seconds = 100, LastPlayed = 20 },
                ["other"] = new LauncherPlay { AppId = "other", Seconds = 999 }
            };
            var counted = new Dictionary<string, long> { ["a"] = 600 };

            var plan = LauncherLibrary.Pull(played, new[] { "a", "b", "c" }, counted);
            Assert.That(plan.Played.Select(p => (p.AppId, p.Seconds)), Is.EquivalentTo(new[] { ("a", 3000L), ("b", 100L) }));
            Assert.That(plan.Counted, Is.EquivalentTo(new Dictionary<string, long> { ["a"] = 3600, ["b"] = 100 }));

            // once noted, a second pull adds nothing; a lower total is noted and adds nothing
            Assert.That(LauncherLibrary.Pull(played, new[] { "a", "b" }, plan.Counted).Played, Is.Empty);
            var reset = LauncherLibrary.Pull(played, new[] { "a" }, new Dictionary<string, long> { ["a"] = 9000 });
            Assert.That((reset.Played.Count, reset.Counted["a"]), Is.EqualTo((0, 3600L)));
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

        private static readonly Dictionary<string, long> None = new Dictionary<string, long>();

        private static LauncherSyncPlan Plan(IReadOnlyList<LauncherInstall> launcher, params InstallRecord[] records) =>
            Plan(launcher, None, records);

        private static LauncherSyncPlan Plan(IReadOnlyList<LauncherInstall> launcher, IReadOnlyDictionary<string, long> counted, params InstallRecord[] records) =>
            LauncherLibrary.Plan(launcher, records, counted, id => id == Zelda.Id ? Zelda : null, f => f.StartsWith(@"C:\RL"), (a, f) => null);

        private static LauncherInstall PlayedFor(long seconds) => new LauncherInstall
            { Id = Installed.Id, Tag = Installed.Tag, Folder = Installed.Folder, Program = "z.exe", Verified = true, SetUp = true, PlayedSeconds = seconds, LastPlayed = 1700000000 };

        [Test]
        public void Plan_NewInstall_RecordedAsLauncherAndNeverDeleted()
        {
            var plan = Plan(new[] { Installed, new LauncherInstall { Id = "own-x", Folder = @"C:\RL\own" } });

            var record = plan.Put.Single();
            Assert.That((record.Folder, record.Program, record.Tag, record.Checked, record.Located, record.Launcher, record.PrepareDoneForTag),
                Is.EqualTo((@"C:\RL\zelda64recomp", "z.exe", "v1.2.0", true, true, true, "v1.2.0")));
            Assert.That(plan.Played.Single().Seconds, Is.EqualTo(60));
            Assert.That(plan.Counted[Zelda.Id], Is.EqualTo(60));
            Assert.IsEmpty(plan.Drop);
        }

        [Test]
        public void Plan_SeenBefore_OnlyChangesCount()
        {
            var first = Plan(new[] { Installed }).Put.Single();
            var counted = new Dictionary<string, long> { [Zelda.Id] = 60 };
            Assert.That(Plan(new[] { Installed }, counted, first).IsEmpty);

            var updated = Plan(new[] { new LauncherInstall { Id = Installed.Id, Tag = "v1.3.0", Folder = Installed.Folder, Program = "z.exe", PlayedSeconds = 60 } }, counted, first);
            Assert.That(updated.Put.Single().Tag, Is.EqualTo("v1.3.0"));
            Assert.IsEmpty(updated.Played);
        }

        [Test]
        public void Plan_PlayTime_AddsOnlyWhatRecompLauncherRecordedSince()
        {
            var first = Plan(new[] { PlayedFor(60) }).Put.Single();

            var plan = Plan(new[] { PlayedFor(100) }, new Dictionary<string, long> { [Zelda.Id] = 60 }, first);

            Assert.That((plan.Played.Single().Seconds, plan.Played.Single().LastPlayed, plan.Counted[Zelda.Id]), Is.EqualTo((40L, 1700000000L, 100L)));
        }

        [Test]
        public void Plan_PlayTime_NeverCountedTwice()
        {
            var first = Plan(new[] { PlayedFor(60) }).Put.Single();

            // picked up by 0.2.x: its time was added then, with no total noted
            var before030 = Plan(new[] { PlayedFor(60) }, None, first);
            Assert.That((before030.Played.Count, before030.Counted[Zelda.Id]), Is.EqualTo((0, 60L)));

            // dropped (its drive was away) and back: the noted total still stands
            var back = Plan(new[] { PlayedFor(60) }, new Dictionary<string, long> { [Zelda.Id] = 60 });
            Assert.IsEmpty(back.Played);

            // RecompLauncher reset its total: nothing added, later play counts from the new total
            var reset = Plan(new[] { PlayedFor(10) }, new Dictionary<string, long> { [Zelda.Id] = 60 }, first);
            Assert.That((reset.Played.Count, reset.Counted[Zelda.Id]), Is.EqualTo((0, 10L)));
        }

        // a player's log has to say why a game is not picked up (#9), without the folders it is in
        [Test]
        public void Report_SaysWhyEachInstallWasSkipped()
        {
            LauncherInstall Zelda2(string folder, string program) => new LauncherInstall { Id = Zelda.Id, Folder = folder, Program = program };
            string Report(LauncherInstall install, params InstallRecord[] records) => LauncherLibrary.Report(new[] { install }, Plan(new[] { install }, records));

            Assert.AreEqual("RecompLauncher lists 1 installed. Picked up: zelda64recomp. Skipped: none.", Report(Installed));
            StringAssert.EndsWith("Picked up: none. Skipped: own-x (RecompNite does not list it).", Report(new LauncherInstall { Id = "own-x", Folder = @"C:\RL\own" }));
            StringAssert.EndsWith("Skipped: zelda64recomp (its folder is missing).", Report(Zelda2(@"D:\gone", "z.exe")));
            StringAssert.EndsWith("Skipped: zelda64recomp (its folder is missing).", Report(Zelda2(null, "z.exe")));
            StringAssert.EndsWith("Skipped: zelda64recomp (its program was not found).", Report(Zelda2(@"C:\RL\z", null)));
            StringAssert.EndsWith("Skipped: zelda64recomp (installed with RecompNite).", Report(Installed, new InstallRecord { AppId = Zelda.Id, Folder = @"C:\mine", Program = "z.exe" }));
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
