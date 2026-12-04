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
        // overwriteBackupDir first (when given). Returns the relative paths written.
        public static IReadOnlyList<string> ExtractOver(string archivePath, string folder, string overwriteBackupDir)
        {
            var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var writer = new EntryWriter(overwriteBackupDir);

            using (var archive = ArchiveFactory.Open(archivePath))
            {
                // zip, 7z and rar open as archives; anything else (tar.gz, tar.xz...) opens as one compressed stream, so it is read as a stream
                if (archive.Type == ArchiveType.Zip || archive.Type == ArchiveType.SevenZip || archive.Type == ArchiveType.Rar)
                {
                    var entries = archive.Entries.Where(IsFile).ToList();
                    var items = Plan(root, entries.Cast<IEntry>().ToList());
                    for (int i = 0; i < items.Count; i++)
                        if (items[i].Segments.Length > 0)
                            using (var input = entries[i].OpenEntryStream()) writer.Write(items[i], input);
                    return writer.Written;
                }
            }

            List<Item> plan;
            using (var reader = ReaderFactory.Open(archivePath))
            {
                var entries = new List<IEntry>();
                while (reader.MoveToNextEntry()) if (IsFile(reader.Entry)) entries.Add(reader.Entry);
                plan = Plan(root, entries);
            }
            // second pass: the first only listed the entries, and nothing is written until all of them passed
            using (var reader = ReaderFactory.Open(archivePath))
            {
                var next = 0;
                while (reader.MoveToNextEntry())
                {
                    if (!IsFile(reader.Entry)) continue;
                    var item = plan[next++];
                    if (item.Segments.Length > 0)
                        using (var input = reader.OpenEntryStream()) writer.Write(item, input);
                }
            }
            return writer.Written;
        }

        // symlinks and hard links are never created
        private static bool IsFile(IEntry e) => !e.IsDirectory && string.IsNullOrEmpty(e.LinkTarget);

        private static List<Item> Plan(string root, List<IEntry> entries)
        {
            var items = entries.Select(e => new Item { Key = e.Key, IsEncrypted = e.IsEncrypted, Segments = Split(e.Key) }).ToList();
            if (items.Any(i => i.IsEncrypted)) throw new EncryptedArchiveException();

            var named = items.Where(i => i.Segments.Length > 0).ToList();
            // flatten only when everything sits under one folder; a root file means the layout is deliberate
            var strip = named.Count > 0 && named.All(i => i.Segments.Length > 1 && i.Segments[0] == named[0].Segments[0]) ? 1 : 0;
            foreach (var i in named)
            {
                i.Relative = string.Join(Path.DirectorySeparatorChar.ToString(), i.Segments.Skip(strip));
                i.Target = ResolveInside(root, i.Relative, i.Key);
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
            if (segments.Contains(".."))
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
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new UnsafeArchiveException("The download holds a file with an unsafe path: " + key);
            return target;
        }

        private class EntryWriter
        {
            private readonly string _backupDir;
            private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly byte[] _buffer = new byte[81920];
            private long _total;

            public List<string> Written { get; } = new List<string>();

            public EntryWriter(string backupDir) { _backupDir = backupDir; }

            public void Write(Item item, Stream input)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(item.Target));
                // a name repeated in the archive must not overwrite the backup of the original with its own first copy
                if (_backupDir != null && !_seen.Contains(item.Relative) && File.Exists(item.Target))
                {
                    var backup = Path.Combine(_backupDir, item.Relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(item.Target, backup, true);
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
                    if (File.Exists(item.Target)) File.Delete(item.Target);
                    File.Move(part, item.Target);
                }
                catch
                {
                    try { File.Delete(part); } catch (IOException) { }
                    throw;
                }

                if (_seen.Add(item.Relative)) Written.Add(item.Relative);
            }
        }
    }
}
