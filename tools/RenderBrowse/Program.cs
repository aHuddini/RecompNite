using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Newtonsoft.Json;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Install;
using RecompNite.Library;
using RecompNite.Net;
using RecompNite.UI;

namespace RenderBrowse
{
    // Builds the Recomps view from the repo's catalog snapshot with a made-up library state and writes <prefix>-default,
    // -strips (In library: the platforms' case-top strips on the covers), -swiped (a touchpad swipe sent to the window), -search, -showall, -platform, -details(-zelda) (About tab),
    // -manage (an installed game's Manage menu open), -nomatch (a search that finds nothing), -new (the New filter), -recent (the Recently updated shelf, the clock fixed a few hours after the snapshot's newest release), -shelves (Updates for
    // your games with Recently updated below it), -port-many, -added (the same panel once in the library), -favorited (♥ and four stars on a game not in the library),
    // -favorites (the Favorites filter), -history (Port tab: the port's release data and update history), -norelease (a
    // port with neither), -port-single, -shot, -narrow (1000x800 at 150%), -narrow-details, -narrow-port (its Port tab scrolled down), -about-lower and
    // -port-lower (the About and Port tabs scrolled down)
    // and -wrap (760 wide) .png. Covers and README screenshots download; offline the tiles stay plain.
    // dotnet run -c Release --project tools/RenderBrowse -- [output folder, default scripts/out] [prefix, default sidebar]
    public static class Program
    {
        private const int Width = 1400, Height = 900, NarrowWidth = 1000, NarrowHeight = 800;
        private static readonly TimeSpan ImageWait = TimeSpan.FromSeconds(45);

        [STAThread]
        public static int Main(string[] args)
        {
            var root = FindRepoRoot();
            var output = args.Length > 0 ? args[0] : Path.Combine(root, "scripts", "out");
            var prefix = args.Length > 1 ? args[1] : "sidebar";
            Directory.CreateDirectory(output);

            var catalog = CatalogParser.Parse(File.ReadAllText(Path.Combine(root, "catalog", "pc-catalog.json")));
            var curated = JsonConvert.DeserializeObject<CuratedList>(File.ReadAllText(Path.Combine(root, "catalog", "curated.json")));
            CommunityPorts.Merge(catalog, curated.Community);
            var haven = Path.Combine(root, "catalog", "recomps.js");
            if (File.Exists(haven)) RecompHaven.Attach(catalog, RecompHaven.Parse(File.ReadAllText(haven)));
            var entries = LibraryBuilder.Build(catalog, curated, true);
            Console.WriteLine(entries.Count + " games");

            // made up: the first curated game installed with an update out, a favorite scored 73 (4 stars), the second
            // installed too (two installed games share one row), the third not in the library
            var ordered = Browse.Order(entries);
            var library = new Dictionary<string, LibraryGame>
            {
                [ordered[0].GameId] = new LibraryGame { Id = Guid.NewGuid(), Installed = true, Favorite = true, Score = 73 },
                [ordered[1].GameId] = new LibraryGame { Id = Guid.NewGuid(), Installed = true }
            };
            // and one game each from other platforms with case-top strips, for -strips
            foreach (var origin in new[] { "x360", "ps3", "ps4", "switch" })
                library[ordered.First(e => e.Origin == origin && !library.ContainsKey(e.GameId)).GameId] = new LibraryGame { Id = Guid.NewGuid() };
            var installed = ordered[0].Projects.First(p => p.Id == ordered[0].DefaultProjectId);
            var second = ordered[1].Projects.First(p => p.Id == ordered[1].DefaultProjectId);
            var records = new Dictionary<string, InstallRecord>
            {
                [installed.Id] = new InstallRecord { AppId = installed.Id, Tag = "v0.9", Folder = @"C:\Ports\x", Checked = true },
                [second.Id] = new InstallRecord { AppId = second.Id, Tag = "v1.0", Folder = @"C:\Ports\y", Checked = true }
            };

            var cache = Path.Combine(Path.GetTempPath(), "recompnite-render-cache");
            var readmes = new CachedFetcher(Path.Combine(cache, "readmes"), new HttpClientHandler(), () => DateTime.UtcNow, "RecompNite/render");
            var github = new ReleasesClient(readmes, readmes);
            // repos made up to have no releases, for -norelease
            var bare = new HashSet<string>();
            // the clock a few hours after the snapshot's newest release, so Recently updated is the same whenever it runs
            var now = (entries.Select(Browse.Updated).Max() ?? DateTime.UtcNow).AddHours(6);
            var host = new BrowseHost
            {
                Now = () => now,
                Load = ct => Task.FromResult(new BrowseCatalog
                {
                    Entries = entries,
                    PlatformNames = catalog.Origins.Where(o => o?.Id != null).GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.First().Name),
                    Labels = PlatformLabel.WithOwn(catalog.Labels, Path.Combine(root, "catalog", "strips"))
                }),
                Library = () => library,
                CurrentProject = e => e.Projects.First(p => p.Id == e.DefaultProjectId),
                Installed = id => records.TryGetValue(id, out var r) ? r : null,
                UpdateTag = id => id == installed.Id ? "v1.0" : null,
                Run = (a, e) => Task.CompletedTask,
                // RecompLauncher has time on the first game that Playnite has not counted: Sync from RecompLauncher in its Manage menu
                LauncherHasPlay = e => e.GameId == ordered[0].GameId,
                // as the plugin: a game not in the library is added first
                SetFavorite = (e, on) => Edit(library, e, g => { g.Favorite = on; return g; }),
                SetScore = (e, score) => Edit(library, e, g => { g.Score = score; return g; }),
                ChooseProject = (e, a) => true,
                Readme = async (urls, ct) => (await readmes.GetAsync(urls, TimeSpan.FromHours(6), false, ct)).Body,
                Releases = (repo, ct) => (bare.Contains(repo) ? Task.FromResult<IReadOnlyList<GhRelease>>(new GhRelease[0]) : github.GetReleasesAsync(repo, false, ct)),
                Igdb = new IgdbClient(readmes, Igdb.ReadEndpoint(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Playnite"))).GetScreenshotsAsync,
                // as a player might have left them: Nintendo 64 opened
                LoadCollapsed = () => new Dictionary<string, bool> { [Browse.PlatformKey("n64")] = false },
                Images = new TileImages(new ImageFetcher(cache, new HttpClientHandler(), "RecompNite/render"),
                    new Thumbnails(Path.Combine(cache, "thumbs"), Path.Combine(root, "catalog", "thumbs")))
            };

            // Playnite keeps its theme in the application's resources, where the view's StaticResource styles find it
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            PlayniteLook(app.Resources);

            // a third argument, a project id, renders only that port's Port tab: seconds instead of minutes
            var only = args.Length > 2 ? entries.First(e => e.Projects.Any(p => p.Id == args[2])) : null;
            if (only != null) only.DefaultProjectId = args[2];
            var (window, vm) = Open(host, Width, Height);
            var view = (FrameworkElement)window.Content;
            var tiles = (ListBox)view.FindName("Tiles");
            Pump(() => vm.Rows.Count > 0, TimeSpan.FromSeconds(10));
            void Settle()
            {
                Pump(() => false, TimeSpan.FromMilliseconds(300));
                Pump(() => ShownTiles(view).All(t => t.Cover != null), ImageWait);
                Pump(() => false, TimeSpan.FromMilliseconds(300));
            }
            if (only != null)
            {
                vm.Open(vm.Rows.SelectMany(r => r.Items).First(t => t.Entry == only));
                vm.ShowTab(BrowseTab.Port);
                Pump(() => vm.Details.Hero != null, TimeSpan.FromSeconds(10));
                Pump(() => false, TimeSpan.FromMilliseconds(600));
                Save(window, 1, Path.Combine(output, prefix + "-port-" + args[2] + ".png"));
                window.Close();
                return 0;
            }
            string Headings() => string.Join(", ", vm.Rows.Where(r => r.IsHeading).Select(r => r.Header + " " + r.Count + (r.Collapsed ? " (closed)" : r.Expanded ? " (all)" : "")));
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-default.png"));
            Console.WriteLine("default: " + Headings());
            Console.WriteLine("tiles on screen: " + ShownTiles(view).Count + " of " + vm.Rows.Sum(r => r.Items.Count) + " in the rows");

            // the page from Updates for your games down: that shelf, then Recently updated below it
            var yoursHeading = vm.Rows.First(r => r.Key == Browse.YoursKey && r.IsHeading);
            tiles.ScrollIntoView(yoursHeading);
            Settle();
            var pageViewer = Find<ScrollViewer>(tiles, v => true);
            var headingTop = ((FrameworkElement)tiles.ItemContainerGenerator.ContainerFromItem(yoursHeading)).TranslatePoint(new Point(), pageViewer).Y;
            pageViewer.ScrollToVerticalOffset(pageViewer.VerticalOffset + headingTop);
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-shelves.png"));
            Console.WriteLine("yours: " + string.Join(", ", vm.Rows.First(r => r.Key == Browse.YoursKey && !r.IsHeading).Items
                .Select(t => t.Name + (t.InLibrary ? " [library]" : "") + (t.Entry.IsCurated ? " [curated]" : "") + " (" + t.RecentPills.First().Text + ")")));

            // Community Discovered: the Unscanned label on the tile, then the panel's warning above Install and the Quiver link
            var community = vm.Rows.First(r => r.Key == Browse.CommunityKey && !r.IsHeading);
            tiles.ScrollIntoView(community);
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-community.png"));
            vm.Open(community.Items[0]);
            Pump(() => vm.Details?.Hero != null && vm.Details.Shots != null, ImageWait);
            Save(window, 1, Path.Combine(output, prefix + "-community-details.png"));
            vm.ShowTab(BrowseTab.Port);
            Pump(() => vm.Details.History != null, ImageWait);
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Save(window, 1, Path.Combine(output, prefix + "-community-port.png"));
            Console.WriteLine("community: " + string.Join(", ", community.Items.Select(t => t.Name + " (" + string.Join(" | ", t.Pills.Select(p => p.Text)) + ")"))
                + "; panel " + string.Join(" | ", vm.Details.Project.Pills.Select(p => p.Text)));
            vm.ShowTab(BrowseTab.About);
            vm.Close();

            // Recently updated: newest first, each tile saying when
            tiles.ScrollIntoView(vm.Rows.First(r => r.Key == Browse.RecentKey && !r.IsHeading));
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-recent.png"));
            Console.WriteLine("recent: " + string.Join(", ", vm.Rows.First(r => r.Key == Browse.RecentKey && !r.IsHeading).Items.Take(6)
                .Select(t => t.Name + " (" + t.RecentPills.First().Text + ")")));
            Find<ScrollViewer>(tiles, v => true).ScrollToTop();
            Settle();

            // In library: Xbox, Xbox 360, N64, PS3, PS4 and Switch covers with their case-top strips (Switch's over the art,
            // the others pushing it down), and the corner badges
            vm.Show = BrowseShow.InLibrary;
            Settle();
            tiles.ScrollIntoView(vm.Rows.First(r => r.Key == Browse.AllGamesKey && !r.IsHeading));
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-strips.png"));
            Console.WriteLine("in library: " + string.Join(", ", vm.Rows.Where(r => r.Key == Browse.AllGamesKey).SelectMany(r => r.Items).Select(t => t.Entry.Origin)));
            vm.Show = BrowseShow.All;
            Settle();

            // a touchpad swipe right over All games, as Windows sends it: the shelf moves along, both arrows show
            tiles.ScrollIntoView(vm.Rows.First(r => r.Key == Browse.AllGamesKey && r.Shelf));
            Settle();
            var shelf = Find<ItemsControl>(tiles, i => i.DataContext is BrowseRow<BrowseTile> r && r.Shelf && r.Key == Browse.AllGamesKey);
            var shelfViewer = (ScrollViewer)VisualTreeHelper.GetChild(shelf, 0);
            var at = shelf.PointToScreen(new Point(shelf.ActualWidth / 2, shelf.ActualHeight / 2));
            var hwnd = ((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(window)).Handle;
            for (var i = 0; i < 6; i++)
                SendMessage(hwnd, 0x020E, (IntPtr)(120 << 16), (IntPtr)((((int)at.Y & 0xFFFF) << 16) | ((int)at.X & 0xFFFF)));
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-swiped.png"));
            Console.WriteLine("swiped " + ((BrowseRow<BrowseTile>)shelf.DataContext).Key + " shelf to " + shelfViewer.HorizontalOffset + " px");

            // the New filter: the month's new games only, newest first
            Find<RadioButton>(view, b => b.Tag is BrowseShow s && s == BrowseShow.New).IsChecked = true;
            Settle();
            Find<ScrollViewer>(tiles, v => true).ScrollToTop();
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-new.png"));
            Console.WriteLine("new: " + Headings());
            Find<RadioButton>(view, b => b.Tag is BrowseShow s && s == BrowseShow.All).IsChecked = true;
            Settle();

            vm.Show = BrowseShow.Curated;
            Console.WriteLine("curated: " + Headings());
            vm.Show = BrowseShow.Installed;
            Console.WriteLine("installed: " + Headings());
            vm.Show = BrowseShow.All;

            // a search narrows every shelf; Wii was left closed
            ((TextBox)view.FindName("SearchBox")).Text = "zelda";
            Pump(() => vm.Search == "zelda", TimeSpan.FromSeconds(5));
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-search.png"));
            Console.WriteLine("zelda: " + Headings());
            // a search that finds nothing: the dashboard offers Suggest a port
            ((TextBox)view.FindName("SearchBox")).Text = "no such port";
            Pump(() => vm.Search == "no such port", TimeSpan.FromSeconds(5));
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, 1, Path.Combine(output, prefix + "-nomatch.png"));
            Console.WriteLine("nothing found: " + vm.NothingFound);
            ((TextBox)view.FindName("SearchBox")).Text = "";
            Pump(() => vm.Search == "", TimeSpan.FromSeconds(5));

            // Show all on Nintendo 64: its heading and the first rows of its grid
            var n64 = Browse.PlatformKey("n64");
            vm.ToggleFull(n64);
            var heading = vm.Rows.ToList().FindIndex(r => r.Key == n64 && r.IsHeading);
            tiles.ScrollIntoView(vm.Rows[heading + 2]);
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-showall.png"));
            Console.WriteLine("n64 shown all: " + vm.Rows.Count(r => r.Key == n64 && !r.IsHeading) + " rows");
            vm.ToggleFull(n64);
            tiles.ScrollIntoView(vm.Rows.First());

            // one platform from the drop-down: that section alone, whole; Arcade has no label, so its pills stay text
            var platforms = Find<ComboBox>(view, c => true);
            platforms.SelectedValue = "arcade";
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-platform.png"));
            Console.WriteLine("platform: " + Headings());
            platforms.SelectedValue = "";
            Pump(() => false, TimeSpan.FromMilliseconds(300));

            Find<ScrollViewer>(tiles, v => true).ScrollToTop();
            Settle();

            // curated games and the screenshots on IGDB, else in their recommended project's README
            var shown = vm.Rows.SelectMany(r => r.Items).ToList();
            void OpenGame(string name, string file)
            {
                vm.Open(shown.First(t => t.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0));
                Pump(() => vm.Details?.Hero != null && vm.Details.Shots != null, ImageWait);
                Pump(() => false, TimeSpan.FromMilliseconds(400));
                Save(window, 1, Path.Combine(output, file));
                Console.WriteLine(vm.Details.Project.App.Repo + ": " + (vm.Details.Shots?.Count ?? 0) + " screenshots");
            }
            OpenGame("Majora", prefix + "-details-zelda.png");
            // below the fold: the facts as tiles and the summary at four lines with Read more
            PanelToEnd(view);
            Save(window, 1, Path.Combine(output, prefix + "-about-lower.png"));
            PanelToTop(view);
            // the Port tab of a game with many ports
            vm.ShowTab(BrowseTab.Port);
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, 1, Path.Combine(output, prefix + "-port-many.png"));
            // below the fold: badges, pills, the feature list and What you need
            PanelToEnd(view);
            Save(window, 1, Path.Combine(output, prefix + "-port-lower.png"));
            PanelToTop(view);
            Console.WriteLine("ports: " + vm.Details.Cards.Count + ", selected " + vm.Details.Cards.Single(c => c.Selected).Row.Name);
            // Add to library: the buttons keep their slots
            var majora = vm.Details.Tile.Entry.GameId;
            library[majora] = new LibraryGame { Id = Guid.NewGuid() };
            vm.RefreshState();
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, 1, Path.Combine(output, prefix + "-added.png"));
            Console.WriteLine("added: " + string.Join(" | ", vm.Details.Actions.Select(a => a.Text)));
            library.Remove(majora);
            vm.RefreshState();
            // not in the library: ♥ and the fourth star add it first, then set the values on it
            vm.ShowTab(BrowseTab.About);
            Wait(vm.ToggleFavoriteAsync());
            Wait(vm.RateAsync(4));
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, 1, Path.Combine(output, prefix + "-favorited.png"));
            Console.WriteLine("favorited: " + string.Join(" | ", vm.Details.Actions.Select(a => a.Text)) + ", score " + library[majora].Score);
            // the Favorites filter: SSX Tricky and Majora's Mask
            vm.Close();
            RadioButton Filter(BrowseShow show) => Find<RadioButton>(view, b => b.Tag is BrowseShow s && s == show);
            Filter(BrowseShow.Favorites).IsChecked = true;
            Settle();
            Find<ScrollViewer>(tiles, v => true).ScrollToTop();
            Settle();
            Save(window, 1, Path.Combine(output, prefix + "-favorites.png"));
            Console.WriteLine("favorites: " + Headings());
            Filter(BrowseShow.All).IsChecked = true;
            library.Remove(majora);
            vm.RefreshState();
            Find<ScrollViewer>(tiles, v => true).ScrollToTop();
            Settle();
            // one port: its single card, selected
            var single = shown.First(t => t.Entry.Projects.Count == 1);
            vm.Open(single);
            vm.ShowTab(BrowseTab.Port);
            Pump(() => false, TimeSpan.FromMilliseconds(600));
            Save(window, 1, Path.Combine(output, prefix + "-port-single.png"));
            Console.WriteLine("single port: " + single.Name);
            vm.ShowTab(BrowseTab.About);
            OpenGame("SSX Tricky", prefix + "-details.png");
            // installed: Manage opens its menu below the button
            var manage = Find<Button>(view, b => b.DataContext is BrowseActionItem a && a.Action == BrowseAction.Manage);
            manage.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Pump(() => manage.ContextMenu?.IsOpen == true && manage.ContextMenu.ActualWidth > 0, TimeSpan.FromSeconds(5));
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, 1, Path.Combine(output, prefix + "-manage.png"), manage.ContextMenu, manage);
            Console.WriteLine("installed: " + string.Join(" | ", vm.Details.Actions.Select(a => a.Text)) + "; Manage: "
                + string.Join(" | ", manage.ContextMenu.Items.OfType<MenuItem>().Select(m => m.Header)));
            manage.ContextMenu.IsOpen = false;
            vm.ShowShot(vm.Details.Shots[0]);
            Pump(() => vm.Details.Shot != null, ImageWait);
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, 1, Path.Combine(output, prefix + "-shot.png"));
            vm.Details.Shot = null;
            // the Port tab: the port's own release data and its newest releases from GitHub (online)
            vm.ShowTab(BrowseTab.Port);
            Pump(() => vm.Details.History != null, ImageWait);
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, 1, Path.Combine(output, prefix + "-history.png"));
            Console.WriteLine("history: " + vm.Details.Project.Facts + " | " + string.Join(" | ", (vm.Details.History ?? new ReleaseRow[0]).Select(r => r.Heading)));
            // a port made up to have no release data and no releases: the stars alone, no history
            var plain = shown.First(t => t.Entry.Projects.Count == 1 && t != single);
            var bareApp = plain.Project;
            bareApp.First = bareApp.ReleasedAt = bareApp.Released = bareApp.Tag = bareApp.Version = null;
            bareApp.Releases = 0;
            bare.Add(bareApp.Repo);
            vm.Open(plain);
            vm.ShowTab(BrowseTab.Port);
            Pump(() => false, TimeSpan.FromMilliseconds(600));
            Save(window, 1, Path.Combine(output, prefix + "-norelease.png"));
            Console.WriteLine("no releases: " + plain.Name + ": " + vm.Details.Project.Facts + ", history " + (vm.Details.History?.Count ?? 0));
            vm.ShowTab(BrowseTab.About);
            window.Close();

            // 150%: the same layout in DIPs, drawn at 1.5x
            var (narrow, narrowVm) = Open(host, NarrowWidth, NarrowHeight);
            Pump(() => narrowVm.Rows.Count > 0, TimeSpan.FromSeconds(10));
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Pump(() => ShownTiles((FrameworkElement)narrow.Content).All(t => t.Cover != null), ImageWait);
            Save(narrow, 1.5, Path.Combine(output, prefix + "-narrow.png"));
            // the panel at its share of a narrow view, beside the shelves
            narrowVm.Open(narrowVm.Rows.SelectMany(r => r.Items).First(t => t.Name.IndexOf("Majora", StringComparison.OrdinalIgnoreCase) >= 0));
            Pump(() => narrowVm.Details?.Hero != null && narrowVm.Details.Shots != null, ImageWait);
            Pump(() => false, TimeSpan.FromMilliseconds(400));
            Save(narrow, 1.5, Path.Combine(output, prefix + "-narrow-details.png"));
            narrowVm.ShowTab(BrowseTab.Port);
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            PanelToEnd((FrameworkElement)narrow.Content);
            Save(narrow, 1.5, Path.Combine(output, prefix + "-narrow-port.png"));
            narrow.Close();

            // narrower still: the filters take a second line
            var (wrap, wrapVm) = Open(host, 760, 600);
            Pump(() => wrapVm.Rows.Count > 0, TimeSpan.FromSeconds(10));
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Pump(() => ShownTiles((FrameworkElement)wrap.Content).All(t => t.Cover != null), ImageWait);
            Save(wrap, 1, Path.Combine(output, prefix + "-wrap.png"));
            wrap.Close();

            // the add-on's settings, one picture per rail group, under Playnite's implicit control styles
            var settingsVm = new RecompNite.Settings.RecompNiteSettingsViewModel(
                () => new RecompNite.Settings.RecompNiteSettings { IncludeFullList = true }, s => { }, () => null,
                () => Task.FromResult("Up to date."), (a, b) => { }) { LauncherFound = true };
            var settingsView = new RecompNite.Settings.RecompNiteSettingsView { DataContext = settingsVm };
            var settingsWindow = new Window
            {
                Width = 820, Height = 460, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Left = -1020, Top = 0, Content = settingsView
            };
            settingsWindow.Show();
            var rail = Find<TabControl>(settingsView, t => true);
            for (var i = 0; i < rail.Items.Count; i++)
            {
                rail.SelectedIndex = i;
                Pump(() => false, TimeSpan.FromMilliseconds(300));
                Save(settingsWindow, 1, Path.Combine(output, prefix + "-settings-" + ((string)((TabItem)rail.Items[i]).Header).ToLowerInvariant() + ".png"));
            }
            settingsWindow.Close();

            var thumbs = new DirectoryInfo(Path.Combine(cache, "thumbs")).GetFiles();
            if (thumbs.Length > 0) Console.WriteLine("thumbnails: " + thumbs.Length + ", average " + thumbs.Average(f => f.Length) / 1024 + " KB");
            return 0;
        }

        private static Task Edit(Dictionary<string, LibraryGame> library, LibraryEntry entry, Func<LibraryGame, LibraryGame> edit)
        {
            library.TryGetValue(entry.GameId, out var game);
            if (game.Id == Guid.Empty) game.Id = Guid.NewGuid();
            library[entry.GameId] = edit(game);
            return Task.CompletedTask;
        }

        private static void Wait(Task task)
        {
            Pump(() => task.IsCompleted, TimeSpan.FromSeconds(10));
            task.GetAwaiter().GetResult();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        // the tiles on screen now: the ones the lists have made
        private static List<BrowseTile> ShownTiles(FrameworkElement view)
        {
            var found = new List<BrowseTile>();
            void Walk(DependencyObject node)
            {
                if (node is FrameworkElement fe && fe.Name == "Tile" && fe.DataContext is BrowseTile tile && fe.IsVisible) found.Add(tile);
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Walk(VisualTreeHelper.GetChild(node, i));
            }
            Walk(view);
            return found;
        }

        // the details panel's own scroller: the one holding the summary
        private static ScrollViewer PanelScroller(FrameworkElement view)
        {
            DependencyObject node = (FrameworkElement)Find<FrameworkElement>(view, e => e.Name == "SummaryText");
            while (node != null && !(node is ScrollViewer)) node = VisualTreeHelper.GetParent(node);
            return (ScrollViewer)node;
        }

        private static void PanelToEnd(FrameworkElement view)
        {
            PanelScroller(view).ScrollToEnd();
            Pump(() => false, TimeSpan.FromMilliseconds(300));
        }

        private static void PanelToTop(FrameworkElement view)
        {
            PanelScroller(view).ScrollToTop();
            Pump(() => false, TimeSpan.FromMilliseconds(100));
        }

        private static T Find<T>(DependencyObject node, Func<T, bool> match) where T : DependencyObject
        {
            if (node is T t && match(t)) return t;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                var found = Find(VisualTreeHelper.GetChild(node, i), match);
                if (found != null) return found;
            }
            return null;
        }

        // off screen, in a window whose template carries a stand-in for Playnite's caption row
        private static (Window, BrowseViewModel) Open(BrowseHost host, int width, int height)
        {
            var vm = new BrowseViewModel(host);
            var window = new Window
            {
                Width = width, Height = height, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Left = -width - 200, Top = 0,
                FontFamily = new FontFamily("Trebuchet MS"), FontSize = 14,
                Background = (Brush)Application.Current.Resources["WindowBackgourndBrush"],
                Template = CaptionTemplate(),
                Content = new BrowseView(vm)
            };
            window.Show();
            return (window, vm);
        }

        // Playnite's caption row as it draws it over the content: full width, a title, the window buttons right, and here
        // a stand-in for anything else a theme or Playnite puts there (a sync button), tinted so the render shows what
        // would be underneath
        private static ControlTemplate CaptionTemplate()
        {
            var template = new ControlTemplate(typeof(Window));
            var root = new FrameworkElementFactory(typeof(Grid));
            root.SetValue(Panel.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            root.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

            var row = new FrameworkElementFactory(typeof(DockPanel));
            row.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);
            row.SetValue(DockPanel.LastChildFillProperty, false);
            row.SetValue(Panel.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0x40, 0x40)));

            var buttons = new FrameworkElementFactory(typeof(StackPanel));
            buttons.SetValue(DockPanel.DockProperty, Dock.Right);
            buttons.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            foreach (var (name, glyph) in new[] { ("PART_ButtonMinimize", "\uE921"), ("PART_ButtonMaximize", "\uE922"), ("PART_ButtonClose", "\uE8BB") })
                buttons.AppendChild(CaptionButton(name, glyph, 46));
            row.AppendChild(buttons);

            var title = new FrameworkElementFactory(typeof(TextBlock), "PART_TextTitle");
            title.SetValue(DockPanel.DockProperty, Dock.Left);
            title.SetValue(TextBlock.TextProperty, "Playnite");
            title.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 0, 0));
            title.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            title.SetValue(TextBlock.ForegroundProperty, Brushes.White);
            row.AppendChild(title);
            var sync = CaptionButton(null, "\uE895", 46);
            sync.SetValue(DockPanel.DockProperty, Dock.Left);
            sync.SetValue(FrameworkElement.MarginProperty, new Thickness(12, 0, 0, 0));
            row.AppendChild(sync);

            root.AppendChild(row);
            template.VisualTree = root;
            return template;
        }

        private static FrameworkElementFactory CaptionButton(string name, string glyph, double width)
        {
            var button = new FrameworkElementFactory(typeof(Button), name);
            button.SetValue(FrameworkElement.WidthProperty, width);
            button.SetValue(FrameworkElement.HeightProperty, 32.0);
            button.SetValue(Control.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
            button.SetValue(Control.FontSizeProperty, 10.0);
            button.SetValue(Control.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0x40, 0x40)));
            button.SetValue(ContentControl.ContentProperty, glyph);
            return button;
        }
        // Playnite's default desktop theme values, for the DynamicResources the view uses
        private static void PlayniteLook(ResourceDictionary r)
        {
            Brush Solid(string hex) => (Brush)new BrushConverter().ConvertFromString(hex);
            r["TextBrush"] = Solid("#f2f2f2");
            r["TextBrushDarker"] = Solid("#a3a3a3");
            r["GlyphBrush"] = Solid("#55CDFF");
            r["HoverBrush"] = Solid("#8855CDFF");
            r["GridItemBackgroundBrush"] = Solid("#151e3d");
            r["PanelSeparatorBrush"] = Solid("#662C3A67");
            r["NormalBrush"] = Solid("#2C3A67");
            r["WindowBackgourndBrush"] = new LinearGradientBrush(
                new GradientStopCollection { new GradientStop(Color.FromRgb(0x20, 0x2b, 0x4d), 0), new GradientStop(Color.FromRgb(0x0D, 0x12, 0x25), 0.4) },
                new Point(0.5, -0.2), new Point(0.4, 1));

            // Playnite's theme styles the controls; a plain dark stand-in so default light controls do not mislead
            var text = Solid("#f2f2f2");
            var back = Solid("#0a0e1e");
            var border = Solid("#5555CDFF");
            foreach (var type in new[] { typeof(Button), typeof(ToggleButton), typeof(TextBox) })
            {
                var style = new Style(type);
                style.Setters.Add(new Setter(Control.ForegroundProperty, text));
                style.Setters.Add(new Setter(Control.BackgroundProperty, back));
                style.Setters.Add(new Setter(Control.BorderBrushProperty, border));
                style.Setters.Add(new Setter(Control.TemplateProperty, FlatTemplate(type)));
                r[type] = style;
            }
        }

        // a bordered box around the content; a checked toggle is filled
        private static ControlTemplate FlatTemplate(Type type)
        {
            var template = new ControlTemplate(type);
            var box = new FrameworkElementFactory(typeof(Border), "Box");
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            box.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            box.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            box.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var content = new FrameworkElementFactory(type == typeof(TextBox) ? typeof(ScrollViewer) : typeof(ContentPresenter), type == typeof(TextBox) ? "PART_ContentHost" : null);
            if (type != typeof(TextBox))
            {
                content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            }
            box.AppendChild(content);
            template.VisualTree = box;
            if (type == typeof(ToggleButton))
                template.Triggers.Add(new Trigger
                {
                    Property = ToggleButton.IsCheckedProperty, Value = true,
                    Setters = { new Setter(Border.BackgroundProperty, (Brush)new BrushConverter().ConvertFromString("#2C3A67"), "Box") }
                });
            return template;
        }

        private static void Pump(Func<bool> done, TimeSpan limit)
        {
            var until = DateTime.UtcNow + limit;
            while (!done() && DateTime.UtcNow < until)
            {
                var frame = new DispatcherFrame();
                var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (s, e) => frame.Continue = false, Dispatcher.CurrentDispatcher);
                Dispatcher.PushFrame(frame);
                timer.Stop();
            }
        }

        // an open menu is a window of its own, placed on screen, so it is drawn over the view just below its button
        private static void Save(Window window, double scale, string path, FrameworkElement popup = null, FrameworkElement under = null)
        {
            var root = (Visual)VisualTreeHelper.GetChild(window, 0);
            var bitmap = new RenderTargetBitmap((int)(window.ActualWidth * scale), (int)(window.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(root);
            if (popup != null)
            {
                var at = under.TranslatePoint(new Point(0, under.ActualHeight), window);
                var over = new DrawingVisual();
                using (var dc = over.RenderOpen())
                    dc.DrawRectangle(new VisualBrush(popup), null, new Rect(at, new Size(popup.ActualWidth, popup.ActualHeight)));
                bitmap.Render(over);
            }
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(path)) encoder.Save(file);
            Console.WriteLine(path);
        }
        private static string FindRepoRoot()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "RecompNite.sln"))) dir = Path.GetDirectoryName(dir);
            return dir ?? throw new InvalidOperationException("Run from inside the RecompNite repo.");
        }
    }
}
