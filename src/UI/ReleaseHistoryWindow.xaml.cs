using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Playnite.SDK;
using RecompNite.Library;

namespace RecompNite.UI
{
    // the content of the history window; Show puts it in a Playnite window so it takes the current theme
    public partial class ReleaseHistoryWindow : UserControl
    {
        private ReleaseHistoryWindow(IReadOnlyList<Pill> pills, IReadOnlyList<ReleaseRow> rows)
        {
            InitializeComponent();
            Header.Pills = pills;
            Rows.ItemsSource = rows;
        }

        public static void Show(IDialogsFactory dialogs, string gameName, IReadOnlyList<Pill> pills, IReadOnlyList<ReleaseRow> rows)
        {
            var window = dialogs.CreateWindow(new WindowCreationOptions { ShowMinimizeButton = false, ShowMaximizeButton = false });
            window.Title = gameName + " - Release history";
            window.Content = new ReleaseHistoryWindow(pills, rows);
            window.Width = 720;
            window.Height = 560;
            window.Owner = dialogs.GetCurrentAppWindow();
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            window.ShowDialog();
        }
    }
}
