using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace RecompNite.Install
{
    public class UnsafeArchiveException : Exception
    {
        public UnsafeArchiveException(string message) : base(message) { }
    }

    public class EncryptedArchiveException : Exception
    {
        public EncryptedArchiveException() : base("This download is password protected, so it cannot be unpacked.") { }
    }

    public static class ArchiveExtractor
    {
        // Tuning
        // recomp ports are a few GB; the cap stops a decompression bomb from filling the disk
        private const long MaxExtractedBytes = 64L * 1024 * 1024 * 1024;
        private const string MacMetadataFolder = "__MACOSX";

        private class Item
        {
            public string Key;
            public bool IsEncrypted;
            public string[] Segments;
            public string Relative;
            public string Target;
        }

        // The archive is untrusted: every entry is checked before anything is written. Files already in
        // the folder but not in the archive are left alone; files about to be overwritten are copied to
        // overwriteBackupDir first (when given, and never over a backup that is already there). If the
        // unpack fails part way, files it created are removed and files it backed up are put back.
        // A single top folder is flattened unless keepTopFolders names it (case ignored). Returns the relative paths written.
        public static IReadOnlyList<string> ExtractOver(string archivePath, string folder, string overwriteBackupDir, ICollection<string> keepTopFolders = null)
        {
            var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var writer = new EntryWriter(overwriteBackupDir);
            var backupRoot = overwriteBackupDir == null ? null
                : Path.GetFullPath(overwriteBackupDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            try
            {
                Extract(archivePath, root, backupRoot, keepTopFolders, writer);
                return writer.Written;
            }
            catch
            {
                writer.Rollback();
                throw;
            }
        }

        private static void Extract(string archivePath, string root, string backupRoot, ICollection<string> keep, EntryWriter writer)
        {
            IArchive archive = null;
            // tar.xz and tar.bz2 are not recognised as archives at all; they are read as a stream below
            try { archive = ArchiveFactory.Open(archivePath); }
            catch (InvalidOperationException) { }

            using (archive)
            {
                var asArchive = archive != null && (archive.Type == ArchiveType.Zip || archive.Type == ArchiveType.SevenZip || archive.Type == ArchiveType.Rar);
                List<Item> plan;
                Func<IReader> open;
                if (asArchive)
                {
                    var entries = archive.Entries.Where(IsFile).ToList();
                    plan = Plan(root, backupRoot, keep, entries.Cast<IEntry>().ToList());
                    if (archive.Type == ArchiveType.Zip || (archive.Type == ArchiveType.Rar && !archive.IsSolid))
                    {
                        for (int i = 0; i < plan.Count; i++)
                            if (plan[i].Segments.Length > 0)
                                using (var input = entries[i].OpenEntryStream()) writer.Write(plan[i], input);
                        return;
                    }
                    // 7z and solid rar cost a re-read per entry when opened one at a time, so they are read in order (and ExtractAllEntries refuses anything else)
                    open = archive.ExtractAllEntries;
                }
                else
                {
                    using (var reader = ReaderFactory.Open(archivePath))
                    {
                        var entries = new List<IEntry>();
                        while (reader.MoveToNextEntry()) if (IsFile(reader.Entry)) entries.Add(reader.Entry);
                        plan = Plan(root, backupRoot, keep, entries);
                    }
                    open = () => ReaderFactory.Open(archivePath);
                }

                // second pass: the first only listed the entries, and nothing is written until all of them passed
                using (var reader = open())
                {
                    var next = 0;
                    while (reader.MoveToNextEntry())
                    {
                        if (!IsFile(reader.Entry)) continue;
                        var item = plan[next++];
                        if (reader.Entry.Key != item.Key)
                            throw new UnsafeArchiveException("The download changed while it was being unpacked.");
                        if (item.Segments.Length > 0)
                            using (var input = reader.OpenEntryStream()) writer.Write(item, input);
                    }
                }
            }
        }

        // symlinks and hard links are never created
        private static bool IsFile(IEntry e) => !e.IsDirectory && string.IsNullOrEmpty(e.LinkTarget);

        private static List<Item> Plan(string root, string backupRoot, ICollection<string> keep, List<IEntry> entries)
        {
            var items = entries.Select(e => new Item { Key = e.Key, IsEncrypted = e.IsEncrypted, Segments = Split(e.Key) }).ToList();
            if (items.Any(i => i.IsEncrypted)) throw new EncryptedArchiveException();

            // Mac zips carry a __MACOSX shadow tree; it is dropped so it cannot stop the real folder being flattened
            foreach (var i in items)
                if (i.Segments.Length > 0 && string.Equals(i.Segments[0], MacMetadataFolder, StringComparison.OrdinalIgnoreCase))
                    i.Segments = new string[0];

            var named = items.Where(i => i.Segments.Length > 0).ToList();
            // flatten only when everything sits under one folder; a root file, or a catalog path through that folder, means the layout is deliberate
            var top = named.Count > 0 ? named[0].Segments[0] : null;
            var strip = top != null && named.All(i => i.Segments.Length > 1 && i.Segments[0] == top)
                && !(keep ?? new string[0]).Contains(top, StringComparer.OrdinalIgnoreCase) ? 1 : 0;
            foreach (var i in named)
            {
                i.Target = ResolveInside(root, string.Join(Path.DirectorySeparatorChar.ToString(), i.Segments.Skip(strip)), i.Key);
                // taken from the resolved path, so the list, the duplicate check and the backup path match what lands on disk
                i.Relative = i.Target.Substring(root.Length);
                // the backup folder may sit inside the install folder; an entry must not be able to pre-fill it
                if (backupRoot != null && i.Target.StartsWith(backupRoot, StringComparison.OrdinalIgnoreCase))
                    throw new UnsafeArchiveException("The download holds a file inside the backup folder: " + i.Key);
            }
            return items;
        }

        private static string[] Split(string entryKey)
        {
            var key = (entryKey ?? "").Replace('\\', '/');
            // ':' covers drive letters and NTFS alternate streams
            if (key.StartsWith("/") || key.Contains(":"))
                throw new UnsafeArchiveException("The download holds a file with an unsafe path: " + entryKey);
            var segments = key.Split('/').Where(s => s.Length > 0 && s != ".").ToArray();
            // Windows drops trailing dots and spaces, so "..", "... " and ".. " can all name a folder the checks never saw
            if (segments.Any(s => s.EndsWith(".") || s.EndsWith(" ")))
                throw new UnsafeArchiveException("The download holds a file with an unsafe path: " + entryKey);
            return segments;
        }

        // the full-path check is the real guard; the segment checks above only give a clearer message
        private static string ResolveInside(string root, string relative, string key)
        {
            string target;
            try { target = Path.GetFullPath(Path.Combine(root, relative)); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                throw new UnsafeArchiveException("The download holds a file with an unusable path: " + key);
            }
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase) || target.Length == root.Length)
                throw new UnsafeArchiveException("The download holds a file with an unsafe path: " + key);
            return target;
        }

        private class EntryWriter
        {
            private readonly string _backupDir;
            private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly List<string> _created = new List<string>();
            // target -> the backup this run made of it
            private readonly List<KeyValuePair<string, string>> _backedUp = new List<KeyValuePair<string, string>>();
            private readonly byte[] _buffer = new byte[81920];
            private long _total;

            public List<string> Written { get; } = new List<string>();

            public EntryWriter(string backupDir) { _backupDir = backupDir; }

            public void Write(Item item, Stream input)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(item.Target));
                var existed = File.Exists(item.Target);
                // a name repeated in the archive must not overwrite the backup of the original with its own first copy
                if (existed && _backupDir != null && !_seen.Contains(item.Relative))
                {
                    var backup = Path.Combine(_backupDir, item.Relative);
                    // an earlier failed update may already have saved the original here; the file now in place may be a half-updated one
                    if (!File.Exists(backup))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(backup));
                        File.Copy(item.Target, backup);
                        _backedUp.Add(new KeyValuePair<string, string>(item.Target, backup));
                    }
                }

                // written beside the target and swapped in, so a failed unpack never leaves a half-written file
                var part = item.Target + ".part";
                try
                {
                    using (var output = File.Create(part))
                    {
                        int n;
                        while ((n = input.Read(_buffer, 0, _buffer.Length)) > 0)
                        {
                            _total += n;
                            if (_total > MaxExtractedBytes)
                                throw new UnsafeArchiveException("The download unpacks to far more data than a port should hold.");
                            output.Write(_buffer, 0, n);
                        }
                    }
                    if (existed) File.Delete(item.Target);
                    File.Move(part, item.Target);
                }
                catch
                {
                    try { File.Delete(part); } catch (IOException) { }
                    throw;
                }

                if (_seen.Add(item.Relative))
                {
                    Written.Add(item.Relative);
                    if (!existed) _created.Add(item.Target);
                }
            }

            // best effort: the original error is the one worth reporting
            public void Rollback()
            {
                foreach (var target in _created)
                    try { File.Delete(target); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                // a restored file's backup is removed, or the next attempt would find it and skip saving the original again
                foreach (var pair in _backedUp)
                    try { File.Copy(pair.Value, pair.Key, true); File.Delete(pair.Value); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }
        }
    }
}
