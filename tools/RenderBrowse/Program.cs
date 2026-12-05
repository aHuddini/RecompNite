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
    // sidebar-grid.png and sidebar-details.png. Covers download from the catalog's hosts; offline the tiles stay plain.
    // dotnet run -c Release --project tools/RenderBrowse -- [output folder, default scripts/out]
    public static class Program
    {
        private const int Width = 1400, Height = 900;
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
                Images = new TileImages(new ImageFetcher(cache, new HttpClientHandler(), "RecompNite/render"))
            };

            // Playnite keeps its theme in the application's resources, where the view's StaticResource styles find it
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            PlayniteLook(app.Resources);
            var vm = new BrowseViewModel(host);
            var view = new BrowseView(vm);
            var window = new Window
            {
                Width = Width, Height = Height, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Left = -Width - 200, Top = 0,
                FontFamily = new FontFamily("Trebuchet MS"), FontSize = 14,
                Content = view
            };
            window.Background = (Brush)app.Resources["WindowBackgourndBrush"];
            window.Show();

            Pump(() => vm.Rows.Count > 0, TimeSpan.FromSeconds(10));
            Pump(() => vm.Rows.Take(4).SelectMany(r => r).All(t => t.Cover != null), ImageWait);
            Save(window, Path.Combine(output, "sidebar-grid.png"));

            vm.Move(0, 0);
            vm.OpenCurrent();
            Pump(() => vm.Details?.Hero != null, ImageWait);
            Pump(() => false, TimeSpan.FromMilliseconds(300));
            Save(window, Path.Combine(output, "sidebar-details.png"));

            int Shown() => vm.Rows.Sum(r => r.Count);
            Console.WriteLine("shown: all " + Shown() + ", per row " + vm.Rows[0].Count);
            vm.Search = "zelda";
            Console.WriteLine("search zelda: " + Shown());
            vm.Search = "";
            vm.Show = BrowseShow.Installed;
            Console.WriteLine("installed: " + Shown());
            vm.Show = BrowseShow.All;

            var missing = vm.Rows.Take(4).SelectMany(r => r).Count(t => t.Cover == null);
            Console.WriteLine("covers not loaded in the first rows: " + missing + "; hero " + (vm.Details?.Hero == null ? "not loaded" : "loaded"));
            window.Close();
            return 0;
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

        private static void Save(Window window, string path)
        {
            var content = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            var background = new DrawingVisual();
            using (var dc = background.RenderOpen()) dc.DrawRectangle(window.Background, null, new Rect(0, 0, Width, Height));
            bitmap.Render(background);
            bitmap.Render(content);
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
