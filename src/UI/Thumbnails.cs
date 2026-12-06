using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Windows.Media.Imaging;
using Newtonsoft.Json;
using RecompNite.Catalog;
using RecompNite.Common;
using RecompNite.Curated;
using RecompNite.Library;
using RecompNite.Net;

namespace RecompNite.UI
{
    // Tile covers kept on disk at tile size rather than as downloaded: about a fifth of the bytes. Looked up by link in
    // the player's cache, then among those shipped in the add-on for the curated games.
    public class Thumbnails
    {
        // Tuning: at least twice the tile's cover, sharp on a 200% screen; fixed, so a tile size change keeps the cache
        // and the bundled thumbnails. Quality 85 is the usual point past which JPEG grows much faster than it looks better
        public const int Width = 336;
        public const int Height = 504;
        private const int Quality = 85;

        private readonly string _dir;
        private readonly string _bundledDir;

        public Thumbnails(string dir, string bundledDir)
        {
            _dir = dir;
            _bundledDir = bundledDir;
        }

        // a hashed link's thumbnail is marked so trimming keeps it longest
        public static string FileName(string url) => ImageCachePlan.Key(url, true) + ".jpg";

        // the image scaled down to cover Width x Height, as JPEG; null when it cannot be read safely
        public static byte[] Make(byte[] source)
        {
            var image = SafeImage.Read(source, Width, Height);
            if (image == null) return null;
            var encoder = new JpegBitmapEncoder { QualityLevel = Quality };
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                return stream.ToArray();
            }
        }

        // the thumbnail for url from the cache, else the add-on's; null when neither has it
        public byte[] Find(string url)
        {
            var name = FileName(url);
            var cached = Path.Combine(_dir, name);
            try
            {
                if (File.Exists(cached))
                {
                    ImageCachePlan.Touch(cached);
                    return File.ReadAllBytes(cached);
                }
                var bundled = _bundledDir == null ? null : Path.Combine(_bundledDir, name);
                return bundled != null && File.Exists(bundled) ? File.ReadAllBytes(bundled) : null;
            }
            // being trimmed or written this moment: downloaded again
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }
        }

        public void Save(string url, byte[] thumbnail)
        {
            try
            {
                Directory.CreateDirectory(_dir);
                AtomicFile.WriteAllBytes(Path.Combine(_dir, FileName(url)), thumbnail);
            }
            // a full or read-only disk: the tile still shows, and is downloaded again next time
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        public void Trim(long maxBytes) => ImageCachePlan.TrimFolder(_dir, maxBytes);

        // For packaging: the curated games' thumbnails, from the catalog snapshot and curated list in catalogDir, into
        // outDir; files already there are reused (offline packaging), files no longer wanted go. Returns the files kept.
        public static IReadOnlyList<string> BundleCurated(string catalogDir, string outDir, string userAgent)
        {
            var catalog = CatalogParser.Parse(File.ReadAllText(Path.Combine(catalogDir, Constants.BundledCatalogFile)));
            var curated = JsonConvert.DeserializeObject<CuratedList>(File.ReadAllText(Path.Combine(catalogDir, Constants.BundledCuratedFile)));
            Directory.CreateDirectory(outDir);
            var fetcher = new ImageFetcher(outDir, new HttpClientHandler(), userAgent);
            var kept = new List<string>();
            foreach (var entry in LibraryBuilder.Build(catalog, curated, true).Where(e => e.IsCurated))
            {
                var project = entry.Projects.First(p => p.Id == entry.DefaultProjectId);
                // the links a tile asks for, in its order; the first that makes a thumbnail is the one it will find
                foreach (var url in new[] { GameMetadataMapper.CoverUrl(entry, project), GameMetadataMapper.IconUrl(entry, project) }.Where(u => u != null))
                {
                    var path = Path.Combine(outDir, FileName(url));
                    if (!File.Exists(path))
                    {
                        byte[] thumbnail;
                        try { thumbnail = Make(fetcher.FetchAsync(url, CancellationToken.None, false).GetAwaiter().GetResult()); }
                        catch (Exception ex) when (!(ex is OutOfMemoryException)) { thumbnail = null; }
                        if (thumbnail == null) continue;
                        File.WriteAllBytes(path, thumbnail);
                    }
                    kept.Add(Path.GetFileName(path));
                    break;
                }
            }
            foreach (var stale in Directory.GetFiles(outDir).Where(f => !kept.Contains(Path.GetFileName(f)))) File.Delete(stale);
            return kept;
        }
    }
}
