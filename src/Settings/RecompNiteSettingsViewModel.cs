using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Playnite.SDK;
using RecompNite.Common;
using RecompNite.Library;

namespace RecompNite.Settings
{
    // knows the settings and how to edit them; the plugin hands it what it needs as delegates
    public class RecompNiteSettingsViewModel : ObservableObject, ISettings
    {
        private readonly Func<RecompNiteSettings> _load;
        private readonly Action<RecompNiteSettings> _save;
        private readonly Func<string> _pickFolder;
        private readonly Func<Task<string>> _refreshCatalog;
        private readonly Action<RecompNiteSettings, RecompNiteSettings> _saved;
        private RecompNiteSettings _settings;
        private RecompNiteSettings _beforeEdit;
        private string _refreshStatus;
        private bool _refreshing;

        public RecompNiteSettingsViewModel(Func<RecompNiteSettings> load, Action<RecompNiteSettings> save,
            Func<string> pickFolder, Func<Task<string>> refreshCatalog, Action<RecompNiteSettings, RecompNiteSettings> saved)
        {
            _load = load;
            _save = save;
            _pickFolder = pickFolder;
            _refreshCatalog = refreshCatalog;
            _saved = saved;
            _settings = _load() ?? new RecompNiteSettings();
            BrowseCommand = new RelayCommand(Browse);
            RefreshCommand = new RelayCommand(async () => await RefreshAsync(), () => !_refreshing);
            ReportBugCommand = new RelayCommand(() => Open(Feedback.BugReport(GetType().Assembly.GetName().Version)));
        }

        public RecompNiteSettings Settings
        {
            get => _settings;
            set { _settings = value; OnPropertyChanged(); }
        }

        public string Attribution => Constants.Attribution;

        // the RecompLauncher setting shows only where RecompLauncher has a library
        public bool LauncherFound { get; set; }

        public IReadOnlyList<KeyValuePair<CatalogRefresh, string>> RefreshChoices { get; } = new[]
        {
            new KeyValuePair<CatalogRefresh, string>(CatalogRefresh.OnStart, "When Playnite starts"),
            new KeyValuePair<CatalogRefresh, string>(CatalogRefresh.EveryHour, "Every hour"),
            new KeyValuePair<CatalogRefresh, string>(CatalogRefresh.Every3Hours, "Every 3 hours"),
            new KeyValuePair<CatalogRefresh, string>(CatalogRefresh.Every6Hours, "Every 6 hours"),
            new KeyValuePair<CatalogRefresh, string>(CatalogRefresh.Every12Hours, "Every 12 hours")
        };

        public string RefreshStatus
        {
            get => _refreshStatus;
            private set { _refreshStatus = value; OnPropertyChanged(); }
        }

        public RelayCommand BrowseCommand { get; }
        public RelayCommand RefreshCommand { get; }
        public RelayCommand ReportBugCommand { get; }

        private static void Open(string url)
        {
            try { System.Diagnostics.Process.Start(url); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException) { }
        }

        private void Browse()
        {
            var folder = _pickFolder();
            if (!string.IsNullOrEmpty(folder)) Settings.InstallRoot = folder;
        }

        private async Task RefreshAsync()
        {
            _refreshing = true;
            RefreshStatus = "Refreshing...";
            try { RefreshStatus = await _refreshCatalog(); }
            catch (Exception) { RefreshStatus = "Could not refresh the catalog."; }
            finally { _refreshing = false; }
        }

        public void BeginEdit()
        {
            _beforeEdit = JsonConvert.DeserializeObject<RecompNiteSettings>(JsonConvert.SerializeObject(_settings));
        }

        public void CancelEdit()
        {
            if (_beforeEdit != null) Settings = _beforeEdit;
        }

        // the plugin gets the settings from before the edit (null when there was no edit) and after
        public void EndEdit()
        {
            _save(_settings);
            _saved(_beforeEdit, _settings);
        }

        public bool VerifySettings(out List<string> errors)
        {
            errors = new List<string>();
            var root = _settings.InstallRoot;
            if (string.IsNullOrWhiteSpace(root))
                errors.Add("Choose a folder to install games into.");
            else if (!Path.IsPathRooted(root) || root.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                errors.Add("The install folder is not a valid path.");
            return errors.Count == 0;
        }
    }
}
