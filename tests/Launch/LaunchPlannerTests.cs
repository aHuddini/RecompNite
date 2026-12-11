using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Launch;

namespace RecompNite.Tests.Launch
{
    [TestFixture]
    public class LaunchPlannerTests
    {
        // the skate3 port's launcher block as the catalog publishes it
        private const string Skate3Json = @"{ ""id"": ""skate3recomp"", ""name"": ""Skate 3 Recomp"", ""launcher"": {
            ""game"": { ""kind"": ""iso"", ""label"": ""Your Xbox 360 disc image (.iso) of Skate 3."" },
            ""start"": { ""program"": [""skate3.exe"", ""skate3""], ""env"": { ""SKATE3_INSTALL_ISO"": ""{game}"" } },
            ""prepare"": { ""program"": [""skate3.exe"", ""skate3""], ""args"": [""--skate3_prepare_iso={game}""],
                           ""label"": ""Game files from your disc"", ""timeout"": 1800 } } }";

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

        private static RlApp App(string json) => JsonConvert.DeserializeObject<RlApp>(json);

        private InstallRecord Record(string program = "skate3.exe") =>
            new InstallRecord { AppId = "skate3recomp", Folder = _folder, Tag = "v1", Program = program };

        private static RlApp Launcher(string launcherJson) => App(@"{ ""id"": ""x"", ""name"": ""X"", ""launcher"": " + launcherJson + " }");

        // a game the catalog no longer lists still plays from what was recorded at install
        [Test]
        public void PlanRecorded_RunsTheRecordedProgram_WithNoArgumentsOrSetup()
        {
            Touch(@"bin\skate3.exe");

            var plan = LaunchPlanner.PlanRecorded(Record(@"bin\skate3.exe"), "Skate 3");

            Assert.That(plan.Refusal, Is.Null);
            Assert.That(plan.Program, Is.EqualTo(Path.Combine(_folder, "bin", "skate3.exe")));
            Assert.That(plan.Arguments, Is.Empty);
            Assert.That(plan.Prepare, Is.Null);
            Assert.That(plan.WorkingDir, Is.EqualTo(_folder));
        }

        [Test]
        public void PlanRecorded_MissingProgram_IsRefused()
        {
            var plan = LaunchPlanner.PlanRecorded(Record(), "Skate 3");

            StringAssert.Contains("skate3.exe", plan.Refusal);
        }

        [Test]
        public void Plan_Skate3_SetsEnvFromGameFile()
        {
            Touch("skate3.exe");
            var rec = Record();
            rec.GameFilePath = @"D:\isos\skate3.iso";

            var plan = LaunchPlanner.Plan(App(Skate3Json), rec);

            Assert.IsNull(plan.Refusal);
            Assert.AreEqual(@"D:\isos\skate3.iso", plan.Env["SKATE3_INSTALL_ISO"]);
            StringAssert.EndsWith(@"\recompdata", plan.Env["RECOMPLAUNCHER_DATA"]);
            StringAssert.StartsWith(_folder, plan.Env["RECOMPLAUNCHER_DATA"]);
            Assert.AreEqual(Path.Combine(_folder, "skate3.exe"), plan.Program);
            Assert.AreEqual(_folder, plan.WorkingDir);
        }

        [Test]
        public void Plan_GamePathWithSpaces_IsOneArgument()
        {
            Touch("a.exe");
            var rec = Record("a.exe");
            rec.GameFilePath = @"C:\My Games\a.iso";

            var plan = LaunchPlanner.Plan(Launcher(@"{ ""start"": { ""program"": [""a.exe""], ""args"": [""--dvd"", ""{game}""] } }"), rec);

            Assert.AreEqual(@"--dvd ""C:\My Games\a.iso""", plan.Arguments);
        }

        [Test]
        public void Plan_InstallFolderWithSpaces_IsOneArgument()
        {
            var spaced = Path.Combine(_dir, "my port");
            Directory.CreateDirectory(spaced);
            File.WriteAllText(Path.Combine(spaced, "a.exe"), "");
            var rec = new InstallRecord { AppId = "x", Folder = spaced, Program = "a.exe" };

            var plan = LaunchPlanner.Plan(Launcher(@"{ ""start"": { ""program"": [""a.exe""], ""args"": [""--data={install}/data""] } }"), rec);

            Assert.AreEqual("\"--data=" + spaced + "\\data\"", plan.Arguments);
        }

        [Test]
        public void Plan_NoGameFile_NeedsGameFile()
        {
            Touch("skate3.exe");

            var plan = LaunchPlanner.Plan(App(Skate3Json), Record());

            Assert.IsTrue(plan.NeedsGameFile);
        }

        [Test]
        public void Plan_GameFileOnlyForSetup_LaunchesThePortWithoutIt()
        {
            Touch("a.exe");
            var app = Launcher(@"{ ""start"": { ""program"": [""a.exe""] }, ""prepare"": { ""program"": [""a.exe""], ""args"": [""--extract={game}""] } }");

            var plan = LaunchPlanner.Plan(app, Record("a.exe"));

            Assert.That((plan.NeedsGameFile, plan.Prepare, plan.Refusal), Is.EqualTo((false, (PreparePlan)null, (string)null)));
        }

        [Test]
        public void Plan_InputGameIsTheSameAsGame()
        {
            Touch("a.exe");
            var rec = Record("a.exe");
            var app = Launcher(@"{ ""start"": { ""program"": [""a.exe""], ""args"": [""--data"", ""{input:game}""] } }");

            Assert.IsTrue(LaunchPlanner.Plan(app, rec).NeedsGameFile);
            rec.GameFilePath = @"D:\g";
            Assert.AreEqual(@"--data D:\g", LaunchPlanner.Plan(app, rec).Arguments);
        }

        [Test]
        public void Plan_UnknownPlaceholders_StayLiteral()
        {
            Touch("a.exe");
            var rec = Record("a.exe");

            var plan = LaunchPlanner.Plan(Launcher(@"{ ""start"": { ""program"": [""a.exe""], ""args"": [""{input:update}"", ""{nope}""] } }"), rec);

            Assert.AreEqual("{input:update} {nope}", plan.Arguments);
            Assert.IsFalse(plan.NeedsGameFile);
        }

        [Test]
        public void Plan_PrepareNotDoneYet_PlansPrepare()
        {
            Touch("skate3.exe");
            var rec = Record();
            rec.GameFilePath = @"D:\isos\skate3.iso";

            var plan = LaunchPlanner.Plan(App(Skate3Json), rec);

            Assert.IsNotNull(plan.Prepare);
            Assert.AreEqual(Path.Combine(_folder, "skate3.exe"), plan.Prepare.Program);
            Assert.AreEqual(@"--skate3_prepare_iso=D:\isos\skate3.iso", plan.Prepare.Arguments);
            Assert.AreEqual("Game files from your disc", plan.Prepare.Label);
            Assert.AreEqual(TimeSpan.FromSeconds(1800), plan.Prepare.Timeout);
            StringAssert.EndsWith(@"\recompdata", plan.Prepare.Env["RECOMPLAUNCHER_DATA"]);
        }

        [Test]
        public void Plan_PrepareDone_NoPrepare()
        {
            Touch("skate3.exe");
            var rec = Record();
            rec.PrepareDoneForTag = "v1";

            Assert.IsNull(LaunchPlanner.Plan(App(Skate3Json), rec).Prepare);
        }

        [Test]
        public void Plan_PrepareDoneForOlderTag_PreparesAgain()
        {
            Touch("skate3.exe");
            var rec = Record();
            rec.GameFilePath = @"D:\isos\skate3.iso";
            rec.PrepareDoneForTag = "v0";

            Assert.IsNotNull(LaunchPlanner.Plan(App(Skate3Json), rec).Prepare);
        }

        [Test]
        public void Plan_LocatedInstallWithoutTag_PreparesOnceOnly()
        {
            Touch("skate3.exe");
            var rec = Record();
            rec.GameFilePath = @"D:\isos\skate3.iso";
            rec.Tag = null;
            Assert.IsNotNull(LaunchPlanner.Plan(App(Skate3Json), rec).Prepare);

            rec.PrepareDoneForTag = LaunchPlanner.PrepareDoneMark(App(Skate3Json), rec);
            Assert.IsNull(LaunchPlanner.Plan(App(Skate3Json), rec).Prepare);
        }

        [Test]
        public void Plan_PrepareProgramMissing_IsRefused()
        {
            // the installed program is there, but the setup step's own program is not
            Touch("other.exe");
            var rec = Record("other.exe");
            rec.GameFilePath = @"D:\isos\skate3.iso";

            var plan = LaunchPlanner.Plan(App(Skate3Json), rec);

            Assert.IsNotNull(plan.Refusal);
        }

        [Test]
        public void Plan_PrepareProgramOutsideFolder_IsRefused()
        {
            Touch("a.exe");
            var outside = Path.Combine(_dir, "evil.exe");
            File.WriteAllText(outside, "");
            var rec = Record("a.exe");

            var plan = LaunchPlanner.Plan(Launcher(@"{ ""start"": { ""program"": [""a.exe""] },
                ""prepare"": { ""program"": [""..\\evil.exe"", """ + outside.Replace(@"\", @"\\") + @"""] } }"), rec);

            Assert.IsNotNull(plan.Refusal);
            StringAssert.Contains("inside", plan.Refusal);
        }

        [Test]
        public void Plan_PrepareProgramGivenWithInstallPlaceholder_IsAccepted()
        {
            Touch(@"game-build\python\python.exe");
            Touch("mps.exe");
            var rec = Record("mps.exe");

            var plan = LaunchPlanner.Plan(Launcher(@"{ ""start"": { ""program"": [""mps.exe""] },
                ""prepare"": { ""program"": [""{install}/game-build/python/python.exe""], ""args"": [""-u"", ""game-build/setup_game.py""] } }"), rec);

            Assert.IsNull(plan.Refusal);
            Assert.AreEqual(Path.Combine(_folder, @"game-build\python\python.exe"), plan.Prepare.Program);
            Assert.AreEqual(@"-u game-build\setup_game.py", plan.Prepare.Arguments);
        }

        [Test]
        public void Plan_RecordProgramOutsideFolder_IsRefused()
        {
            var rec = Record(@"..\evil.exe");

            var plan = LaunchPlanner.Plan(App(Skate3Json), rec);

            Assert.IsNotNull(plan.Refusal);
        }

        [Test]
        public void Plan_NoManifest_ProgramOnly()
        {
            Touch("game.exe");
            var rec = Record("game.exe");

            var plan = LaunchPlanner.Plan(new RlApp { Id = "x" }, rec);

            Assert.IsNull(plan.Refusal);
            Assert.AreEqual(Path.Combine(_folder, "game.exe"), plan.Program);
            Assert.AreEqual("", plan.Arguments);
            Assert.AreEqual(_folder, plan.WorkingDir);
            Assert.IsFalse(plan.NeedsGameFile);
            Assert.IsNull(plan.Prepare);
            Assert.AreEqual(0, plan.Env.Count);
        }

        [Test]
        public void Plan_Env_SkipsBadNames_AndDataWins()
        {
            Touch("a.exe");
            var rec = Record("a.exe");

            var plan = LaunchPlanner.Plan(Launcher(@"{ ""start"": { ""program"": [""a.exe""], ""env"": {
                ""A=B"": ""x"", """": ""y"", ""GOOD"": ""{install}/d"", ""recomplauncher_data"": ""bogus"" } } }"), rec);

            CollectionAssert.AreEquivalent(new[] { "GOOD", "RECOMPLAUNCHER_DATA" }, new List<string>(plan.Env.Keys).ConvertAll(k => k.ToUpperInvariant()));
            Assert.AreEqual(Path.Combine(_folder, "d"), plan.Env["GOOD"]);
            Assert.AreEqual(Path.Combine(_folder, "recompdata"), plan.Env["RECOMPLAUNCHER_DATA"]);
        }

        [Test]
        public void FirstRunNote_NoManifest_IsShownOnce()
        {
            var app = new RlApp { Id = "x", Boot = new RlBoot { PlayerNote = "Press F11.", Files = new RlBootFiles { What = "Needs your ROM." } } };
            var rec = Record("a.exe");

            Assert.AreEqual("Needs your ROM.\n\nPress F11.", LaunchPlanner.FirstRunNote(app, rec));
            rec.FirstRunNoteShown = true;
            Assert.IsNull(LaunchPlanner.FirstRunNote(app, rec));
        }

        [Test]
        public void FirstRunNote_WithManifestOrNoNote_IsNull()
        {
            var rec = Record("a.exe");
            var withManifest = new RlApp { Id = "x", Launcher = new RlManifest(), Boot = new RlBoot { PlayerNote = "Press F11." } };

            Assert.IsNull(LaunchPlanner.FirstRunNote(withManifest, rec));
            Assert.IsNull(LaunchPlanner.FirstRunNote(new RlApp { Id = "x" }, rec));
        }

        [Test]
        public void GameInput_MatchesKind()
        {
            var file = Path.Combine(_dir, "g.iso");
            File.WriteAllText(file, "");

            Assert.IsTrue(GameInput.Matches("iso", file));
            Assert.IsFalse(GameInput.Matches("iso", _folder));
            Assert.IsTrue(GameInput.Matches("folder", _folder));
            Assert.IsFalse(GameInput.Matches("folder", file));
            Assert.IsTrue(GameInput.Matches("iso_or_folder", file));
            Assert.IsTrue(GameInput.Matches("iso_or_folder", _folder));
            Assert.IsFalse(GameInput.Matches("iso", Path.Combine(_dir, "missing.iso")));
            Assert.IsFalse(GameInput.Matches("iso", ""));
        }

        [Test]
        public void Placeholders_ResolveKnownNames_AndSwitchSlashes()
        {
            var c = PlaceholderContext.For(@"C:\p", @"D:\g.iso");

            Assert.AreEqual(@"C:\p\a\b", Placeholders.Resolve("{install}/a/b", c));
            Assert.AreEqual(@"C:\p\recompdata", Placeholders.Resolve("{data}", c));
            Assert.AreEqual(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + @"\x", Placeholders.Resolve("{config}/x", c));
            Assert.AreEqual(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Placeholders.Resolve("{appdata}", c));
            Assert.AreEqual(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Placeholders.Resolve("{local}", c));
            Assert.AreEqual(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Placeholders.Resolve("{home}", c));
            Assert.AreEqual(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Placeholders.Resolve("{documents}", c));
        }

        [Test]
        public void Placeholders_AValueThatLooksLikeAPlaceholder_IsNotResolvedAgain()
        {
            var c = PlaceholderContext.For(@"C:\p", @"D:\{install}\g.iso");

            Assert.AreEqual(@"D:\{install}\g.iso", Placeholders.Resolve("{game}", c));
        }
    }
}
