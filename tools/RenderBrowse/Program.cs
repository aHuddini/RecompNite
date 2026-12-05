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
    // Builds the Recomps view from the repo's catalog snapshot with a made-up library state and writes
    // sidebar-grid.png, sidebar-details.png and sidebar-narrow.png (1000x800 at 150%) and sidebar-wrap.png (760 wide). Covers download from the catalog's hosts; offline the tiles stay plain.
    // dotnet run -c Release --project tools/RenderBrowse -- [output folder, default scripts/out]
    public static class Program
    {
        private const int Width = 1400, Height = 900, NarrowWidth = 1000, NarrowHeight = 800;
        private static readonly TimeSpan ImageWait = TimeSpan.FromSeconds(45);

        [STAThread]
        public static int Main(string[] args)
        {
            var root = FindRepoRoot();
            var output = args.Length > 0 ? args[0] : Path.Combine(root, "scripts", "out");
            Directory.CreateDirectory(output);

            var catalog = CatalogParser.Parse(File.ReadAllText(Path.Combine(root, "catalog", "pc-catalog.json")));
            var curated = JsonConvert.DeserializeObject<CuratedList>(File.ReadAllText(Path.Combine(root, "catalog", "curated.json")));
            var entries = LibraryBuilder.Build(catalog, curated, true);
            Console.WriteLine(entries.Count + " games");

            // made up: the first curated game installed with an update out, the second in the library, the third not
            var ordered = Browse.Order(entries);
            var library = new Dictionary<string, LibraryGame>
            {
                [ordered[0].GameId] = new LibraryGame { Id = Guid.NewGuid(), Installed = true },
                [ordered[1].GameId] = new LibraryGame { Id = Guid.NewGuid() }
            };
            var installed = ordered[0].Projects.First(p => p.Id == ordered[0].DefaultProjectId);
            var records = new Dictionary<string, InstallRecord> { [installed.Id] = new InstallRecord { AppId = installed.Id, Tag = "v0.9", Folder = @"C:\Ports\x", Checked = true } };

            var cache = Path.Combine(Path.GetTempPath(), "recompnite-render-cache");
            var readmes = new CachedFetcher(Path.Combine(cache, "readmes"), new HttpClientHandler(), () => DateTime.UtcNow, "RecompNite/render");
            var host = new BrowseHost
            {
                Load = ct => Task.FromResult(new BrowseCatalog
                {
                    Entries = entries,
                    PlatformNames = catalog.Origins.Where(o => o?.Id != null).GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.First().Name)
                }),
                Library = () => library,
                CurrentProject = e => e.Projects.First(p => p.Id == e.DefaultProjectId),
                Installed = id => records.TryGetValue(id, out var r) ? r : null,
                UpdateTag = id => id == installed.Id ? "v1.0" : null,
                Run = (a, e) => Task.CompletedTask,
                ChooseProject = (e, a) => true,
                Readme = async (urls, ct) => (await readmes.GetAsync(urls, TimeSpan.FromHours(6), false, ct)).Body,
                // as a player might have left them: Wii closed; All games is closed until opened
                LoadCollapsed = () => new Dictionary<string, bool> { [Browse.PlatformKey("wii")] = true },
                Images = new TileImages(new ImageFetcher(cache, new HttpClientHandler(), "RecompNite/render"),
                    new Thumbnails(Path.Combine(cache, "thumbs"), Path.Combine(root, "catalog", "thumbs")))
            };

            // Playnite keeps its theme in the application's resources, where the view's StaticResource styles find it
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            PlayniteLook(app.Resources);

            var (window, vm) = Open(host, Width, Height);
            Pump(() => vm.Rows.Count > 0, TimeSpan.FromSeconds(10));
            Pump(() => TileRows(vm).Take(4).SelectMany(r => r.Items).All(t => t.Cover != null), ImageWait);
            Save(window, 1, Path.Combine(output, "sidebar-grid.png"));

            int Shown() => TileRows(vm).Sum(r => r.Items.Count);
            Console.WriteLine("shown: all " + Shown() + ", per row " + TileRows(vm)[0].Items.Count + ", sections " + string.Join(" + ", vm.Rows.Where(r => r.Header != null).Select(r => r.Header)));
            vm.Search = "zelda";
            Console.WriteLine("search zelda: " + Shown());
            vm.Search = "";
            vm.Show = BrowseShow.Curated;
            Console.WriteLine("curated: " + Shown() + ", sections " + string.Join(" + ", vm.Rows.Where(r => r.Header != null).Select(r => r.Header)));
            vm.Show = BrowseShow.Installed;
            Console.WriteLine("installed: " + Shown());
            vm.Show = BrowseShow.All;

            // the sections for one search: platforms open, Wii closed, All games closed
            var view = (FrameworkElement)window.Content;
            ((TextBox)view.FindName("SearchBox")).Text = "zelda";
            Pump(() => vm.Search == "zelda", TimeSpan.FromSeconds(5));
            // scrolled to the end, where the closed sections are
            ((ListBox)view.FindName("Tiles")).ScrollIntoView(vm.Rows.Last());
            Pump(() => false, TimeSpan.FromMilliseconds(500));
            Pump(() => TileRows(vm).Skip(TileRows(vm).Count - 3).SelectMany(r => r.Items).All(t => t.Cover != null), ImageWait);
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, 1, Path.Combine(output, "sidebar-sections.png"));
            Console.WriteLine("zelda sections: " + string.Join(", ", vm.Rows.Where(r => r.Header != null).Select(r => r.Header + (r.Collapsed ? " (closed)" : ""))));
            ((TextBox)view.FindName("SearchBox")).Text = "";
            Pump(() => vm.Search == "", TimeSpan.FromSeconds(5));
            ((ListBox)view.FindName("Tiles")).ScrollIntoView(vm.Rows.First());
            Pump(() => false, TimeSpan.FromMilliseconds(300));

            // curated games and the screenshots in their recommended project's README (OpenTricky's has seven)
            var shown = TileRows(vm).SelectMany(r => r.Items).ToList();
            void OpenGame(string name, string file)
            {
                vm.Open(shown.First(t => t.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0), Browse.CuratedKey);
                Pump(() => vm.Details?.Hero != null && vm.Details.Shots != null, ImageWait);
                Pump(() => false, TimeSpan.FromMilliseconds(400));
                Save(window, 1, Path.Combine(output, file));
                Console.WriteLine(vm.Details.Project.App.Repo + ": " + (vm.Details.Shots?.Count ?? 0) + " screenshots");
            }
            OpenGame("Majora", "sidebar-details-zelda.png");
            OpenGame("SSX Tricky", "sidebar-details.png");
            vm.ShowShot(vm.Details.Shots[0]);
            Pump(() => vm.Details.Shot != null, ImageWait);
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, 1, Path.Combine(output, "sidebar-shot.png"));
            vm.Details.Shot = null;
            var missing = TileRows(vm).Take(4).SelectMany(r => r.Items).Count(t => t.Cover == null);
            Console.WriteLine("covers not loaded in the first rows: " + missing + "; hero " + (vm.Details?.Hero == null ? "not loaded" : "loaded"));
            window.Close();

            // 150%: the same layout in DIPs, drawn at 1.5x
            var (narrow, narrowVm) = Open(host, NarrowWidth, NarrowHeight);
            Pump(() => narrowVm.Rows.Count > 0, TimeSpan.FromSeconds(10));
            Pump(() => TileRows(narrowVm).Take(3).SelectMany(r => r.Items).All(t => t.Cover != null), ImageWait);
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(narrow, 1.5, Path.Combine(output, "sidebar-narrow.png"));
            Console.WriteLine("narrow per row " + TileRows(narrowVm)[0].Items.Count);
            narrow.Close();

            // narrower still: the filters take a second line
            var (wrap, wrapVm) = Open(host, 760, 600);
            Pump(() => TileRows(wrapVm).Take(2).SelectMany(r => r.Items).All(t => t.Cover != null), ImageWait);
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(wrap, 1, Path.Combine(output, "sidebar-wrap.png"));
            wrap.Close();

            var thumbs = new DirectoryInfo(Path.Combine(cache, "thumbs")).GetFiles();
            if (thumbs.Length > 0) Console.WriteLine("thumbnails: " + thumbs.Length + ", average " + thumbs.Average(f => f.Length) / 1024 + " KB");
            return 0;
        }

        private static List<BrowseRow<BrowseTile>> TileRows(BrowseViewModel vm) => vm.Rows.Where(r => r.Header == null).ToList();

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

        private static void Save(Window window, double scale, string path)
        {
            var root = (Visual)VisualTreeHelper.GetChild(window, 0);
            var bitmap = new RenderTargetBitmap((int)(window.ActualWidth * scale), (int)(window.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(root);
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
