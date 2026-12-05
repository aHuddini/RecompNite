using System;
using NUnit.Framework;
using RecompNite.Net;

namespace RecompNite.Tests.Net
{
    [TestFixture]
    public class ImageCachePlanTests
    {
        [TestCase("https://recompstore.com/img/pc-skproject-cover-89d841c7.jpg", true)]
        [TestCase("https://recompstore.com/img/hero_0a1b2c3d4e5f.webp?w=440", true)]
        [TestCase("https://recompstore.com/img/cover.jpg", false)]
        [TestCase("https://recompstore.com/img/cover-2024.png", false)]
        [TestCase("https://github.com/x/y/raw/main/icon.png", false)]
        [TestCase("not a link", false)]
        public void Immutable_OnlyContentHashedFileNames(string url, bool immutable)
        {
            Assert.That(ImageCachePlan.Immutable(url), Is.EqualTo(immutable));
        }

        [Test]
        public void Trim_LeastRecentlyUsedFirst_HashedOnesOnlyWhenStillOver()
        {
            var now = DateTime.UtcNow;
            CachedImage File(string path, int hoursAgo, bool immutable) =>
                new CachedImage { Path = path, Bytes = 100, LastUsed = now.AddHours(-hoursAgo), Immutable = immutable };
            var files = new[] { File("hashed-old", 50, true), File("plain-recent", 1, false), File("plain-old", 10, false), File("hashed-new", 2, true) };

            Assert.That(ImageCachePlan.Trim(files, 400), Is.Empty);
            Assert.That(ImageCachePlan.Trim(files, 300), Is.EqualTo(new[] { "plain-old" }));
            Assert.That(ImageCachePlan.Trim(files, 100), Is.EqualTo(new[] { "plain-old", "plain-recent", "hashed-old" }));
        }
    }
}
