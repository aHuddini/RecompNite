using System;
using System.IO;
using Newtonsoft.Json;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Launch;

namespace RecompNite.Tests.Launch
{
    [TestFixture]
    public class LaunchRulesTests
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

        private static RlApp App(string launcherJson) =>
            JsonConvert.DeserializeObject<RlApp>(@"{ ""id"": ""x"", ""name"": ""X"", ""launcher"": " + launcherJson + " }");

        private InstallRecord Record(string program) => new InstallRecord { AppId = "x", Folder = _folder, Tag = "v1", Program = program };

        // the setup step's version, as 38 real manifests publish it
        private const string Versioned = @"{ ""start"": { ""program"": [""a.exe""] },
            ""prepare"": { ""program"": [""a.exe""], ""version"": ""2"", ""args"": [""--iso={game}""] } }";

        [Test]
        public void Plan_SameSetupVersionAcrossANewTag_DoesNotPrepare()
        {
            Touch("a.exe");
            var app = App(Versioned);
            var rec = Record("a.exe");
            rec.GameFilePath = @"D:\g.iso";
            rec.PrepareDoneForTag = LaunchPlanner.PrepareDoneMark(app, rec);

            rec.Tag = "v2";

            Assert.IsNull(LaunchPlanner.Plan(app, rec).Prepare);
        }

        [Test]
        public void Plan_ChangedSetupVersion_Prepares()
        {
            Touch("a.exe");
            var rec = Record("a.exe");
            rec.GameFilePath = @"D:\g.iso";
            rec.PrepareDoneForTag = LaunchPlanner.PrepareDoneMark(App(Versioned), rec);

            var newer = App(Versioned.Replace("\"version\": \"2\"", "\"version\": \"3\""));

            Assert.IsNotNull(LaunchPlanner.Plan(newer, rec).Prepare);
        }

        [Test]
        public void Plan_NoSetupVersionAndANewTag_Prepares()
        {
            Touch("a.exe");
            var app = App(@"{ ""start"": { ""program"": [""a.exe""] }, ""prepare"": { ""program"": [""a.exe""] } }");
            var rec = Record("a.exe");
            rec.PrepareDoneForTag = LaunchPlanner.PrepareDoneMark(app, rec);
            Assert.IsNull(LaunchPlanner.Plan(app, rec).Prepare);

            rec.Tag = "v2";

            Assert.IsNotNull(LaunchPlanner.Plan(app, rec).Prepare);
        }

        [Test]
        public void SetGameFile_ADifferentFile_ClearsSetupThatReadsIt()
        {
            var app = App(Versioned);
            var rec = Record("a.exe");
            rec.GameFilePath = @"D:\old.iso";
            rec.PrepareDoneForTag = "v1";

            LaunchPlanner.SetGameFile(app, rec, @"D:\new.iso");

            Assert.AreEqual(@"D:\new.iso", rec.GameFilePath);
            Assert.IsNull(rec.PrepareDoneForTag);
        }

        [Test]
        public void SetGameFile_TheSameFile_KeepsSetup()
        {
            var app = App(Versioned);
            var rec = Record("a.exe");
            rec.GameFilePath = @"D:\old.iso";
            rec.PrepareDoneForTag = "v1";

            LaunchPlanner.SetGameFile(app, rec, @"d:\OLD.iso");

            Assert.AreEqual("v1", rec.PrepareDoneForTag);
        }

        [Test]
        public void SetGameFile_SetupThatDoesNotReadIt_KeepsSetup()
        {
            var app = App(@"{ ""start"": { ""program"": [""a.exe""], ""env"": { ""ISO"": ""{game}"" } }, ""prepare"": { ""program"": [""a.exe""] } }");
            var rec = Record("a.exe");
            rec.GameFilePath = @"D:\old.iso";
            rec.PrepareDoneForTag = "v1";

            LaunchPlanner.SetGameFile(app, rec, @"D:\new.iso");

            Assert.AreEqual("v1", rec.PrepareDoneForTag);
        }

        [Test]
        public void Rejection_FolderWithoutTheNamedFile_IsRejectedWithItsName()
        {
            var game = JsonConvert.DeserializeObject<RlGameInput>(@"{ ""kind"": ""folder"", ""check"": { ""file"": ""default.xbe"" } }");

            StringAssert.Contains("default.xbe", GameInput.Rejection(game, _folder));
            Touch("default.xbe");
            Assert.IsNull(GameInput.Rejection(game, _folder));
        }

        [Test]
        public void Rejection_NestedFileOnTheFolder_IsFoundWithoutSearching()
        {
            var game = JsonConvert.DeserializeObject<RlGameInput>(@"{ ""kind"": ""iso_or_folder"", ""check"": { ""file"": ""exefs/main"" } }");
            Touch(@"deeper\exefs\main");
            Assert.IsNotNull(GameInput.Rejection(game, _folder));

            Touch(@"exefs\main");
            Assert.IsNull(GameInput.Rejection(game, _folder));
        }

        [Test]
        public void Rejection_FileKind_NeedsTheNamedFile()
        {
            var game = JsonConvert.DeserializeObject<RlGameInput>(@"{ ""kind"": ""file"", ""check"": { ""file"": ""sys/Boot.bin"" } }");
            Touch("boot.BIN");
            Touch("other.bin");

            Assert.IsNull(GameInput.Rejection(game, Path.Combine(_folder, "boot.BIN")));
            StringAssert.Contains("boot.bin", GameInput.Rejection(game, Path.Combine(_folder, "other.bin")).ToLowerInvariant());
        }

        [Test]
        public void Rejection_DiscImageAndUnknownChecks_AreNotRejected()
        {
            // the file a check names sits inside the image, which is not opened here
            var iso = JsonConvert.DeserializeObject<RlGameInput>(@"{ ""kind"": ""iso_or_folder"", ""check"": { ""file"": ""default.xbe"" } }");
            Touch("game.iso");
            Assert.IsNull(GameInput.Rejection(iso, Path.Combine(_folder, "game.iso")));

            var unknown = JsonConvert.DeserializeObject<RlGameInput>(@"{ ""kind"": ""folder"", ""check"": { ""nup_build_id"": ""395fc326"", ""ids"": [""A""] } }");
            Assert.IsNull(GameInput.Rejection(unknown, _folder));
        }

        [Test]
        public void Rejection_CheckThatLeavesTheFolder_IsNotChecked()
        {
            var game = JsonConvert.DeserializeObject<RlGameInput>(@"{ ""kind"": ""folder"", ""check"": { ""file"": ""../evil.exe"" } }");

            Assert.IsNull(GameInput.Rejection(game, _folder));
        }

        [Test]
        public void GameInput_CatalogCheckShapes_AllParse()
        {
            // the catalog publishes a check as an object, and in one case as an empty list
            Assert.AreEqual("default.xbe", JsonConvert.DeserializeObject<RlGameInput>(@"{ ""check"": { ""file"": ""default.xbe"" } }").CheckFile);
            Assert.IsNull(JsonConvert.DeserializeObject<RlGameInput>(@"{ ""check"": [] }").CheckFile);
            Assert.IsNull(JsonConvert.DeserializeObject<RlGameInput>(@"{ ""kind"": ""iso"" }").CheckFile);
        }

        [Test]
        public void Plan_GamePathWithAmpersandForABatchProgram_IsRefused()
        {
            Touch("run.bat");
            var rec = Record("run.bat");
            rec.GameFilePath = @"C:\Tom & Jerry\a.iso";

            var plan = LaunchPlanner.Plan(App(@"{ ""start"": { ""program"": [""run.bat""], ""args"": [""--dvd"", ""{game}""] } }"), rec);

            StringAssert.Contains("game file path", plan.Refusal);
            StringAssert.Contains("&", plan.Refusal);
        }

        [Test]
        public void Plan_SameGamePathForAnExeProgram_IsAllowed()
        {
            Touch("run.exe");
            var rec = Record("run.exe");
            rec.GameFilePath = @"C:\Tom & Jerry\a.iso";

            var plan = LaunchPlanner.Plan(App(@"{ ""start"": { ""program"": [""run.exe""], ""args"": [""--dvd"", ""{game}""] } }"), rec);

            Assert.IsNull(plan.Refusal);
            Assert.AreEqual(@"--dvd ""C:\Tom & Jerry\a.iso""", plan.Arguments);
        }

        [TestCase("a%b")]
        [TestCase("a|b")]
        [TestCase("a^b")]
        [TestCase("a!b")]
        [TestCase("a\"b")]
        [TestCase("a\r\nb")]
        public void Plan_BatchProgramWithSyntaxInAnArgument_IsRefused(string arg)
        {
            Touch("run.CMD");
            var rec = Record("run.CMD");
            var launcher = @"{ ""start"": { ""program"": [""run.CMD""], ""args"": [" + JsonConvert.ToString(arg) + "] } }";

            var plan = LaunchPlanner.Plan(App(launcher), rec);

            StringAssert.Contains("will not start", plan.Refusal);
        }

        [Test]
        public void Plan_BatchProgramWithPlainArguments_IsAllowed()
        {
            Touch("run.bat");
            var rec = Record("run.bat");
            rec.GameFilePath = @"C:\My Games\a.iso";

            var plan = LaunchPlanner.Plan(App(@"{ ""start"": { ""program"": [""run.bat""], ""args"": [""--fullscreen=false"", ""{game}""] } }"), rec);

            Assert.IsNull(plan.Refusal);
        }

        [Test]
        public void Plan_BatchSetupStepWithSyntaxInTheGamePath_IsRefused()
        {
            Touch("setup.bat");
            Touch("a.exe");
            var rec = Record("a.exe");
            rec.GameFilePath = @"C:\Tom & Jerry\a.iso";

            var plan = LaunchPlanner.Plan(App(@"{ ""start"": { ""program"": [""a.exe""] },
                ""prepare"": { ""program"": [""setup.bat""], ""args"": [""{game}""] } }"), rec);

            StringAssert.Contains("game file path", plan.Refusal);
        }

        [Test]
        public void StartInfo_HidesTheWindowOnlyForSetup()
        {
            Touch("skate.exe");
            var rec = Record("skate.exe");
            rec.GameFilePath = @"D:\g.iso";

            var plan = LaunchPlanner.Plan(App(@"{ ""start"": { ""program"": [""skate.exe""] }, ""prepare"": { ""program"": [""skate.exe""] } }"), rec);

            Assert.IsFalse(plan.ToStartInfo().CreateNoWindow);
            Assert.IsTrue(plan.Prepare.ToStartInfo().CreateNoWindow);
        }

        [TestCase("Nothing. The game data is included in the download.", true)]
        [TestCase("  nothing from the player; the installer brings it", true)]
        [TestCase("Your own copy of Super Mario 64", false)]
        [TestCase(null, false)]
        public void BringsItsOwnGame_FromTheCatalogsNeeds(string needs, bool expected)
        {
            Assert.AreEqual(expected, GameInput.BringsItsOwnGame(new RlApp { Needs = needs }));
        }
    }
}
