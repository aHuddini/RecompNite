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
            return !SameTag(rec.Tag, latest.TagName);
        }

        // case and a leading v ignored
        internal static bool SameTag(string a, string b) =>
            !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(Plain(a), Plain(b), StringComparison.OrdinalIgnoreCase);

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
            Func<RlApp, Task<GhRelease>> latestOf, Action<string, Exception> warn)
        {
            var latestByRepo = new Dictionary<string, GhRelease>(StringComparer.OrdinalIgnoreCase);
            var pending = new List<PendingUpdate>();
            foreach (var (record, app) in installed)
            {
                var repo = app?.Repo?.Trim();
                if (string.IsNullOrEmpty(repo)) continue;
                // off GitHub the latest is the version the catalog names for this very project
                var key = ScanPolicy.OnlyScannedVersion(app) ? repo + "@" + app.Tag : repo;
                if (!latestByRepo.TryGetValue(key, out var latest))
                {
                    try { latest = await latestOf(app).ConfigureAwait(false); }
                    catch (Exception ex) when (!(ex is OperationCanceledException))
                    {
                        warn?.Invoke("Could not check " + repo + " for updates.", ex);
                    }
                    latestByRepo[key] = latest;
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
        // folder itself, and a link in there is removed as a link. A folder holding no files (a rolled-back update leaves
        // one) is no backup: it is removed and does not take a place from a real one.
        public static void PruneBackups(string folder, int keep)
        {
            var backups = new DirectoryInfo(Path.Combine(folder, Constants.BackupFolder));
            if (!backups.Exists || IsLink(backups)) return;
            var real = new List<DirectoryInfo>();
            foreach (var dir in backups.GetDirectories())
            {
                if (IsLink(dir) || dir.EnumerateFiles("*", SearchOption.AllDirectories).Any()) real.Add(dir);
                else FolderRemover.Delete(dir.FullName);
            }
            foreach (var old in real.OrderByDescending(d => d.CreationTimeUtc > d.LastWriteTimeUtc ? d.CreationTimeUtc : d.LastWriteTimeUtc).Skip(keep))
                FolderRemover.Delete(old.FullName);
        }

        // null when backupDir can be written to; else a plain sentence. A link in the way would send the copies of the
        // old files to wherever it points.
        public static string BackupRefusal(string folder, string backupDir)
        {
            foreach (var path in new[] { Path.Combine(folder, Constants.BackupFolder), backupDir })
            {
                var dir = new DirectoryInfo(path);
                if (dir.Exists && IsLink(dir))
                    return "The backup folder " + path + " is a link to another folder. Remove it and try again.";
            }
            return null;
        }

        private static bool IsLink(DirectoryInfo dir) => (dir.Attributes & FileAttributes.ReparsePoint) != 0;

        // Puts the downloaded files in the folder, the ones they replace copied to backupDir first. An archive unpacks over
        // the folder (files it does not hold stay, and a top folder keepTopFolders names stays); a single program replaces the old one.
        // Returns the relative paths written.
        public static IReadOnlyList<string> ApplyFiles(PortInstaller installer, DownloadKind kind, string downloaded, string folder, string oldProgram, string backupDir,
            ICollection<string> keepTopFolders = null)
        {
            var refusal = BackupRefusal(folder, backupDir);
            if (refusal != null) throw new InvalidOperationException(refusal);
            if (kind == DownloadKind.Archive) return ArchiveExtractor.ExtractOver(downloaded, folder, backupDir, keepTopFolders);

            var name = Path.GetFileName(downloaded);
            var relative = string.IsNullOrWhiteSpace(oldProgram) ? null
                : InstallPaths.RelativeInside(folder, Path.Combine(folder, oldProgram));
            string backup = null;
            var made = false;
            if (relative != null && File.Exists(Path.Combine(folder, relative)))
            {
                backup = Path.Combine(backupDir, relative);
                // an earlier failed update may have saved the original already
                if (!File.Exists(backup))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(Path.Combine(folder, relative), backup);
                    made = true;
                }
            }
            try { installer.PlaceSingleProgram(downloaded, folder, name); }
            catch
            {
                // the old program comes back when the new one was to replace it; a copy that cannot be put back stays
                if (backup != null && string.Equals(relative, name, StringComparison.OrdinalIgnoreCase))
                    try
                    {
                        File.Copy(backup, Path.Combine(folder, relative), true);
                        if (made) File.Delete(backup);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                throw;
            }
            return new[] { name };
        }
    }
}
