using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Plugins;
using RecompNite.UI;

namespace RecompNite.Playnite
{
    // The "Recomps" item in the desktop sidebar: makes the view once, keeps it in step with Playnite's library, and lets
    // its pictures go while it is closed. Everything the view does goes through the BrowseHost.
    public class RecompsSidebar
    {
        // Tuning
        // a library update changes many games at once; the view refreshes once after they settle
        private static readonly TimeSpan RefreshDelay = TimeSpan.FromMilliseconds(400);

        private readonly IPlayniteAPI _api;
        private readonly Guid _pluginId;
        private readonly BrowseHost _host;
        private BrowseViewModel _vm;
        private BrowseView _view;
        private DispatcherTimer _refresh;
        private bool _open;

        public RecompsSidebar(IPlayniteAPI api, Guid pluginId, BrowseHost host)
        {
            _api = api;
            _pluginId = pluginId;
            _host = host;
        }

        public SidebarItem Item() => new SidebarItem
        {
            Title = "Recomps",
            Type = SiderbarItemType.View,
            Icon = Icon(),
            Opened = Open,
            Closed = Close
        };

        // the extension's icon.png, shipped beside the dll; loaded into memory so the file isn't held open
        private static FrameworkElement Icon()
        {
            var image = new Image { Width = 22, Height = 22 };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var path = Path.Combine(Path.GetDirectoryName(typeof(RecompsSidebar).Assembly.Location), "icon.png");
            if (!File.Exists(path)) return image;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path);
            bitmap.DecodePixelWidth = 64;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            image.Source = bitmap;
            return image;
        }

        private Control Open()
        {
            if (_view == null)
            {
                _vm = new BrowseViewModel(_host);
                _view = new BrowseView(_vm);
                _refresh = new DispatcherTimer(DispatcherPriority.Background, _view.Dispatcher) { Interval = RefreshDelay };
                _refresh.Tick += (s, e) =>
                {
                    _refresh.Stop();
                    if (_open) _vm.RefreshState();
                };
                // only RecompNite's games: a favorite or score set in Playnite's own editors shows here too
                _api.Database.Games.ItemUpdated += (s, e) =>
                {
                    if (e.UpdatedItems.Any(u => u.NewData?.PluginId == _pluginId)) LibraryChanged();
                };
                _api.Database.Games.ItemCollectionChanged += (s, e) =>
                {
                    if (e.AddedItems.Concat(e.RemovedItems).Any(g => g.PluginId == _pluginId)) LibraryChanged();
                };
            }
            else
            {
                // what changed while it was closed
                _vm.RefreshState();
            }
            _open = true;
            Task.Run(() => _host.Images.TrimDisk());
            return _view;
        }

        private void Close()
        {
            _open = false;
            _vm?.ReleaseImages();
        }

        // Playnite raises these from any thread
        private void LibraryChanged()
        {
            if (!_open) return;
            _view.Dispatcher.BeginInvoke(new Action(() =>
            {
                _refresh.Stop();
                _refresh.Start();
            }));
        }

        // the plugin has a new catalog; the view follows when it is open, or when it opens next
        public void CatalogChanged(BrowseCatalog catalog)
        {
            var view = _view;
            if (view == null) return;
            view.Dispatcher.BeginInvoke(new Action(() => _vm.SetCatalog(catalog)));
        }
    }
}
