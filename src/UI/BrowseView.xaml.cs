using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using RecompNite.Library;

namespace RecompNite.UI
{
    // The Recomps view; keeps no state of its own beyond what WPF needs (sizes, focus, which tiles are on screen)
    public partial class BrowseView : UserControl
    {
        // Tuning: the summary's lines before Read more; the facts and the Port tab stay in view at a glance
        private const int SummaryLines = 4;

        // Tuning: the tile and panel geometry, in px
        public const double TileWidth = BrowseViewModel.CoverWidth;
        public const double TileCoverHeight = BrowseViewModel.CoverHeight;
        public static readonly Thickness TileMargin = new Thickness(8);
        public static readonly Thickness RowMargin = new Thickness(12, 0, 0, 0);
        // a tile and its margins, the step a shelf scrolls in
        private static readonly double Stride = TileWidth + TileMargin.Left + TileMargin.Right;
        // Tuning: a shelf's page arrows, at its ends, in the band between its two rows of covers (the top row's name and
        // pills, about 67 px), so they cover neither the top row's library badge nor the bottom row's platform strip.
        // The band's middle is about 25 px above the shelf's, hence twice that at the bottom.
        public const double ArrowWidth = 36;
        public const double ArrowHeight = 64;
        public static readonly Thickness ArrowMargin = new Thickness(0, 0, 0, 51);
        // a touchpad's sideways swipe or a tilted wheel; WPF on .NET 4.6.2 raises no event for it
        private const int WM_MOUSEHWHEEL = 0x020E;
        // Tuning: the details panel, as wide as the hero is decoded, down to its old width when the view is narrow
        private const double PanelMaxWidth = BrowseViewModel.HeroWidth;
        public const double PanelMinWidth = 440;
        private const double PanelShare = 0.45;
        // Tuning: "Remove from library" at Playnite's default font size, padding included; Add gets the same
        public const double ToggleWidth = 164;
        public const double ShotHeight = BrowseViewModel.ShotHeight;
        // Tuning: the narrowest the search box gets before the filters move to a second line
        public const double SearchMinWidth = 200;
        // Tuning: the view's top inset when a theme's window buttons can't be found; Playnite's caption row is about 30 high
        private const double FallbackCaptionHeight = 32;
        // Tuning: a row is kept this much short of the viewport, so rounding never pushes a tile past the edge
        private const double RowSlack = 1;
        // a favorite's heart and a score's stars, the colours they have everywhere
        public static readonly Brush FavoriteBrush = Frozen(Color.FromRgb(0xD8, 0x1B, 0x60));
        // the New games section: its NEW mark (the pills' green) and a lighter green heading that reads on dark themes
        public static readonly Brush NewBrush = Frozen(Color.FromRgb(0x2E, 0x7D, 0x32));
        public static readonly Brush NewTextBrush = Frozen(Color.FromRgb(0x81, 0xC7, 0x84));
        public static readonly Brush StarBrush = Frozen(Color.FromRgb(0xF5, 0xB3, 0x01));

        // the section a row of tiles is in, inherited by its tiles: a game shows in several, and Recently updated tiles
        // say when
        public static readonly DependencyProperty SectionProperty = DependencyProperty.RegisterAttached("Section", typeof(string), typeof(BrowseView),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));
        public static string GetSection(DependencyObject element) => (string)element.GetValue(SectionProperty);
        public static void SetSection(DependencyObject element, string value) => element.SetValue(SectionProperty, value);

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static readonly string[] CaptionButtons = { "PART_ButtonMinimize", "PART_ButtonMaximize", "PART_ButtonClose" };

        private readonly BrowseViewModel _vm;
        private Window _window;
        private HwndSource _windowSource;

        public BrowseView(BrowseViewModel vm)
        {
            _vm = vm;
            InitializeComponent();
            DataContext = vm;
            vm.Refiltered += () => Find<ScrollViewer>(Tiles, v => true)?.ScrollToTop();
            // another game's panel starts at its top, not where the last one was scrolled to
            DetailsPanel.DataContextChanged += (s, e) => DetailsScroll.ScrollToTop();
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
            _windowSource?.RemoveHook(WindowMessage);
            _window = window;
            _windowSource = window == null ? null : PresentationSource.FromVisual(window) as HwndSource;
            _windowSource?.AddHook(WindowMessage);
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

        // the panel takes its share of the view; the hero keeps its shape at that width
        private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!e.WidthChanged) return;
            DetailsPanel.Width = Browse.PanelWidth(e.NewSize.Width, PanelMinWidth, PanelMaxWidth, PanelShare);
            Hero.Height = Math.Round(DetailsPanel.Width * BrowseViewModel.HeroHeight / BrowseViewModel.HeroWidth);
        }

        private void TopBar_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged) LayoutTopBar();
        }

        // after the layout pass, when the window's caption row and the bar have their new places
        private void LayoutTopBar() => Dispatcher.BeginInvoke(new Action(() =>
        {
            var top = new Thickness(0, CaptionTop(), 0, 0);
            if (Root.Margin != top) Root.Margin = top;

            var filters = FilterArea.Children.Cast<UIElement>().Sum(c => c.DesiredSize.Width) + 12;
            // from the pane, not the bar: a bar too narrow for one line still measures as wide as its contents
            var oneLine = Browse.TopBarOnOneLine(Pane.ActualWidth - TopBar.Margin.Left - TopBar.Margin.Right, SearchMinWidth, filters);
            Grid.SetRow(FilterArea, oneLine ? 0 : 1);
            Grid.SetColumn(FilterArea, oneLine ? 1 : 0);
            Grid.SetColumnSpan(FilterArea, oneLine ? 1 : 2);
            FilterArea.Margin = oneLine ? new Thickness(12, 0, 0, 0) : new Thickness(0, 8, 0, 0);
        }), DispatcherPriority.Loaded);

        // Playnite draws its caption row (title, window buttons, whatever a theme adds there) over the sidebar view; the
        // view starts below it. Measured from this control, whose own place the inset does not move.
        private double CaptionTop()
        {
            if (_window == null) return 0;
            var buttons = FindCaptionButtons(_window).Where(b => b.IsVisible && !IsAncestorOf(b)).ToList();
            double? Bottom(FrameworkElement e) => e.TransformToVisual(this).TransformBounds(new Rect(e.RenderSize)).Bottom;
            var row = buttons.Count == 0 ? null : CaptionRow(buttons[0]);
            return Browse.CaptionTop(row == null ? null : Bottom(row), buttons.Count == 0 ? null : buttons.Max(Bottom), FallbackCaptionHeight);
        }

        // the first container of the buttons that spans the window, unless it also holds this view
        private FrameworkElement CaptionRow(FrameworkElement button)
        {
            var width = (VisualTreeHelper.GetChildrenCount(_window) > 0 ? VisualTreeHelper.GetChild(_window, 0) as FrameworkElement : null)?.ActualWidth ?? _window.ActualWidth;
            for (var node = VisualTreeHelper.GetParent(button) as FrameworkElement; node != null; node = VisualTreeHelper.GetParent(node) as FrameworkElement)
            {
                if (node.IsAncestorOf(this)) return null;
                if (node.ActualWidth >= width * 0.9) return node;
            }
            return null;
        }
        // by Playnite's names (MainWindowStyle.xaml) in the window's template, else anywhere in its tree for themes that move them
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

        // the current tile's row on the page and, on a shelf, the tile on the shelf
        private void BringCurrentIntoView()
        {
            var row = _vm.CurrentRow();
            if (row == null) return;
            Tiles.ScrollIntoView(row);
            if (!row.Shelf) return;
            Tiles.UpdateLayout();
            var shelf = Find<ItemsControl>(Tiles.ItemContainerGenerator.ContainerFromItem(row) as DependencyObject, i => i.DataContext == row);
            var viewer = ShelfViewer(shelf);
            if (viewer == null) return;
            var column = row.Items.ToList().IndexOf(_vm.Current) / Browse.ShelfHeight;
            viewer.ScrollToHorizontalOffset(Browse.ShelfOffset(column, Stride, viewer.HorizontalOffset, viewer.ViewportWidth));
        }

        // A sideways swipe over a shelf scrolls that shelf; anything else is left to the window
        private IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WM_MOUSEHWHEEL || !IsVisible) return IntPtr.Zero;
            var delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
            var position = lParam.ToInt64();
            var screen = new Point((short)(position & 0xFFFF), (short)((position >> 16) & 0xFFFF));
            if (SwipeShelf(screen, delta)) handled = true;
            return IntPtr.Zero;
        }

        private bool SwipeShelf(Point screen, int delta)
        {
            var point = Tiles.PointFromScreen(screen);
            if (!new Rect(Tiles.RenderSize).Contains(point)) return false;
            var shelves = new List<ItemsControl>();
            FindAll(Tiles, i => i.DataContext is BrowseRow<BrowseTile> r && r.Shelf, shelves);
            var bounds = shelves.Select(s => (((BrowseRow<BrowseTile>)s.DataContext).Key, s.TransformToAncestor(Tiles).TransformBounds(new Rect(s.RenderSize))));
            var key = Browse.ShelfAt(point, bounds);
            var viewer = ShelfViewer(shelves.FirstOrDefault(s => ((BrowseRow<BrowseTile>)s.DataContext).Key == key));
            if (viewer == null) return false;
            viewer.ScrollToHorizontalOffset(Browse.Swipe(viewer.HorizontalOffset, delta, Stride, viewer.ScrollableWidth));
            // a touchpad sends many messages a frame; each must start where the last one left the shelf
            viewer.UpdateLayout();
            return true;
        }

        private static void FindAll<T>(DependencyObject node, Func<T, bool> match, List<T> found) where T : DependencyObject
        {
            if (node is T t && match(t)) found.Add(t);
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) FindAll(VisualTreeHelper.GetChild(node, i), match, found);
        }

        private void Link_Click(object sender, RoutedEventArgs e) => _vm.Visit((sender as FrameworkContentElement)?.Tag as string);

        // the suggestion list goes on the clipboard, to paste as a comment on the pinned issue
        private void Suggest_Click(object sender, RoutedEventArgs e)
        {
            try { Clipboard.SetText(Feedback.Suggestion(_vm.Search)); }
            catch (System.Runtime.InteropServices.COMException) { }
            _vm.Visit(Common.Constants.SuggestionsUrl);
        }

        private static ScrollViewer ShelfViewer(ItemsControl shelf) =>
            shelf != null && VisualTreeHelper.GetChildrenCount(shelf) > 0 ? VisualTreeHelper.GetChild(shelf, 0) as ScrollViewer : null;

        // a shelf scrolled: its arrows show where there is more, and up and down land where it now is
        private void Shelf_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            e.Handled = true;
            if (!(sender is ItemsControl shelf) || !(e.OriginalSource is ScrollViewer viewer) || !(shelf.DataContext is BrowseRow<BrowseTile> row)) return;
            foreach (var arrow in ((Panel)shelf.Parent).Children.OfType<Button>())
            {
                var more = (string)arrow.Tag == "-1" ? viewer.HorizontalOffset > 0.5 : viewer.HorizontalOffset < viewer.ScrollableWidth - 0.5;
                arrow.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
            }
            _vm.ShelfScrolled(row.Key, Browse.ShelfStart(viewer.HorizontalOffset, Stride));
        }

        // Shift+wheel runs along a shelf; the plain wheel always scrolls the page, never a shelf
        private void Shelf_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            {
                var viewer = ShelfViewer(sender as ItemsControl);
                viewer?.ScrollToHorizontalOffset(viewer.HorizontalOffset - e.Delta / (double)Mouse.MouseWheelDeltaForOneLine * Stride);
                return;
            }
            var page = Find<ScrollViewer>(Tiles, v => true);
            page?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = page });
        }

        private void ShelfPage_Click(object sender, RoutedEventArgs e)
        {
            var arrow = (Button)sender;
            var viewer = ShelfViewer(((Panel)arrow.Parent).Children.OfType<ItemsControl>().FirstOrDefault());
            viewer?.ScrollToHorizontalOffset(Browse.ShelfPage(viewer.HorizontalOffset, viewer.ViewportWidth, Stride, (string)arrow.Tag == "-1" ? -1 : 1));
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
            _vm.Open(tile, SectionOf(sender as DependencyObject));
            Tiles.Focus();
        }

        // the section of the row an element sits in; a game shows in more than one
        private static string SectionOf(DependencyObject element)
        {
            for (var node = element; node != null; node = VisualTreeHelper.GetParent(node))
                if (node is FrameworkElement fe && fe.DataContext is BrowseRow<BrowseTile> row) return row.Key;
            return null;
        }

        private void Header_Click(object sender, RoutedEventArgs e) => Switch(sender, _vm.Toggle);

        private void Full_Click(object sender, RoutedEventArgs e) => Switch(sender, _vm.ToggleFull);

        // a heading's switch: the rows are rebuilt, then the same switch has focus again, once it has a container
        private void Switch(object sender, Action<string> toggle)
        {
            if (!(sender is Button button) || !(button.DataContext is BrowseRow<BrowseTile> row)) return;
            var key = row.Key;
            var name = button.Name;
            toggle(key);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var index = _vm.Rows.ToList().FindIndex(r => r.Key == key && r.IsHeading);
                if (index < 0) return;
                Tiles.ScrollIntoView(_vm.Rows[index]);
                Tiles.UpdateLayout();
                Find<Button>(Tiles.ItemContainerGenerator.ContainerFromIndex(index) as DependencyObject, b => b.Name == name)?.Focus();
            }), DispatcherPriority.Loaded);
        }

        // the first element under node, depth first, that matches
        private static T Find<T>(DependencyObject node, Func<T, bool> match) where T : DependencyObject
        {
            if (node == null) return null;
            if (node is T t && match(t)) return t;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                var found = Find(VisualTreeHelper.GetChild(node, i), match);
                if (found != null) return found;
            }
            return null;
        }

        private void Show_Checked(object sender, RoutedEventArgs e)
        {
            // the first button is checked while the view is still being built
            if (_vm != null && (sender as FrameworkElement)?.Tag is BrowseShow show) _vm.Show = show;
        }

        private async void Action_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is BrowseActionItem item)) return;
            if (item.Action == BrowseAction.Manage) ShowManageMenu((FrameworkElement)sender);
            else await _vm.RunAsync(item.Action);
        }

        private void ShowManageMenu(FrameworkElement button)
        {
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            foreach (var item in _vm.Details.ManageItems)
            {
                var entry = new MenuItem { Header = item.Text };
                entry.Click += async (s, e) => await _vm.RunAsync(item.Action);
                menu.Items.Add(entry);
            }
            button.ContextMenu = menu;
            menu.IsOpen = true;
        }

        private async void Favorite_Click(object sender, RoutedEventArgs e) => await _vm.ToggleFavoriteAsync();

        private async void Star_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is BrowseStar star) await _vm.RateAsync(star.Number);
        }

        private void Star_MouseEnter(object sender, MouseEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is BrowseStar star) _vm.Details?.ShowStars(star.Number);
        }

        private void Stars_MouseLeave(object sender, MouseEventArgs e) => _vm.Details?.ShowStars();

        private void History_Click(object sender, RoutedEventArgs e) => _vm.ShowHistory();

        private void Repo_Click(object sender, RoutedEventArgs e) => _vm.Visit(_vm.Details?.Project?.RepoUrl);

        private void Badge_Click(object sender, RoutedEventArgs e) => _vm.Visit((sender as FrameworkElement)?.Tag as string);

        // the summary opens at a few lines; Read more shows only when it holds more than that
        private bool _summaryOpen;

        private void Summary_TargetUpdated(object sender, System.Windows.Data.DataTransferEventArgs e)
        {
            _summaryOpen = false;
            SummaryText.MaxHeight = SummaryLines * SummaryText.LineHeight;
            UpdateSummaryMore();
        }

        private void Summary_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateSummaryMore();

        private void SummaryMore_Click(object sender, RoutedEventArgs e)
        {
            _summaryOpen = !_summaryOpen;
            SummaryText.MaxHeight = _summaryOpen ? double.PositiveInfinity : SummaryLines * SummaryText.LineHeight;
            UpdateSummaryMore();
        }

        private void UpdateSummaryMore()
        {
            var t = SummaryText;
            var longer = false;
            if (t.Visibility == Visibility.Visible && t.ActualWidth > 0 && !string.IsNullOrEmpty(t.Text))
            {
                var whole = new FormattedText(t.Text, System.Globalization.CultureInfo.CurrentUICulture, t.FlowDirection,
                    new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.Black,
                    VisualTreeHelper.GetDpi(t).PixelsPerDip) { MaxTextWidth = t.ActualWidth, LineHeight = t.LineHeight };
                longer = whole.Height > SummaryLines * t.LineHeight + 1;
            }
            SummaryMore.Visibility = longer ? Visibility.Visible : Visibility.Collapsed;
            SummaryMoreText.Text = _summaryOpen ? "Show less" : "Read more";
        }

        private void Shot_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is BrowseShot shot) _vm.ShowShot(shot);
        }

        private void ShotClose_Click(object sender, MouseButtonEventArgs e)
        {
            if (_vm.Details != null) _vm.Details.Shot = null;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            _vm.Close();
            Tiles.Focus();
        }

        private void Card_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is PortCard card && !card.Selected) _vm.ChooseProject(card.Row);
        }

        private void Tab_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.Tag is BrowseTab tab)) return;
            _vm.ShowTab(tab);
            // scrolled down past the tabs, the new tab starts under them rather than mid-way through
            var above = TabStrip.TranslatePoint(new Point(0, 0), DetailsScroll).Y;
            if (above < 0) DetailsScroll.ScrollToVerticalOffset(DetailsScroll.VerticalOffset + above);
        }

        private void View_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // a large screenshot closes first
            if (e.Key == Key.Escape && _vm.Details?.Shot != null)
            {
                _vm.Details.Shot = null;
                e.Handled = true;
                return;
            }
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
            // a section heading opens and closes itself
            if ((e.OriginalSource is Button || e.OriginalSource is System.Windows.Documents.Hyperlink) && (e.Key == Key.Enter || e.Key == Key.Space)) return;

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
            if (_vm.Move(dx, dy) != null) BringCurrentIntoView();
            // from a heading back to the tiles: Enter opens the current game again
            if (!Tiles.IsKeyboardFocused) Tiles.Focus();
        }
    }
}
