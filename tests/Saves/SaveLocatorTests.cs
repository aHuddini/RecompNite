using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Launch;
using RecompNite.Saves;

namespace RecompNite.Tests.Saves
{
    [TestFixture]
    public class SaveLocatorTests
    {
        private const string Root = @"D:\Ports\RecompNite";

        // nothing here touches the disk, so the paths need not exist
        private static readonly PlaceholderContext Ctx = new PlaceholderContext
        {
            Install = @"D:\Ports\RecompNite\port",
            Data = @"D:\Ports\RecompNite\port\recompdata",
            Game = "",
            Documents = @"C:\Users\u\Documents",
            Local = @"C:\Users\u\AppData\Local",
            Config = @"C:\Users\u\AppData\Roaming",
            AppData = @"C:\Users\u\AppData\Roaming",
            Home = @"C:\Users\u"
        };

        private static RlApp App(params string[] saves) =>
            JsonConvert.DeserializeObject<RlApp>(JsonConvert.SerializeObject(new { id = "port", launcher = new { saves } }));

        [Test]
        public void Patterns_CuratedWinsOverManifest()
        {
            var app = App("{install}/manifest");
            Assert.AreEqual(new[] { "{install}/curated" }, SaveLocator.Patterns(app, new CuratedEntry { Saves = new List<string> { "{install}/curated" } }));
            Assert.AreEqual(new[] { "{install}/manifest" }, SaveLocator.Patterns(app, new CuratedEntry { Saves = new List<string>() }));
            Assert.AreEqual(new[] { "{install}/manifest" }, SaveLocator.Patterns(app, null));
            Assert.IsEmpty(SaveLocator.Patterns(null, null));
            Assert.IsEmpty(SaveLocator.Patterns(new RlApp(), null));
        }

        [Test]
        public void Resolve_StarInLastSegmentOnly()
        {
            var resolved = SaveLocator.Resolve(new[]
            {
                "{install}/saves/*.sav", "{install}/*/slot.sav", "{install}/sa*ves/slot.sav", "{install}/plain", "{data}/profiles/*.dat"
            }, Ctx, Root);

            Assert.AreEqual(new[] { @"D:\Ports\RecompNite\port\saves\*.sav", @"D:\Ports\RecompNite\port\plain", @"D:\Ports\RecompNite\port\recompdata\profiles\*.dat" }, resolved);
        }

        [TestCase("{install}")]
        [TestCase("{install}/")]
        [TestCase("{home}")]
        [TestCase("{documents}")]
        [TestCase("{appdata}")]
        [TestCase("{config}")]
        [TestCase("{local}")]
        [TestCase("C:/")]
        [TestCase("C:/Windows/System32/config")]
        [TestCase("D:/Saves")]
        [TestCase("{install}/../../Other/saves")]
        [TestCase("{install}/saves/..")]
        [TestCase("{home}/*")]
        [TestCase("{install}/{nothing}/x")]
        [TestCase("{game}/saves")]
        [TestCase("{input:game}/*.SAV")]
        // a last segment of only "*" and dots would take a whole folder
        [TestCase("{install}/saves/*.*")]
        [TestCase("{install}/saves/*.")]
        [TestCase("{home}/*.*")]
        [TestCase("{appdata}/*.*")]
        // the install root, the backups, another project, and folders that hold a base
        [TestCase("{install}/..")]
        [TestCase("{install}/../_saves")]
        [TestCase("{install}/../_saves/port/2026-12-04_100000")]
        [TestCase("{install}/../other-port/saves")]
        [TestCase("{home}/AppData")]
        [TestCase("{local}/..")]
        [TestCase("{home}/..")]
        [TestCase("{documents}/..")]
        // the first folder under Documents, AppData and home
        [TestCase("{documents}/*")]
        [TestCase("{documents}/*.sav")]
        [TestCase("{appdata}/Microsoft/x")]
        [TestCase("{local}/microsoft/Windows/x")]
        [TestCase("{home}/.ssh")]
        [TestCase("{home}/.SSH/id_rsa")]
        [TestCase("{home}/.gnupg/x")]
        [TestCase("{home}/AppData/Roaming/Microsoft/x")]
        [TestCase("")]
        public void Resolve_DropsPathsThatAreABaseOrOutsideEveryBase(string pattern)
        {
            Assert.IsEmpty(SaveLocator.Resolve(new[] { pattern }, Ctx, Root));
        }

        [TestCase("{install}/saves", @"D:\Ports\RecompNite\port\saves")]
        [TestCase("{data}", @"D:\Ports\RecompNite\port\recompdata")]
        [TestCase("{documents}/My Games/x", @"C:\Users\u\Documents\My Games\x")]
        [TestCase("{config}/G/*.sav", @"C:\Users\u\AppData\Roaming\G\*.sav")]
        [TestCase("{local}/G", @"C:\Users\u\AppData\Local\G")]
        [TestCase("{documents}/My Game/saves", @"C:\Users\u\Documents\My Game\saves")]
        [TestCase("{documents}/My Game/*.sav", @"C:\Users\u\Documents\My Game\*.sav")]
        [TestCase("{home}/Library/Application Support/G/saves", @"C:\Users\u\Library\Application Support\G\saves")]
        public void Resolve_KeepsPathsStrictlyInsideABase(string pattern, string expected)
        {
            CollectionAssert.AreEqual(new[] { expected }, SaveLocator.Resolve(new[] { pattern }, Ctx, Root));
        }

        [TestCase(@"C:\")]
        [TestCase(@"D:\")]
        [TestCase(@"\\server\share")]
        [TestCase(@"C:\Users\u")]
        [TestCase(@"C:\Users\u\Documents\")]
        [TestCase(@"C:\Users\u\AppData\Roaming")]
        [TestCase(@"C:\Users\u\AppData\Local")]
        [TestCase(@"D:\Ports\RecompNite\port")]
        [TestCase(@"C:\Users")]
        [TestCase(@"D:\Ports\RecompNite")]
        [TestCase(@"D:\Ports")]
        [TestCase(@"D:\Ports\RecompNite\_saves")]
        [TestCase(@"D:\Ports\RecompNite\_saves\port")]
        [TestCase(@"D:\Ports\RecompNite\other-port\saves")]
        [TestCase(@"C:\Users\u\AppData")]
        [TestCase("saves")]
        [TestCase("")]
        public void CheckPickedFolder_RefusesRootsAndBases(string folder)
        {
            Assert.IsNotNull(SaveLocator.CheckPickedFolder(folder, Ctx, Root));
        }

        [TestCase(@"E:\Saves\Port")]
        [TestCase(@"C:\Users\u\Documents\My Games\Port")]
        [TestCase(@"D:\Ports\RecompNite\port\saves")]
        public void CheckPickedFolder_AcceptsAnythingElse(string folder)
        {
            Assert.IsNull(SaveLocator.CheckPickedFolder(folder, Ctx, Root));
        }

        [Test]
        public void Locate_PickedFolderOnlyWhenTheCatalogGivesNothingUsable()
        {
            var picked = @"E:\Saves\Port";
            CollectionAssert.AreEqual(new[] { @"D:\Ports\RecompNite\port\saves" }, SaveLocator.Locate(App("{install}/saves"), null, picked, Ctx, Root));
            CollectionAssert.AreEqual(new[] { picked }, SaveLocator.Locate(App(), null, picked, Ctx, Root));
            CollectionAssert.AreEqual(new[] { picked }, SaveLocator.Locate(App("{install}"), null, picked, Ctx, Root));
            Assert.IsEmpty(SaveLocator.Locate(App(), null, null, Ctx, Root));
            Assert.IsEmpty(SaveLocator.Locate(App(), null, @"C:\", Ctx, Root));
        }

        [Test]
        public void Resolve_LocatedFolderThatHoldsTheInstallRoot_StillCannotReachOtherProjects()
        {
            var located = new PlaceholderContext
            {
                Install = @"D:\Games", Data = @"D:\Games\recompdata", Game = "", Documents = Ctx.Documents,
                Local = Ctx.Local, Config = Ctx.Config, AppData = Ctx.AppData, Home = Ctx.Home
            };
            var resolved = SaveLocator.Resolve(new[] { "{install}/saves", "{install}/RecompNite/other-port/saves", "{install}/RecompNite/port/saves", "{install}/RecompNite/_saves/port" },
                located, @"D:\Games\RecompNite");

            Assert.AreEqual(new[] { @"D:\Games\saves" }, resolved);
        }

        [TestCase(@"D:\Ports\RecompNite\port\saves", @"D:\Ports\RecompNite\port\saves\slot1\a.sav", true)]
        [TestCase(@"D:\Ports\RecompNite\port\saves", @"D:\Ports\RecompNite\port\saves", true)]
        [TestCase(@"D:\Ports\RecompNite\port\saves", @"D:\Ports\RecompNite\port\saves2\a.sav", false)]
        [TestCase(@"D:\Ports\RecompNite\port\saves", @"D:\Ports\RecompNite\port\saves\..\evil.sav", false)]
        [TestCase(@"D:\Ports\RecompNite\port\saves", @"C:\Windows\a.sav", false)]
        [TestCase(@"D:\Ports\RecompNite\port\saves\*.sav", @"D:\Ports\RecompNite\port\saves\a.sav", true)]
        [TestCase(@"D:\Ports\RecompNite\port\saves\*.sav", @"D:\Ports\RecompNite\port\saves\a.txt", false)]
        [TestCase(@"D:\Ports\RecompNite\port\saves\*.sav", @"D:\Ports\RecompNite\port\saves\sub\a.sav", false)]
        [TestCase(@"D:\Ports\RecompNite\port\saves\slot*", @"D:\Ports\RecompNite\port\saves\slot1\a.dat", true)]
        [TestCase(@"D:\Ports\RecompNite\port\saves\slot*", @"D:\Ports\RecompNite\port\saves\other\a.dat", false)]
        public void Covers_OnlyWhatTheResolvedPathsNameOrHold(string resolved, string path, bool expected)
        {
            Assert.AreEqual(expected, SaveLocator.Covers(new[] { resolved }, path));
        }
    }
}
