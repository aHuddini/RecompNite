using NUnit.Framework;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class SafeUrlTests
    {
        [TestCase("javascript:alert(1)")]
        [TestCase("file:///C:/x.png")]
        [TestCase(@"\\server\share\x.png")]
        [TestCase("http://")]
        [TestCase("http://example.com/x.png")]
        [TestCase("/media/x.png")]
        [TestCase(null)]
        public void Https_RejectsUnsafe(string url)
        {
            Assert.That(SafeUrl.Https(url), Is.Null);
        }

        [Test]
        public void Https_AcceptsAnyHostForImages_AndOnlyIgdbForIgdb()
        {
            Assert.That(SafeUrl.Https("https://evil.com/x"), Is.Not.Null);
            Assert.That(SafeUrl.Https("https://evil.com/x", "igdb.com"), Is.Null);
            Assert.That(SafeUrl.Https("https://www.igdb.com/games/x", "igdb.com"), Is.Not.Null);
            Assert.That(SafeUrl.Https("https://igdb.com/games/x", "igdb.com"), Is.Not.Null);
            Assert.That(SafeUrl.Https("https://notigdb.com/x", "igdb.com"), Is.Null);
            Assert.That(SafeUrl.Https("https://igdb.com.evil.com/x", "igdb.com"), Is.Null);
        }

        [TestCase("GiZcesi/OpenTricky", "https://github.com/GiZcesi/OpenTricky")]
        [TestCase("a/b/../c", null)]
        [TestCase("evil.com/../x", null)]
        [TestCase("https://evil.com/x/y", null)]
        [TestCase("o/..", null)]
        [TestCase("../x", null)]
        [TestCase("./x", null)]
        public void GitHubRepo_OnlyOwnerSlashName(string repo, string expected)
        {
            Assert.That(SafeUrl.GitHubRepo(repo), Is.EqualTo(expected));
        }
    }
}
