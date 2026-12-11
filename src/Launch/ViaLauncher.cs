using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using RecompNite.Common;
using RecompNite.Install;

namespace RecompNite.Launch
{
    // RecompLauncher plays the games it installed itself, so its achievements, play time and cloud saves follow the session
    public static class ViaLauncher
    {
        // RecompLauncher's program when it plays this game, else null: not its game, or not found
        public static string Find(InstallRecord record)
        {
            if (record?.Launcher != true) return null;
            string command;
            using (var key = Registry.CurrentUser.OpenSubKey(Constants.LauncherLinkCommandKey))
                command = key?.GetValue("") as string;
            return Program(record, command, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), File.Exists);
        }

        // the program its link runs, else its per-user install
        public static string Program(InstallRecord record, string linkCommand, string localAppData, Func<string, bool> exists)
        {
            if (record?.Launcher != true) return null;
            var installed = string.IsNullOrEmpty(localAppData) ? null : Path.Combine(localAppData, Constants.LauncherInstallFolder, Constants.LauncherProgram);
            return new[] { FirstArgument(linkCommand), installed }.FirstOrDefault(p => !string.IsNullOrEmpty(p) && exists(p));
        }

        public static ProcessStartInfo StartInfo(string program, string appId) =>
            new ProcessStartInfo(program, CommandLine.Join(new[] { Constants.LauncherPlayArgument, appId }))
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(program)
            };

        // "C:\Apps\RecompLauncher.exe" "%1" -> C:\Apps\RecompLauncher.exe
        private static string FirstArgument(string command)
        {
            var c = command?.Trim();
            if (string.IsNullOrEmpty(c)) return null;
            if (c[0] == '"')
            {
                var end = c.IndexOf('"', 1);
                return end > 1 ? c.Substring(1, end - 1) : null;
            }
            var space = c.IndexOf(' ');
            return space < 0 ? c : c.Substring(0, space);
        }
    }
}
