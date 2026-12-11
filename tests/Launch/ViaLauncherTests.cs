using NUnit.Framework;
using RecompNite.Install;
using RecompNite.Launch;

namespace RecompNite.Tests.Launch
{
    [TestFixture]
    public class ViaLauncherTests
    {
        private const string Linked = @"D:\Portable\RL\RecompLauncher.exe";
        private const string Installed = @"C:\Users\p\AppData\Local\RecompLauncher\RecompLauncher.exe";
        private static readonly InstallRecord Its = new InstallRecord { AppId = "sm64", Launcher = true };

        private static string Program(InstallRecord record, string command, params string[] present) =>
            ViaLauncher.Program(record, command, @"C:\Users\p\AppData\Local", p => System.Array.IndexOf(present, p) >= 0);

        [Test]
        public void Program_TakesTheLinksProgram_QuotedOrNot()
        {
            Assert.That(Program(Its, "\"" + Linked + "\" \"%1\"", Linked, Installed), Is.EqualTo(Linked));
            Assert.That(Program(Its, @"D:\RL.exe %1", @"D:\RL.exe"), Is.EqualTo(@"D:\RL.exe"));
        }

        [Test]
        public void Program_FallsBackToTheInstall_WhenTheLinkIsMissingOrGone()
        {
            Assert.That(Program(Its, null, Installed), Is.EqualTo(Installed));
            Assert.That(Program(Its, "\"" + Linked + "\" \"%1\"", Installed), Is.EqualTo(Installed));
        }

        [Test]
        public void Program_IsNull_ForOwnInstallsAndWhenNothingIsFound()
        {
            Assert.That(Program(new InstallRecord { AppId = "sm64" }, "\"" + Linked + "\" \"%1\"", Linked), Is.Null);
            Assert.That(Program(Its, "\"" + Linked + "\" \"%1\""), Is.Null);
        }

        [Test]
        public void StartInfo_PlaysTheApp()
        {
            var info = ViaLauncher.StartInfo(Linked, "sm64");
            Assert.That(info.Arguments, Is.EqualTo("--play sm64"));
            Assert.That(info.WorkingDirectory, Is.EqualTo(@"D:\Portable\RL"));
        }
    }
}
