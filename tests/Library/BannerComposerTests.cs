using System;
using System.IO;
using NUnit.Framework;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class BannerComposerTests
    {
        private string _root;

        [SetUp]
        public void SetUp() { _root = Path.Combine(Path.GetTempPath(), "rn-banners-" + Guid.NewGuid().ToString("N")); }

        [TearDown]
        public void TearDown() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

        private string Touch(params string[] parts)
        {
            var path = Path.Combine(_root, Path.Combine(parts));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, new byte[] { 1 });
            return path;
        }

        private static readonly OriginPlatform Switch2 = new OriginPlatform { SpecId = "nintendo_switch2", Name = "Nintendo Switch 2" };

        [Test]
        public void Override_ByPlatformName_IsUsedWhenTheThemeHasNone()
        {
            var expected = Touch("extras", "ByPlatformName", "Nintendo Switch 2.png");
            Directory.CreateDirectory(Path.Combine(_root, "theme"));

            Assert.That(BannerComposer.FindBase(new[] { Path.Combine(_root, "extras") }, new[] { Path.Combine(_root, "theme") }, Switch2), Is.EqualTo(expected));
        }

        [Test]
        public void Override_BySpecId_WinsOverTheTheme()
        {
            var expected = Touch("extras", "ByPlatformSpecId", "nintendo_switch2.jpg");
            Touch("theme", "Images", "Banners", "PlatformSpecId", "nintendo_switch2.png");

            Assert.That(BannerComposer.FindBase(new[] { Path.Combine(_root, "extras") }, new[] { Path.Combine(_root, "theme") }, Switch2), Is.EqualTo(expected));
        }

        [Test]
        public void NoOverride_FallsBackToTheTheme_ThenNull()
        {
            var theme = Touch("theme", "Images", "Banners", "PlatformName", "Nintendo Switch 2.png");

            Assert.That(BannerComposer.FindBase(new[] { Path.Combine(_root, "missing") }, new[] { Path.Combine(_root, "theme") }, Switch2), Is.EqualTo(theme));
            File.Delete(theme);
            Assert.That(BannerComposer.FindBase(null, new[] { Path.Combine(_root, "theme") }, Switch2), Is.Null);
        }

        [Test]
        public void Style_UnmarkedFolderIsOld_MarkedFolderIsCurrent()
        {
            Assert.That(BannerComposer.ReadStyle(_root), Is.EqualTo(1));
            BannerComposer.WriteStyle(_root);
            Assert.That(BannerComposer.ReadStyle(_root), Is.EqualTo(BannerComposer.StyleVersion));
        }
    }
}
