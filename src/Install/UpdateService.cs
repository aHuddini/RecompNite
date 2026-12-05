using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using RecompNite.Catalog;
using RecompNite.Common;
using RecompNite.Library;
using RecompNite.Net;

namespace RecompNite.Install
{
    public class PendingUpdate
    {
        public InstallRecord Record { get; set; }
        public RlApp App { get; set; }
        public GhRelease Latest { get; set; }
    }

    // the decisions and file work of an update, apart from Playnite: what counts as newer, where the old files go, what is kept
    public static class UpdateService
    {
        public const int KeepBackups = 2;

        // tags differ (case and a leading v ignored); a located install has no tag, so any release counts as newer
        public static bool IsUpdate(InstallRecord rec, GhRelease latest)
        {
            if (rec == null || latest == null || string.IsNullOrWhiteSpace(latest.TagName)) return false;
            if (string.IsNullOrWhiteSpace(rec.Tag)) return true;
            return !string.Equals(Plain(rec.Tag), Plain(latest.TagName), StringComparison.OrdinalIgnoreCase);
        }

        private static string Plain(string tag)
        {
            tag = tag.Trim();
            return tag.Length > 1 && (tag[0] == 'v' || tag[0] == 'V') ? tag.Substring(1) : tag;
        }

        public static string NotificationText(string gameName, InstallRecord rec, GhRelease latest) =>
            "Update available: " + gameName + (string.IsNullOrWhiteSpace(rec.Tag) ? "" : " " + rec.Tag) + " → " + latest.TagName;

        // The releases of every installed project that has a newer one. A repo is asked once however many projects
        // share it; one that cannot be asked is skipped, because a check must never bother the player.
        public static async Task<List<PendingUpdate>> CheckAsync(IEnumerable<(InstallRecord Record, RlApp App)> installed,
            Func<string, Task<GhRelease>> latestOf, Action<string, Exception> warn)
        {
            var latestByRepo = new Dictionary<string, GhRelease>(StringComparer.OrdinalIgnoreCase);
            var pending = new List<PendingUpdate>();
            foreach (var (record, app) in installed)
            {
                var repo = app?.Repo?.Trim();
                if (string.IsNullOrEmpty(repo)) continue;
                if (!latestByRepo.TryGetValue(repo, out var latest))
                {
                    try { latest = await latestOf(repo).ConfigureAwait(false); }
                    catch (Exception ex) when (!(ex is OperationCanceledException))
                    {
                        warn?.Invoke("Could not check " + repo + " for updates.", ex);
                    }
                    latestByRepo[repo] = latest;
                }
                if (IsUpdate(record, latest)) pending.Add(new PendingUpdate { Record = record, App = app, Latest = latest });
            }
            return pending;
        }

        // The tag comes from GitHub, so it becomes one plain folder name: separators and invalid characters turn into
        // "_", trailing dots and spaces go, and a name Windows reserves is prefixed. Nothing left means no tag to name it by.
        public static string BackupFolderName(string oldTag, DateTime now)
        {
            var name = new string((oldTag ?? "").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray())
                .Trim().TrimEnd('.', ' ');
            if (name.Length == 0) return "unknown-" + now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            return InstallPaths.IsDeviceName(name) ? "_" + name : name;
        }

        // <folder>\.recompnite-backup\<oldTag>; null when that cannot be made to lie inside the backup folder
        public static string BackupDir(string folder, string oldTag, DateTime now) =>
            InstallPaths.TryProjectFolder(Path.Combine(folder, Constants.BackupFolder), BackupFolderName(oldTag, now), out var dir) ? dir : null;

        // Deletes all but the newest `keep` backups. Only direct children of the backup folder are touched, never the
        // folder itself, and a link in there is removed as a link.
        public static void PruneBackups(string folder, int keep)
        {
            var backups = new DirectoryInfo(Path.Combine(folder, Constants.BackupFolder));
            if (!backups.Exists || (backups.Attributes & FileAttributes.ReparsePoint) != 0) return;
            foreach (var old in backups.GetDirectories()
                .OrderByDescending(d => d.CreationTimeUtc > d.LastWriteTimeUtc ? d.CreationTimeUtc : d.LastWriteTimeUtc).Skip(keep))
                FolderRemover.Delete(old.FullName);
        }

        // Puts the downloaded files in the folder, the ones they replace copied to backupDir first. An archive unpacks over
        // the folder (files it does not hold stay); a single program replaces the old one.
        public static void ApplyFiles(PortInstaller installer, DownloadKind kind, string downloaded, string folder, string oldProgram, string backupDir)
        {
            if (kind == DownloadKind.Archive)
            {
                ArchiveExtractor.ExtractOver(downloaded, folder, backupDir);
                return;
            }

            var relative = string.IsNullOrWhiteSpace(oldProgram) ? null
                : InstallPaths.RelativeInside(folder, Path.Combine(folder, oldProgram));
            if (relative != null && File.Exists(Path.Combine(folder, relative)))
            {
                var backup = Path.Combine(backupDir, relative);
                // an earlier failed update may have saved the original already
                if (!File.Exists(backup))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(Path.Combine(folder, relative), backup);
                }
            }
            installer.PlaceSingleProgram(downloaded, folder, Path.GetFileName(downloaded));
        }
    }
}
