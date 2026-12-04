using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using RecompNite.Install;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class ChecksumVerifierTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_dir, true);

        [Test]
        public void Verify_MatchesAndMismatches()
        {
            var file = Path.Combine(_dir, "a.bin");
            var bytes = Encoding.UTF8.GetBytes("hello recomp");
            File.WriteAllBytes(file, bytes);
            var hex = BitConverter.ToString(SHA256.Create().ComputeHash(bytes)).Replace("-", "");

            Assert.That(ChecksumVerifier.Verify(file, hex.ToLowerInvariant()), Is.True);
            Assert.That(ChecksumVerifier.Verify(file, hex.ToUpperInvariant()), Is.True);
            Assert.That(ChecksumVerifier.Verify(file, new string('0', 64)), Is.False);
            Assert.That(ChecksumVerifier.Verify(file, null), Is.False);
            Assert.That(ChecksumVerifier.Verify(file, ""), Is.False);
        }
    }
}
