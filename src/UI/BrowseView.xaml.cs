using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using RecompNite.Library;

namespace RecompNite.UI
{
    // The Recomps view; keeps no state of its own beyond what WPF needs (sizes, focus, which tiles are on screen)
    public partial class BrowseView : UserControl
    {
        // Tuning: the tile and panel geometry, in px
        public const double TileWidth = BrowseViewModel.CoverWidth;
        public const double TileCoverHeight = BrowseViewModel.CoverHeight;
        public static readonly Thickness TileMargin = new Thickness(8);
        public static readonly Thickness RowMargin = new Thickness(12, 0, 0, 0);
        public const double PanelWidth = BrowseViewModel.HeroWidth;
        public const double PanelHeroHeight = BrowseViewModel.HeroHeight;
        // Tuning: the narrowest the search box gets before the filters move to a second line
        public const double SearchMinWidth = 200;
        // Tuning: the top bar's own margin; its right side grows to clear the window's buttons
        private static readonly Thickness BarMargin = new Thickness(20, 16, 20, 10);
        // Tuning: right inset when a theme's window buttons can't be found (Playnite's three are 3 x ~46 wide)
        private const double FallbackCaptionInset = 150;
        // Tuning: a row is kept this much short of the viewport, so rounding never pushes a tile past the edge
        private const double RowSlack = 1;

        // Playnite's names for its window buttons (MainWindowStyle.xaml)
        private static readonly string[] CaptionButtons = { "PART_ButtonMinimize", "PART_ButtonMaximize", "PART_ButtonClose" };

        private readonly BrowseViewModel _vm;
        private Window _window;

        public BrowseView(BrowseViewModel vm)
        {
            _vm = vm;
            InitializeComponent();
            DataContext = vm;
            Loaded += async (s, e) =>
            {
                HookWindow(Window.GetWindow(this));
                if (!_vm.HasGames) await _vm.LoadAsync();
                if (!IsKeyboardFocusWithin) Tiles.Focus();
            };
            Unloaded += (s, e) => HookWindow(null);
        }

        private void HookWindow(Window window)
        {
            if (_window != null)
            {
                _window.SizeChanged -= Window_Changed;
                _window.StateChanged -= Window_Changed;
                _window.DpiChanged -= Window_Changed;
            }
            _window = window;
            if (_window == null) return;
            _window.SizeChanged += Window_Changed;
            _window.StateChanged += Window_Changed;
            _window.DpiChanged += Window_Changed;
            Window_Changed(_window, EventArgs.Empty);
        }

        private void Window_Changed(object sender, EventArgs e)
        {
            _vm.PixelScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            LayoutTopBar();
        }
        private void Pane_SizeChanged(object sender, SizeChangedEventArgs e) => LayoutTopBar();

        private void TopBar_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged) LayoutTopBar();
        }

        // after the layout pass, when the window's buttons and the bar have their new places
        private void LayoutTopBar() => Dispatcher.BeginInvoke(new Action(() =>
        {
            var margin = BarMargin;
            margin.Right += CaptionInset();
            if (TopBar.Margin != margin) TopBar.Margin = margin;

            var filters = FilterArea.Children.Cast<UIElement>().Sum(c => c.DesiredSize.Width) + 12;
            // from the pane, not the bar: a bar too narrow for one line still measures as wide as its contents
            var oneLine = Browse.TopBarOnOneLine(Pane.ActualWidth - margin.Left - margin.Right, SearchMinWidth, filters);
            Grid.SetRow(FilterArea, oneLine ? 0 : 1);
            Grid.SetColumn(FilterArea, oneLine ? 1 : 0);
            Grid.SetColumnSpan(FilterArea, oneLine ? 1 : 2);
            FilterArea.Margin = oneLine ? new Thickness(12, 0, 0, 0) : new Thickness(0, 8, 0, 0);
        }), DispatcherPriority.Loaded);

        private double CaptionInset()
        {
            if (_window == null || !Pane.IsVisible) return 0;
            var buttons = FindCaptionButtons(_window).Where(b => b.IsVisible && !IsAncestorOf(b)).ToList();
            if (buttons.Count == 0) return FallbackCaptionInset;

            var bounds = buttons.Select(b => b.TransformToVisual(Pane).TransformBounds(new Rect(b.RenderSize)))
                                .Aggregate(Rect.Union);
            return Browse.CaptionInset(Pane.ActualWidth, BarMargin.Top, BarMargin.Top + TopBar.ActualHeight,
                                       bounds.Left, bounds.Top, bounds.Bottom);
        }

        // by name in the window's template, else anywhere in its tree for themes that move them
        private static List<FrameworkElement> FindCaptionButtons(Window window)
        {
            var found = CaptionButtons.Select(n => window.Template?.FindName(n, window) as FrameworkElement).Where(b => b != null).ToList();
            if (found.Count > 0) return found;

            var queue = new Queue<DependencyObject>();
            queue.Enqueue(window);
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                if (node is FrameworkElement fe && CaptionButtons.Contains(fe.Name)) found.Add(fe);
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) queue.Enqueue(VisualTreeHelper.GetChild(node, i));
            }
            return found;
        }

        private void Tiles_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            // the viewport already leaves out the scroll bar and the list's own border and padding
            if (e.ViewportWidthChange == 0 || !(e.OriginalSource is ScrollViewer viewer) || viewer.TemplatedParent != Tiles) return;
            var usable = e.ViewportWidth - RowMargin.Left - RowMargin.Right - RowSlack;
            if (_vm.SetPerRow(Browse.PerRow(usable, TileWidth + TileMargin.Left + TileMargin.Right))) BringCurrentIntoView();
        }

        private void BringCurrentIntoView()
        {
            var row = _vm.CurrentRow();
            if (row != null) Tiles.ScrollIntoView(row);
        }

        private void Tile_Loaded(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is BrowseTile tile) _vm.Realize(tile);
        }

        private void Tile_Unloaded(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is BrowseTile tile) _vm.Unrealize(tile);
        }

        private void Tile_Click(object sender, MouseButtonEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is BrowseTile tile)) return;
            _vm.Open(tile);
            Tiles.Focus();
        }

        private void Show_Checked(object sender, RoutedEventArgs e)
        {
            // the first button is checked while the view is still being built
            if (_vm != null && (sender as FrameworkElement)?.Tag is BrowseShow show) _vm.Show = show;
        }

        private async void Action_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is BrowseActionItem item) await _vm.RunAsync(item.Action);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            _vm.Close();
            Tiles.Focus();
        }

        private void Project_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // only the player's own pick; the list also changes when another game opens or the panel refreshes
            if (!(ProjectChoice.IsDropDownOpen || ProjectChoice.IsKeyboardFocusWithin) || !(ProjectChoice.SelectedItem is ProjectRow row)) return;
            // after the list has closed: choosing may ask the player something
            Dispatcher.BeginInvoke(new Action(() => _vm.ChooseProject(row)));
        }

        private void View_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // an open drop-down takes its own Escape
            if (e.Key == Key.Escape && _vm.Details != null && !(e.OriginalSource is ComboBoxItem))
            {
                _vm.Close();
                Tiles.Focus();
                e.Handled = true;
                return;
            }

            if (e.OriginalSource is TextBox)
            {
                // from the search box straight into the grid
                if (e.Key == Key.Down || e.Key == Key.Enter)
                {
                    if (_vm.Current == null) _vm.Move(0, 0);
                    Tiles.Focus();
                    BringCurrentIntoView();
                    e.Handled = true;
                }
                return;
            }
            if (!Tiles.IsKeyboardFocusWithin) return;

            switch (e.Key)
            {
                case Key.Left: Move(-1, 0); break;
                case Key.Right: Move(1, 0); break;
                case Key.Up: Move(0, -1); break;
                case Key.Down: Move(0, 1); break;
                case Key.Enter: _vm.OpenCurrent(); break;
                default: return;
            }
            e.Handled = true;
        }

        private void Move(int dx, int dy)
        {
            var row = _vm.Move(dx, dy);
            if (row != null) Tiles.ScrollIntoView(row);
        }
    }
}
