using NUnit.Framework;
using RecompNite.Launch;

namespace RecompNite.Tests.Launch
{
    [TestFixture]
    public class CommandLineTests
    {
        [Test]
        public void Join_PlainArguments_AreNotQuoted() =>
            Assert.AreEqual("--play --fullscreen=false", CommandLine.Join(new[] { "--play", "--fullscreen=false" }));

        [Test]
        public void Join_Spaces_AreQuoted() =>
            Assert.AreEqual(@"--dvd ""C:\My Games\a.iso""", CommandLine.Join(new[] { "--dvd", @"C:\My Games\a.iso" }));

        [Test]
        public void Join_TrailingBackslashWithSpaces_IsDoubledBeforeTheClosingQuote() =>
            Assert.AreEqual(@"""C:\My Dir\\""", CommandLine.Join(new[] { @"C:\My Dir\" }));

        [Test]
        public void Join_EmbeddedQuote_IsEscaped() =>
            Assert.AreEqual(@"""say \""hi\""""", CommandLine.Join(new[] { "say \"hi\"" }));

        [Test]
        public void Join_BackslashesBeforeAQuote_AreDoubled() =>
            Assert.AreEqual(@"""a\\\""b""", CommandLine.Join(new[] { "a\\\"b" }));

        [Test]
        public void Join_EmptyArgument_IsKept() =>
            Assert.AreEqual(@"a """" b", CommandLine.Join(new[] { "a", "", "b" }));

        [Test]
        public void Join_BackslashWithoutSpaces_IsLeftAlone() =>
            Assert.AreEqual(@"C:\games\", CommandLine.Join(new[] { @"C:\games\" }));
    }
}
