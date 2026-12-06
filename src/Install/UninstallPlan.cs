using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RecompNite.Library;

namespace RecompNite.Install
{
    public enum UninstallAction { DeleteFolder, KeepFolder, RunUninstaller }

    public static class UninstallPlan
    {
        // A folder is deleted only when RecompNite made it: exactly <root>\<appId>, where root is the one the install went
        // into (else the setting's), not located by the player, and not a link to somewhere else. Everything else keeps its
        // files and loses only the record.
        public static UninstallAction For(InstallRecord record, string root)
        {
            root = record.Root ?? root;
            if (record.Kind == DownloadKind.Installer) return UninstallAction.RunUninstaller;
            if (record.Located || !InstallPaths.TryProjectFolder(root, record.AppId, out var own)) return UninstallAction.KeepFolder;

            string folder;
            try { folder = Path.GetFullPath(record.Folder ?? "").TrimEnd(Path.DirectorySeparatorChar); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return UninstallAction.KeepFolder;
            }
            if (!string.Equals(folder, own, StringComparison.OrdinalIgnoreCase)) return UninstallAction.KeepFolder;

            return Directory.Exists(own) && (File.GetAttributes(own) & FileAttributes.ReparsePoint) != 0
                ? UninstallAction.KeepFolder
                : UninstallAction.DeleteFolder;
        }

        // the first other project of the game that is still installed, which the game then follows
        public static InstallRecord Remaining(IEnumerable<string> projectIds, string removedId, Func<string, InstallRecord> installed)
        {
            return projectIds.Where(id => id != removedId).Select(installed).FirstOrDefault(r => r != null);
        }
    }
}
