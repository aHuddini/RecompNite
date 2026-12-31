using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Playnite.SDK;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.UI
{
    public class ProjectRow
    {
        public RlApp App { get; }
        public string Name => string.IsNullOrWhiteSpace(App.Name) ? App.Id : App.Name;
        public IReadOnlyList<Pill> Pills { get; }
        public string Facts { get; }
        // a port card's line and pills: stars and last release; installed, recommended, flagged
        public string Summary { get; }
        public IReadOnlyList<Pill> CardPills { get; }
        public string Needs { get; }
        // only on the recommended row
        public string Reason { get; }
        // who makes it, and its project page with that site's name; null when the catalog gives none or the repo is not plain
        public string Author { get; }
        public string RepoUrl { get; }
        public string RepoSite { get; }
        // the Port tab's stars and release tiles, the sources' score badges, and the licence after the by-line
        public IReadOnlyList<Fact> Tiles { get; }
        public IReadOnlyList<ScoreBadge> Badges { get; }
        public string License { get; }
        // set on a community port nobody has checked: the panel's warning
        public string Warning { get; }
        public string QuiverUrl { get; }

        public ProjectRow(LibraryEntry entry, RlApp app, InstallRecord installed, bool delisted)
        {
            App = app;
            var pills = PillBuilder.For(entry, app, installed, null, delisted).ToList();
            if (installed != null) pills.Insert(0, new Pill { Text = "Installed", Kind = PillKind.Good, Tooltip = installed.Folder });
            Pills = pills;
            CardPills = pills.Where(p => p.Text == "Installed" || p.Text == "Recommended" || p.Text == Common.Constants.UnscannedLabel || p.Kind == PillKind.Bad).ToList();

            var released = DateTime.TryParse(app.Released, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? "Last release " + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : "Last release not stated";
            var stars = app.Stars.ToString("N0", CultureInfo.CurrentCulture) + " stars";
            // the community list carries neither stars nor releases
            Summary = app.Community ? Common.Constants.CommunitySection : stars + " · " + released;
            var port = PortRelease.Facts(app);
            Facts = app.Community ? port : port.Length == 0 ? stars : stars + " · " + port;
            Needs = string.IsNullOrWhiteSpace(app.Needs) ? "Needs: not stated" : app.Needs.Trim();
            Reason = app.Id == entry.DefaultProjectId ? PillBuilder.RecommendedReason(entry) : null;
            Author = PortRelease.Author(app);
            var repo = RepoAddress.Parse(app.Repo);
            RepoUrl = repo?.PageUrl;
            RepoSite = repo?.HostName;
            Tiles = PortRelease.Tiles(app);
            Badges = ScoreBadges.For(entry, app);
            Warning = ScanPolicy.Unvetted(app) ? Common.Constants.UnscannedWarning : null;
            QuiverUrl = app.QuiverUrl;
            License = string.IsNullOrWhiteSpace(app.License) ? null : app.License.Trim();
        }
    }

    // the content of the picker; Pick shows it in a Playnite window so it takes the current theme
    public partial class ProjectPickerWindow : UserControl
    {
        private ProjectPickerWindow(IReadOnlyList<ProjectRow> rows, ProjectRow selected, string actionText)
        {
            InitializeComponent();
            AcceptButton.Content = actionText;
            Rows.ItemsSource = rows;
            Rows.SelectedItem = selected;
            Loaded += (s, e) => Rows.ScrollIntoView(selected);
        }

        // the recommended project first, then by stars
        public static IReadOnlyList<ProjectRow> RowsFor(LibraryEntry entry, Func<string, InstallRecord> installed, bool delisted) =>
            entry.Projects
                .OrderByDescending(p => p.Id == entry.DefaultProjectId).ThenByDescending(p => p.Stars)
                .Select(p => new ProjectRow(entry, p, installed(p.Id), delisted)).ToList();

        // null when the player cancels
        public static RlApp Pick(IDialogsFactory dialogs, string gameName, LibraryEntry entry, RlApp current,
            Func<string, InstallRecord> installed, bool delisted, string actionText)
        {
            var rows = RowsFor(entry, installed, delisted);
            var view = new ProjectPickerWindow(rows, rows.FirstOrDefault(r => r.App.Id == current?.Id) ?? rows[0], actionText);

            var window = dialogs.CreateWindow(new WindowCreationOptions { ShowMinimizeButton = false, ShowMaximizeButton = false });
            window.Title = gameName;
            window.Content = view;
            window.Width = 720;
            window.Height = 560;
            window.Owner = dialogs.GetCurrentAppWindow();
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            return window.ShowDialog() == true ? (view.Rows.SelectedItem as ProjectRow)?.App : null;
        }

        private void Accept()
        {
            if (Rows.SelectedItem != null) Window.GetWindow(this).DialogResult = true;
        }

        private void Accept_Click(object sender, RoutedEventArgs e) => Accept();

        private void Row_MouseDoubleClick(object sender, MouseButtonEventArgs e) => Accept();
    }
}
