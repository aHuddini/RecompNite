using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using RecompNite.Install;

namespace RecompNite.Saves
{
    public class SaveBackup
    {
        // the folder name: yyyy-MM-dd_HHmmss, with _2, _3... when several land in one second
        public string Id { get; set; }
        public DateTime Created { get; set; }
        public long Bytes { get; set; }
    }

    // a reason a backup or restore did not happen, already worded for the player
    public class SaveBackupException : Exception
    {
        public SaveBackupException(string message) : base(message) { }
    }

    // Copies save files under <backupsRoot>\<appId>\<timestamp>\files, with map.json from each original path to its copy.
    // Which paths to copy comes from the caller, already checked by SaveLocator.
    public class SaveBackupService
    {
        // Tuning
        // saves are small: a file this big is not one
        private const long MaxFileBytes = 64L * 1024 * 1024;
        // saves are small: a total this big means a wrong pattern is copying a large tree
        private const long DefaultMaxTotalBytes = 1024L * 1024 * 1024;
        // enough to go back a few sessions without filling the disk
        private const int Keep = 10;
        // a backup being written lives in a temp sibling; one older than this was left by a crash
        private static readonly TimeSpan StaleTemp = TimeSpan.FromDays(1);

        private const string StampFormat = "yyyy-MM-dd_HHmmss";
        private const int StampLength = 17;
        private const string TempPrefix = ".tmp-";
        private const string FilesFolder = "files";
        private const string MapFile = "map.json";
        private static readonly Regex IdPattern = new Regex(@"^\d{4}-\d{2}-\d{2}_\d{6}(_\d+)?$");
        // one backup, restore or prune at a time per project, whichever service instance asks
        private static readonly ConcurrentDictionary<string, object> _locks = new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        private readonly string _root;
        private readonly Func<DateTime> _now;
        private readonly long _maxTotalBytes;
        private readonly IReadOnlyList<string> _bases;

        // bases: the folders a save path may sit directly inside (SaveLocator.Bases). A link below one of them is never
        // followed; the base and everything above it may be a link, as an install folder on a junction is legitimate.
        public SaveBackupService(string backupsRoot, Func<DateTime> now, IEnumerable<string> bases = null) : this(backupsRoot, now, DefaultMaxTotalBytes, bases) { }

        public SaveBackupService(string backupsRoot, Func<DateTime> now, long maxTotalBytes, IEnumerable<string> bases = null)
        {
            _root = backupsRoot;
            _now = now;
            _maxTotalBytes = maxTotalBytes;
            _bases = (bases ?? new string[0]).ToList();
        }

        // A renamed project's backups follow its new id. Nothing moves when an id cannot be a folder name, there is nothing
        // to move, or the new id has backups of its own; false then.
        public static bool MoveBackups(string backupsRoot, string fromId, string toId)
        {
            if (!InstallPaths.TryProjectFolder(backupsRoot, fromId, out var from) || !InstallPaths.TryProjectFolder(backupsRoot, toId, out var to)
                || !Directory.Exists(from) || Directory.Exists(to)) return false;
            lock (LockFor(from)) Directory.Move(from, to);
            return true;
        }

        // told about things that went wrong but did not stop the work
        public Action<string, Exception> Warn { get; set; }

        // returns once any backup or restore of the project that is running has finished
        public void WaitIdle(string appId)
        {
            lock (LockFor(AppFolder(appId))) { }
        }

        // null when there was nothing to copy; throws SaveBackupException when the saves are too large, leaving nothing behind
        public SaveBackup Backup(string appId, IReadOnlyList<string> resolvedPaths) => BackupCore(appId, resolvedPaths, null);

        // newest first
        public IReadOnlyList<SaveBackup> List(string appId)
        {
            if (!InstallPaths.TryProjectFolder(_root, appId, out var dir) || !Directory.Exists(dir)) return new List<SaveBackup>();
            return Ids(dir).Select(id => Describe(dir, id)).ToList();
        }

        // Backs up the current saves first, then writes back each file of the backup that lies inside the resolved paths.
        // map.json is writable by the user, so an entry is used only when both its original and its copy are where they should be.
        // Returns how many files were written.
        public int Restore(string appId, string backupId, IReadOnlyList<string> resolvedPaths)
        {
            var appDir = AppFolder(appId);
            lock (LockFor(appDir)) return RestoreLocked(appId, appDir, backupId, resolvedPaths);
        }

        private int RestoreLocked(string appId, string appDir, string backupId, IReadOnlyList<string> resolvedPaths)
        {
            if (backupId == null || !IdPattern.IsMatch(backupId) || !Directory.Exists(Path.Combine(appDir, backupId)))
                throw new SaveBackupException("That backup no longer exists.");
            var folder = Path.Combine(appDir, backupId);
            var files = Path.Combine(folder, FilesFolder);

            Dictionary<string, string> map;
            try { map = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(Path.Combine(folder, MapFile))); }
            catch (Exception ex) when (ex is JsonException || ex is IOException) { map = null; }
            if (map == null) throw new SaveBackupException("That backup is damaged and cannot be restored.");

            var work = new List<KeyValuePair<string, string>>();
            foreach (var entry in map)
            {
                var copy = CopyOf(files, entry.Value);
                var target = InstallPaths.Full(entry.Key);
                if (copy != null && target != null && SaveLocator.Covers(resolvedPaths, target) && !ThroughLink(target, resolvedPaths)) work.Add(new KeyValuePair<string, string>(copy, target));
            }

            BackupCore(appId, resolvedPaths, backupId);

            var written = 0;
            foreach (var item in work)
            {
                // looked at again at the last moment: a folder may have been swapped for a link since the list was made
                if (ThroughLink(item.Value, resolvedPaths)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(item.Value));
                if (File.Exists(item.Value)) File.SetAttributes(item.Value, FileAttributes.Normal);
                File.Copy(item.Key, item.Value, true);
                written++;
            }
            return written;
        }

        // keepId is never pruned: the backup being restored may be the oldest of ten
        private SaveBackup BackupCore(string appId, IReadOnlyList<string> resolvedPaths, string keepId)
        {
            var appDir = AppFolder(appId);
            lock (LockFor(appDir)) return BackupLocked(appDir, resolvedPaths, keepId);
        }

        private SaveBackup BackupLocked(string appDir, IReadOnlyList<string> resolvedPaths, string keepId)
        {
            var items = Collect(resolvedPaths);
            if (items.Count == 0) return null;

            Directory.CreateDirectory(appDir);
            var temp = Path.Combine(appDir, TempPrefix + Guid.NewGuid().ToString("N"));
            try
            {
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in items)
                {
                    var copy = Path.Combine(temp, FilesFolder, item.Relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(copy));
                    File.Copy(item.Path, copy);
                    map[item.Path] = item.Relative;
                }
                File.WriteAllText(Path.Combine(temp, MapFile), JsonConvert.SerializeObject(map, Formatting.Indented));

                var id = FreeId(appDir);
                Directory.Move(temp, Path.Combine(appDir, id));
                // the backup exists now; an old one that cannot be removed must not make it look failed
                try { Prune(appDir, keepId); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Warn?.Invoke("Could not remove an old save backup in " + appDir + ".", ex); }
                return new SaveBackup { Id = id, Created = Created(id), Bytes = items.Sum(i => i.Length) };
            }
            finally
            {
                if (Directory.Exists(temp)) FolderRemover.Delete(temp);
            }
        }

        private class Item
        {
            public string Path;
            public string Relative;
            public long Length;
        }

        // what to copy, before anything is: so a too-large set aborts with no partial folder
        private List<Item> Collect(IReadOnlyList<string> resolvedPaths)
        {
            var items = new List<Item>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;

            void Add(FileInfo file, string relative)
            {
                if (IsLink(file.Attributes) || file.Length > MaxFileBytes || IsCache(file.FullName) || !seen.Add(file.FullName)) return;
                total += file.Length;
                if (total > _maxTotalBytes) throw new SaveBackupException("The saves are too large to back up (over 1 GB), so nothing was copied. The save location may be wrong.");
                items.Add(new Item { Path = file.FullName, Relative = relative, Length = file.Length });
            }

            // links are skipped, so a junction in a save folder cannot pull in a tree from elsewhere
            void Walk(DirectoryInfo dir, string relative)
            {
                if (IsLink(dir.Attributes) || IsCache(dir.FullName)) return;
                foreach (var file in dir.GetFiles()) Add(file, Path.Combine(relative, file.Name));
                foreach (var sub in dir.GetDirectories()) Walk(sub, Path.Combine(relative, sub.Name));
            }

            var index = 0;
            foreach (var root in (resolvedPaths ?? new string[0]).SelectMany(SaveLocator.Expand))
            {
                // each root gets its own numbered folder, so two roots can never collide
                var slot = (index++).ToString(CultureInfo.InvariantCulture);
                if (ThroughLink(root, resolvedPaths)) continue;
                if (Directory.Exists(root)) Walk(new DirectoryInfo(root), slot);
                else if (File.Exists(root)) Add(new FileInfo(root), Path.Combine(slot, Path.GetFileName(root)));
            }
            return items;
        }

        // true when the path, or any folder above it that exists, is a link, from the base the path sits in downwards;
        // a path in no base (a folder the player picked) is checked from the folder holding its resolved path
        private bool ThroughLink(string path, IEnumerable<string> resolved)
        {
            var anchor = _bases.Where(b => InstallPaths.RelativeInside(b, path) != null).OrderByDescending(b => b.Length).FirstOrDefault();
            if (anchor == null)
            {
                var spec = resolved.FirstOrDefault(r => SaveLocator.Covers(new[] { r }, path));
                anchor = spec == null ? null : Path.GetDirectoryName(spec.TrimEnd(Path.DirectorySeparatorChar));
            }
            if (anchor == null) return true;

            for (var p = path.TrimEnd(Path.DirectorySeparatorChar); p != null && InstallPaths.RelativeInside(anchor, p) != null; p = Path.GetDirectoryName(p))
                if ((File.Exists(p) || Directory.Exists(p)) && IsLink(File.GetAttributes(p))) return true;
            return false;
        }

        private static object LockFor(string appDir) => _locks.GetOrAdd(appDir, _ => new object());

        // the "recompdata\cache" folder holds what the port can rebuild
        private static bool IsCache(string path)
        {
            var parts = path.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i + 1 < parts.Length; i++)
                if (string.Equals(parts[i], "recompdata", StringComparison.OrdinalIgnoreCase) && string.Equals(parts[i + 1], "cache", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsLink(FileAttributes a) => (a & FileAttributes.ReparsePoint) != 0;

        // the copy inside the backup's files folder, or null when the map names anything else
        private static string CopyOf(string filesFolder, string relative)
        {
            if (string.IsNullOrEmpty(relative)) return null;
            try
            {
                var copy = Path.Combine(filesFolder, relative);
                if (InstallPaths.RelativeInside(filesFolder, copy) == null || !File.Exists(copy) || IsLink(File.GetAttributes(copy))) return null;
                return Path.GetFullPath(copy);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return null;
            }
        }

        // <backupsRoot>\<appId>, where the id is checked as a project folder name is
        private string AppFolder(string appId)
        {
            if (!InstallPaths.TryProjectFolder(_root, appId, out var dir)) throw new ArgumentException("Not a usable project id: " + appId, nameof(appId));
            return dir;
        }

        private string FreeId(string appDir)
        {
            var stamp = _now().ToString(StampFormat, CultureInfo.InvariantCulture);
            var id = stamp;
            for (var n = 2; Directory.Exists(Path.Combine(appDir, id)); n++) id = stamp + "_" + n.ToString(CultureInfo.InvariantCulture);
            return id;
        }

        private static IEnumerable<string> Ids(string appDir) =>
            Directory.GetDirectories(appDir).Select(Path.GetFileName).Where(n => IdPattern.IsMatch(n))
                .OrderByDescending(Created).ThenByDescending(n => n.Length).ThenByDescending(n => n, StringComparer.Ordinal);

        private static DateTime Created(string id) =>
            DateTime.ParseExact(id.Substring(0, StampLength), StampFormat, CultureInfo.InvariantCulture);

        private static SaveBackup Describe(string appDir, string id)
        {
            var files = Path.Combine(appDir, id, FilesFolder);
            var bytes = Directory.Exists(files) ? new DirectoryInfo(files).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
            return new SaveBackup { Id = id, Created = Created(id), Bytes = bytes };
        }

        private static void Prune(string appDir, string keepId)
        {
            foreach (var id in Ids(appDir).Skip(Keep).Where(id => id != keepId).ToList()) FolderRemover.Delete(Path.Combine(appDir, id));
            foreach (var stale in Directory.GetDirectories(appDir, TempPrefix + "*").Where(d => DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d) > StaleTemp))
                FolderRemover.Delete(stale);
        }
    }
}
