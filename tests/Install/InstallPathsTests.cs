using NUnit.Framework;
using RecompNite.Install;

namespace RecompNite.Tests.Install
{
    [TestFixture]
    public class InstallPathsTests
    {
        private const string Root = @"C:\Games\RecompNite";

        [TestCase("..")]
        [TestCase(".")]
        [TestCase("...")]
        [TestCase("a/b")]
        [TestCase(@"a\b")]
        [TestCase("C:x")]
        [TestCase("con.")]
        [TestCase("a ")]
        [TestCase("con")]
        [TestCase("NUL.txt")]
        [TestCase("")]
        [TestCase(null)]
        [TestCase("_saves")]
        [TestCase("_SAVES")]
        public void ProjectFolder_RejectsUnsafeAppIds(string appId)
        {
            Assert.IsFalse(InstallPaths.TryProjectFolder(Root, appId, out var folder));
            Assert.IsNull(folder);
        }

        [Test]
        public void ProjectFolder_AcceptsPlainId()
        {
            Assert.IsTrue(InstallPaths.TryProjectFolder(Root + @"\", "opentricky", out var folder));
            Assert.AreEqual(@"C:\Games\RecompNite\opentricky", folder);
        }

        [TestCase(@"C:\Games\RecompNite", false)]
        [TestCase(@"C:\Games\RecompNite\", false)]
        [TestCase(@"C:\Games\RecompNite2", false)]
        [TestCase(@"C:\Games\RecompNite2\port", false)]
        [TestCase(@"C:\Games\RecompNite\..\Other", false)]
        [TestCase(@"D:\Elsewhere\port", false)]
        [TestCase(@"C:\Games\RecompNite\port", true)]
        [TestCase(@"c:\games\recompnite\port\", true)]
        public void CanDeleteFolder_OnlyStrictlyInsideRoot(string folder, bool expected)
        {
            Assert.AreEqual(expected, InstallPaths.CanDeleteFolder(Root, folder));
        }

        [Test]
        public void PickedExe_MustBeInsideFolder()
        {
            const string folder = @"C:\Games\RecompNite\port";
            Assert.AreEqual(@"bin\Game.exe", InstallPaths.RelativeInside(folder, @"C:\Games\RecompNite\port\bin\Game.exe"));
            Assert.IsNull(InstallPaths.RelativeInside(folder, @"C:\Games\RecompNite\port2\Game.exe"));
            Assert.IsNull(InstallPaths.RelativeInside(folder, @"C:\Games\RecompNite\port\..\Game.exe"));
            Assert.IsNull(InstallPaths.RelativeInside(folder, @"D:\Game.exe"));
            Assert.IsNull(InstallPaths.RelativeInside(folder, folder));
        }
    }
}
