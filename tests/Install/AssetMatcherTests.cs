using NUnit.Framework;
using RecompNite.Install;
using RecompNite.Net;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class AssetMatcherTests
    {
        private static GhAsset A(string name) => new GhAsset { Name = name };

        [Test]
        public void Match_GlobStar()
        {
            var win = A("OpenTricky-0.1.6-win64.zip");
            var hit = AssetMatcher.Match("OpenTricky-*-win64.zip", new[] { A("OpenTricky-0.1.6-linux.zip"), win });

            Assert.That(hit, Is.SameAs(win));
        }

        [Test]
        public void Match_NoMatch_Null()
        {
            Assert.That(AssetMatcher.Match("OpenTricky-*-win64.zip", new[] { A("OpenTricky-0.1.6-linux.zip") }), Is.Null);
            Assert.That(AssetMatcher.Match(null, new[] { A("x") }), Is.Null);
        }

        [Test]
        public void Match_IsWholeName_CaseInsensitive_AndOtherCharactersLiteral()
        {
            Assert.That(AssetMatcher.Match("game-*.zip", new[] { A("old-game-1.zip") }), Is.Null, "whole name");
            Assert.That(AssetMatcher.Match("GAME-*.ZIP", new[] { A("game-1.zip") }), Is.Not.Null, "case");
            Assert.That(AssetMatcher.Match("a.b+c", new[] { A("aXb+c") }), Is.Null, "dot is literal");
            Assert.That(AssetMatcher.Match("a.b+c", new[] { A("a.b+c") }), Is.Not.Null);
        }
    }
}
