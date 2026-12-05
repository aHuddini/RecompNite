using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using RecompNite.Library;

namespace RecompNite.Install
{
    // The folder a fresh install puts its files in, and how a cancelled or failed install is taken back. A folder that
    // already held files is the player's: what the install replaces is copied aside first, and the folder is never deleted.
    public class InstallTarget
    {
        private readonly bool _created;
        private string _backupDir;
        private IReadOnlyList<string> _written;

        public InstallTarget(string folder)
        {
            Folder = folder;
            _created = !Directory.Exists(folder);
            HeldFiles = !_created && Directory.EnumerateFileSystemEntries(folder).Any();
        }

        public string Folder { get; }

        // the player agrees before an install goes into such a folder, and it is recorded as one RecompNite never deletes
        public bool HeldFiles { get; }

        // unpacks or copies the download into the folder; a failure part way puts back what it had replaced
        public void Place(PortInstaller installer, DownloadKind kind, string downloaded, ICollection<string> keepTopFolders, DateTime now)
        {
            var name = Path.GetFileName(downloaded);
            if (!HeldFiles)
            {
                if (kind == DownloadKind.Archive) _written = ArchiveExtractor.ExtractOver(downloaded, Folder, null, keepTopFolders);
                else
                {
                    installer.PlaceSingleProgram(downloaded, Folder, name);
                    _written = new[] { name };
                }
                return;
            }

            _backupDir = UpdateService.BackupDir(Folder, "before-install-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), now)
                ?? throw new InvalidOperationException("RecompNite cannot make a backup folder in " + Folder + ".");
            _written = UpdateService.ApplyFiles(installer, kind, downloaded, Folder, name, _backupDir, keepTopFolders);
        }

        // A folder the install created is deleted (only when it lies inside root). In one that was there before, the files
        // the install replaced come back from their copies and the files it added go, so it is left as it was. A copy that
        // could not be put back may be the player's only one, so the backup folder is kept while it holds any file.
        // Returns that kept backup folder; null when nothing was kept.
        public string Undo(string root)
        {
            if (_created)
            {
                if (InstallPaths.CanDeleteFolder(root, Folder)) FolderRemover.Delete(Folder);
                return null;
            }

            foreach (var relative in _written ?? new string[0])
            {
                var path = Path.Combine(Folder, relative);
                var copy = _backupDir == null ? null : Path.Combine(_backupDir, relative);
                if (copy != null && File.Exists(copy))
                {
                    File.Copy(copy, path, true);
                    File.Delete(copy);
                    continue;
                }
                if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
                RemoveEmptyFolders(Path.GetDirectoryName(path));
            }
            // a backup folder that is a link was refused before anything was copied, and what it points at is not ours
            if (_backupDir == null || UpdateService.BackupRefusal(Folder, _backupDir) != null) return null;
            if (Directory.Exists(_backupDir) && Directory.EnumerateFiles(_backupDir, "*", SearchOption.AllDirectories).Any()) return _backupDir;
            FolderRemover.Delete(_backupDir);
            RemoveEmptyFolders(Path.GetDirectoryName(_backupDir));
            return null;
        }

        // up to, never including, the install folder
        private void RemoveEmptyFolders(string dir)
        {
            while (InstallPaths.RelativeInside(Folder, dir) != null && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
                dir = Path.GetDirectoryName(dir);
            }
        }
    }
}
