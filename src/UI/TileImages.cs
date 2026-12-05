using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using RecompNite.Net;

namespace RecompNite.UI
{
    // The Recomps view's pictures, decoded off the UI thread at the size shown and kept in memory for the tiles seen most
    // recently. Tile covers come from a thumbnail cache, the add-on's curated thumbnails or Playnite's own copy before
    // anything is downloaded; the panel's large picture is downloaded whole, on demand.
    public class TileImages
    {
        // Tuning
        // enough to fill a screen of tiles quickly, polite to the image host
        private const int MaxDownloads = 6;
        // a cover decoded at tile size is 170 KB, 380 KB at 150%: up to about 60 MB, several screens of scrolling
        private const int MemoryItems = 150;
        // thumbnails are about 30 KB, so a full catalog's fit many times over; a safety valve, not a working limit
        private const long ThumbnailBytes = 300L * 1024 * 1024;
        // the panel's pictures and the icons being badged, at full size
        private const long DownloadBytes = 100L * 1024 * 1024;
        // Playnite's copy of a cover is read whole; a larger file is not a cover worth decoding
        private const long MaxLocalFileBytes = 16L * 1024 * 1024;

        private readonly ImageFetcher _fetcher;
        private readonly Thumbnails _thumbnails;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(MaxDownloads);
        private readonly object _lock = new object();
        private readonly LinkedList<KeyValuePair<string, ImageSource>> _recent = new LinkedList<KeyValuePair<string, ImageSource>>();
        private readonly Dictionary<string, LinkedListNode<KeyValuePair<string, ImageSource>>> _byKey =
            new Dictionary<string, LinkedListNode<KeyValuePair<string, ImageSource>>>();

        public TileImages(ImageFetcher fetcher, Thumbnails thumbnails)
        {
            _fetcher = fetcher;
            _thumbnails = thumbnails;
        }

        // A tile's cover: the first of urls with a thumbnail on disk or in the add-on, else Playnite's copy (libraryFile,
        // a full path or null), else the first of urls that downloads, kept as a thumbnail. Null when none can be read,
        // or when wanted turns false while waiting for a download slot (a tile scrolled away costs nothing).
        public async Task<ImageSource> CoverAsync(IReadOnlyList<string> urls, string libraryFile, int width, int height, Func<bool> wanted)
        {
            var key = width + "x" + height + " " + string.Join(" ", urls) + " " + libraryFile;
            var known = Recall(key);
            if (known != null) return known;

            var image = await Task.Run(() =>
            {
                foreach (var url in urls)
                {
                    if (string.IsNullOrEmpty(url)) continue;
                    var found = SafeImage.Read(_thumbnails.Find(url), width, height);
                    if (found != null) return found;
                }
                return SafeImage.Read(ReadLocal(libraryFile), width, height);
            }).ConfigureAwait(false);

            if (image == null)
            {
                await _gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    foreach (var url in urls)
                    {
                        if (string.IsNullOrEmpty(url)) continue;
                        if (!wanted()) return null;
                        byte[] bytes;
                        try { bytes = await _fetcher.FetchAsync(url, CancellationToken.None, false).ConfigureAwait(false); }
                        // offline, a timeout or a server error: the next url, and this one again when the tile shows next time
                        catch (Exception) { continue; }
                        var thumbnail = Thumbnails.Make(bytes);
                        if (thumbnail == null) continue;
                        _thumbnails.Save(url, thumbnail);
                        image = SafeImage.Read(thumbnail, width, height);
                        if (image != null) break;
                    }
                }
                finally
                {
                    _gate.Release();
                }
            }
            if (image != null) Remember(key, image);
            return image;
        }

        // A picture in the panel: the first of urls that can be read (and is at least minWidth wide), full size through
        // the download cache
        public async Task<ImageSource> GetAsync(IEnumerable<string> urls, int width, int height, Func<bool> wanted, int minWidth = 0)
        {
            foreach (var url in urls)
            {
                if (string.IsNullOrEmpty(url)) continue;
                var key = width + "x" + height + " " + url;
                var known = Recall(key);
                if (known != null) return known;

                await _gate.WaitAsync().ConfigureAwait(false);
                ImageSource image;
                try
                {
                    if (!wanted()) return null;
                    byte[] bytes;
                    try { bytes = await _fetcher.FetchAsync(url, CancellationToken.None).ConfigureAwait(false); }
                    catch (Exception) { continue; }
                    image = SafeImage.Read(bytes, width, height, minWidth);
                }
                finally
                {
                    _gate.Release();
                }
                if (image == null) continue;
                Remember(key, image);
                return image;
            }
            return null;
        }

        public void Clear()
        {
            lock (_lock)
            {
                _recent.Clear();
                _byKey.Clear();
            }
        }

        // the disk caches kept to their sizes; does file work, so off the UI thread
        public void TrimDisk()
        {
            try
            {
                _thumbnails.Trim(ThumbnailBytes);
                _fetcher.Trim(DownloadBytes);
            }
            // a folder is busy or gone: trimmed next time
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        private static byte[] ReadLocal(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return null;
                var file = new FileInfo(path);
                return file.Exists && file.Length <= MaxLocalFileBytes ? File.ReadAllBytes(path) : null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                return null;
            }
        }

        private ImageSource Recall(string key)
        {
            lock (_lock)
            {
                if (!_byKey.TryGetValue(key, out var node)) return null;
                _recent.Remove(node);
                _recent.AddFirst(node);
                return node.Value.Value;
            }
        }

        private void Remember(string key, ImageSource image)
        {
            lock (_lock)
            {
                if (_byKey.ContainsKey(key)) return;
                _byKey[key] = _recent.AddFirst(new KeyValuePair<string, ImageSource>(key, image));
                while (_recent.Count > MemoryItems)
                {
                    _byKey.Remove(_recent.Last.Value.Key);
                    _recent.RemoveLast();
                }
            }
        }
    }
}
