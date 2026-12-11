using System;
using System.IO;
using System.Threading;

namespace RecompNite.Install
{
    // calls back once a file has been quiet for a moment after it changed; watches nothing when its folder does not exist
    public sealed class QuietFileWatch : IDisposable
    {
        // Tuning
        // a save can come as several writes, or a write and a rename: one call after the last
        private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(5);

        private readonly FileSystemWatcher _watcher;
        private readonly Timer _timer;

        // `changed` runs on a timer thread and must not throw
        public QuietFileWatch(string path, Action changed)
        {
            var folder = Path.GetDirectoryName(path);
            if (!Directory.Exists(folder)) return;
            _timer = new Timer(_ => changed());
            _watcher = new FileSystemWatcher(folder, Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
            };
            _watcher.Changed += (s, e) => Poke();
            _watcher.Created += (s, e) => Poke();
            _watcher.Renamed += (s, e) => Poke();
            _watcher.EnableRaisingEvents = true;
        }

        private void Poke()
        {
            try { _timer.Change(Quiet, Timeout.InfiniteTimeSpan); }
            catch (ObjectDisposedException) { }
        }

        public void Dispose()
        {
            _watcher?.Dispose();
            _timer?.Dispose();
        }
    }
}
