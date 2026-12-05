using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using RecompNite.Net;

namespace RecompNite.UI
{
    // The Recomps view's pictures: downloaded through the shared image cache, decoded off the UI thread at the size
    // shown, and kept in memory for the tiles seen most recently.
    public class TileImages
    {
        // Tuning
        // enough to fill a screen of tiles quickly, polite to the image host
        private const int MaxDownloads = 6;
        // a cover decoded at tile size is about 200 KB, so this holds about 60 MB, several screens of scrolling
        private const int MemoryItems = 300;
        // a full catalog's covers are about 250 MB; the oldest downloads go beyond this
        private const long DiskBytes = 200L * 1024 * 1024;

        private readonly ImageFetcher _fetcher;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(MaxDownloads);
        private readonly object _lock = new object();
        private readonly LinkedList<KeyValuePair<string, ImageSource>> _recent = new LinkedList<KeyValuePair<string, ImageSource>>();
        private readonly Dictionary<string, LinkedListNode<KeyValuePair<string, ImageSource>>> _byKey =
            new Dictionary<string, LinkedListNode<KeyValuePair<string, ImageSource>>>();

        public TileImages(ImageFetcher fetcher)
        {
            _fetcher = fetcher;
        }

        // The first of urls that can be read, decoded to cover width x height; null when none can, or when wanted turns
        // false while waiting for a download slot (a tile scrolled away costs nothing).
        public async Task<ImageSource> GetAsync(IEnumerable<string> urls, int width, int height, Func<bool> wanted)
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
                    // offline, a timeout or a server error: the next url, and this one again when the tile shows next time
                    catch (Exception) { continue; }
                    image = SafeImage.Read(bytes, width, height);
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

        // the disk cache kept to its size; does file work, so off the UI thread
        public void TrimDisk()
        {
            try { _fetcher.Trim(DiskBytes); }
            // the folder is busy or gone: trimmed next time
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException) { }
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
