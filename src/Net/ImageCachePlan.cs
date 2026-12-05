using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RecompNite.Net
{
    // one file in a picture cache
    public struct CachedImage
    {
        public string Path;
        public long Bytes;
        public DateTime LastUsed;
        public bool Immutable;
    }

    // Which cached pictures stay. A catalog image whose file name carries a content hash
    // (pc-skproject-cover-89d841c7.jpg) never changes at that address: its copy is never checked again, and goes last.
    public static class ImageCachePlan
    {
        private static readonly Regex HashedName = new Regex(@"[-_.][0-9a-f]{8,}\.(jpe?g|png|webp|gif)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static bool Immutable(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && HashedName.IsMatch(uri.AbsolutePath);

        // marks a cached file as taken from a hashed address
        public const string ImmutableMark = ".i";

        // the cache's file name for a link; with the mark when the address is hashed
        public static string Key(string url, bool markImmutable = false)
        {
            using (var sha = SHA1.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(url)).Select(b => b.ToString("x2")))
                       + (markImmutable && Immutable(url) ? ImmutableMark : "");
        }

        // a read counts as a use; Windows may not record it on its own
        public static void Touch(string path)
        {
            try { File.SetLastAccessTimeUtc(path, DateTime.UtcNow); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        // keeps a cache folder within maxBytes; files it cannot delete now go next time
        public static void TrimFolder(string dir, long maxBytes)
        {
            if (!Directory.Exists(dir)) return;
            var files = new DirectoryInfo(dir).GetFiles().Select(f => new CachedImage
            {
                Path = f.FullName, Bytes = f.Length,
                LastUsed = f.LastAccessTimeUtc > f.LastWriteTimeUtc ? f.LastAccessTimeUtc : f.LastWriteTimeUtc,
                Immutable = System.IO.Path.GetFileNameWithoutExtension(f.Name).EndsWith(ImmutableMark, StringComparison.Ordinal)
            });
            foreach (var path in Trim(files, maxBytes))
            {
                try { File.Delete(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // the files to delete so the rest fit in maxBytes: least recently used first, and pictures at changeable
        // addresses before hashed ones, which go only when the cache is still over its cap without them
        public static IReadOnlyList<string> Trim(IEnumerable<CachedImage> files, long maxBytes)
        {
            var all = files.ToList();
            var total = all.Sum(f => f.Bytes);
            var gone = new List<string>();
            foreach (var f in all.OrderBy(f => f.Immutable).ThenBy(f => f.LastUsed))
            {
                if (total <= maxBytes) break;
                gone.Add(f.Path);
                total -= f.Bytes;
            }
            return gone;
        }
    }
}
