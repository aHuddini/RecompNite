using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
        public const double PanelWidth = BrowseViewModel.HeroWidth;
        public const double PanelHeroHeight = BrowseViewModel.HeroHeight;

        private readonly BrowseViewModel _vm;

        public BrowseView(BrowseViewModel vm)
        {
            _vm = vm;
            InitializeComponent();
            DataContext = vm;
            Loaded += async (s, e) =>
            {
                if (!_vm.HasGames) await _vm.LoadAsync();
                if (!IsKeyboardFocusWithin) Tiles.Focus();
            };
        }

        private void Tiles_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var usable = Tiles.ActualWidth - Tiles.Padding.Left - Tiles.Padding.Right - SystemParameters.VerticalScrollBarWidth;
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
            Dispatcher.BeginInvoke(new System.Action(() => _vm.ChooseProject(row)));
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
