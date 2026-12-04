using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace RecompNite.Install
{
    public static class InstallerRunner
    {
        // Runs an installer or uninstaller the player can see and waits for it to exit. Shell execute lets Windows
        // show its own elevation prompt; declining it throws Win32Exception.
        public static Task<int> RunAsync(string path)
        {
            var msi = path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            var info = msi ? new ProcessStartInfo("msiexec.exe", "/i \"" + path + "\"") : new ProcessStartInfo(path);
            info.UseShellExecute = true;
            info.WorkingDirectory = Path.GetDirectoryName(path);

            var process = Process.Start(info) ?? throw new Win32Exception("The installer did not start.");
            return Task.Run(() =>
            {
                using (process)
                {
                    process.WaitForExit();
                    return process.ExitCode;
                }
            });
        }

        // msiexec reports a finished install that needs a restart as 3010 or 1641
        public static bool Succeeded(int exitCode) => exitCode == 0 || exitCode == 3010 || exitCode == 1641;
    }
}
