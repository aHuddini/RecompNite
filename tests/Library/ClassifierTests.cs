using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class ClassifierTests
    {
        private static RlApp Fixture(string id)
        {
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "catalog-sample.json");
            return CatalogParser.Parse(File.ReadAllText(path)).Apps.Single(a => a.Id == id);
        }

        private static RlApp Windows(string asset) => new RlApp
        {
            Systems = new List<string> { "windows" },
            Assets = new Dictionary<string, string> { ["windows"] = asset }
        };

        [TestCase("opentricky")]
        [TestCase("athelas")]
        [TestCase("projectcane")]
        [TestCase("dbz1")]
        [TestCase("crashott-pc")]
        [TestCase("zelda64recomp")]
        public void Installable_FixtureApps(string id)
        {
            Assert.That(Installability.IsInstallable(Fixture(id)), Is.True);
        }

        [Test]
        public void Installable_SoonAndUnsupportedAssetsAreNot()
        {
            var soon = Windows("x.zip");
            soon.Soon = true;
            Assert.That(Installability.IsInstallable(soon), Is.False);
            Assert.That(Installability.IsInstallable(Windows("x.bat")), Is.False);
            Assert.That(Installability.IsInstallable(Windows("x.tar.xz")), Is.True);
            Assert.That(Installability.IsInstallable(new RlApp()), Is.False);

            var source = Windows("x.zip");
            source.Boot = new RlBoot { Kind = "source" };
            Assert.That(Installability.IsInstallable(source), Is.False);
        }

        [TestCase("dbz1", "dbz1.exe", null, DownloadKind.SingleProgram)]
        [TestCase("crashott-pc", "CrashSetup-v1.07.exe", null, DownloadKind.Installer)]
        [TestCase("rerac-launcher", "rerac-launcher-windows-x64.msi", null, DownloadKind.Installer)]
        [TestCase("athelas", "Athelas-1.9.5.7z", null, DownloadKind.Archive)]
        [TestCase("dbz1", "dbz1.exe", "installer", DownloadKind.Installer)]
        public void DownloadKind_Resolves(string id, string asset, string curated, DownloadKind expected)
        {
            Assert.That(DownloadKindResolver.Resolve(Fixture(id), asset, curated), Is.EqualTo(expected));
        }

        [Test]
        public void DownloadKind_UnknownExtensionIsUnsupported()
        {
            Assert.That(DownloadKindResolver.Resolve(Windows("x.bat"), "x.bat", null), Is.EqualTo(DownloadKind.Unsupported));
        }

        [TestCase("Super Mario 64 [Co-op DX]", "supermario64coopdx")]
        [TestCase("SSX Tricky", "ssxtricky")]
        [TestCase(null, "")]
        public void Normalize_KeepsLettersAndDigits(string input, string expected)
        {
            Assert.That(GameNameKey.Normalize(input), Is.EqualTo(expected));
        }

        private static RlApp WithTags(params string[] tags) => new RlApp { Tags = tags.ToList() };

        [Test]
        public void Multiplayer_FromBootTagsAndCurated()
        {
            var boot = new RlApp { Boot = new RlBoot { Multiplayer = "both" } };
            Assert.That(MultiplayerClassifier.Classify(boot, null), Is.EqualTo(Multiplayer.Both));
            Assert.That(MultiplayerClassifier.Classify(WithTags("Netplay"), null), Is.EqualTo(Multiplayer.Online));
            Assert.That(MultiplayerClassifier.Classify(WithTags("Split-screen Co-op"), null), Is.EqualTo(Multiplayer.Local));
            Assert.That(MultiplayerClassifier.Classify(WithTags("Online", "Local Co-op"), null), Is.EqualTo(Multiplayer.Both));
            Assert.That(MultiplayerClassifier.Classify(WithTags("Multiplayer"), null), Is.EqualTo(Multiplayer.Unspecified));
            Assert.That(MultiplayerClassifier.Classify(new RlApp(), null), Is.EqualTo(Multiplayer.NotStated));
            Assert.That(MultiplayerClassifier.Classify(boot, new CuratedEntry { Multiplayer = "none" }), Is.EqualTo(Multiplayer.None));
        }

        [TestCase("Localization")]
        [TestCase("Multilingual")]
        [TestCase("Multi-platform")]
        public void Multiplayer_FeatureTagsAreNotClaims(string tag)
        {
            Assert.That(MultiplayerClassifier.Classify(WithTags(tag), null), Is.EqualTo(Multiplayer.NotStated));
        }

        [Test]
        public void Ai_DeveloperIsCaseInsensitive()
        {
            var app = new RlApp { Ai = new RlAi { Uses = new List<string> { "art" }, By = "Developer" } };
            Assert.That(AiUsageFormatter.Describe(app, null).Source, Is.EqualTo(AiSource.Developer));
        }

        [Test]
        public void Ai_SourcesAndPills()
        {
            var store = new RlApp { Ai = new RlAi { Uses = new List<string> { "code" }, By = "store" } };
            var d = AiUsageFormatter.Describe(store, null);
            Assert.That(d.Source, Is.EqualTo(AiSource.RecompLauncher));
            Assert.That(d.PillText, Is.EqualTo("AI: code"));

            var dev = new RlApp { Ai = new RlAi { Uses = new List<string> { "code", "art" }, By = "developer", Note = "x" } };
            d = AiUsageFormatter.Describe(dev, null);
            Assert.That(d.Source, Is.EqualTo(AiSource.Developer));
            Assert.That(d.PillText, Is.EqualTo("AI: code, art"));
            Assert.That(d.Note, Is.EqualTo("x"));
            Assert.That(d.Sentence, Does.Contain("code, art").And.Contain("developer").And.Contain("x"));

            d = AiUsageFormatter.Describe(new RlApp(), null);
            Assert.That(d.Source, Is.EqualTo(AiSource.NotStated));
            Assert.That(d.PillText, Is.EqualTo("AI: not stated"));

            var none = new CuratedEntry { Ai = new RlAi { Uses = new List<string>() } };
            d = AiUsageFormatter.Describe(store, none);
            Assert.That(d.Source, Is.EqualTo(AiSource.RecompNite));
            Assert.That(d.PillText, Is.EqualTo("No AI"));
        }

        [Test]
        public void PlayerScore_ParsesPercent()
        {
            Assert.That(PlayerScore.Parse("Easy Setup · Settings in the launcher · 97% from players"), Is.EqualTo(97));
            Assert.That(PlayerScore.Parse("Easy Setup"), Is.Null);
            Assert.That(PlayerScore.Parse(null), Is.Null);
        }

        [TestCase("xbox", "xbox")] [TestCase("x360", "xbox360")] [TestCase("xone", "xbox_one")]
        [TestCase("xseries", "xbox_series")] [TestCase("n64", "nintendo_64")] [TestCase("ps1", "sony_playstation")]
        [TestCase("ps2", "sony_playstation2")] [TestCase("ps3", "sony_playstation3")] [TestCase("ps4", "sony_playstation4")]
        [TestCase("gc", "nintendo_gamecube")] [TestCase("wii", "nintendo_wii")] [TestCase("wiiu", "nintendo_wiiu")]
        [TestCase("snes", "nintendo_super_nes")] [TestCase("nes", "nintendo_nes")] [TestCase("gb", "nintendo_gameboy")]
        [TestCase("gbc", "nintendo_gameboycolor")] [TestCase("gba", "nintendo_gameboyadvance")]
        [TestCase("ds", "nintendo_ds")] [TestCase("3ds", "nintendo_3ds")] [TestCase("switch", "nintendo_switch")]
        [TestCase("switch2", "nintendo_switch2")] [TestCase("vb", "nintendo_virtualboy")]
        [TestCase("dc", "sega_dreamcast")] [TestCase("saturn", "sega_saturn")] [TestCase("genesis", "sega_genesis")]
        [TestCase("s32x", "sega_32x")] [TestCase("gg", "sega_gamegear")] [TestCase("psp", "sony_psp")]
        [TestCase("vita", "sony_vita")] [TestCase("ps5", "sony_playstation5")] [TestCase("pce", "nec_turbografx_16")]
        [TestCase("cdi", "philips_cdi")] [TestCase("amiga", "commodore_amiga")] [TestCase("pc", "pc_windows")]
        [TestCase("arcade", null)] [TestCase("mobile", null)] [TestCase("other", null)] [TestCase(null, null)]
        public void PlatformMap_MapsOrigins(string origin, string expected)
        {
            Assert.That(PlatformMap.ToSpecId(origin), Is.EqualTo(expected));
        }

        [Test]
        public void ScanPolicy_ByVerdict()
        {
            Assert.That(ScanPolicy.Evaluate(Fixture("xerenge")), Is.EqualTo(ScanVerdict.Block));
            Assert.That(ScanPolicy.Evaluate(Fixture("opentricky")), Is.EqualTo(ScanVerdict.Clear));
            Assert.That(ScanPolicy.Evaluate(Fixture("athelas")), Is.EqualTo(ScanVerdict.Warn));
            Assert.That(ScanPolicy.Evaluate(Fixture("bare-app")), Is.EqualTo(ScanVerdict.Warn));

            var pending = Windows("x.zip");
            pending.Files = new Dictionary<string, RlFile> { ["windows"] = new RlFile { Scan = "pending" } };
            Assert.That(ScanPolicy.Evaluate(pending), Is.EqualTo(ScanVerdict.Warn));
        }
    }
}
