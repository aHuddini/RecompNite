using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Playnite.SDK;
using RecompNite.Common;

namespace RecompNite.Settings
{
    // knows the settings and how to edit them; the plugin hands it what it needs as delegates
    public class RecompNiteSettingsViewModel : ObservableObject, ISettings
    {
        private readonly Func<RecompNiteSettings> _load;
        private readonly Action<RecompNiteSettings> _save;
        private readonly Func<string> _pickFolder;
        private readonly Func<Task<string>> _refreshCatalog;
        private RecompNiteSettings _settings;
        private RecompNiteSettings _beforeEdit;
        private string _refreshStatus;
        private bool _refreshing;

        public RecompNiteSettingsViewModel(Func<RecompNiteSettings> load, Action<RecompNiteSettings> save,
            Func<string> pickFolder, Func<Task<string>> refreshCatalog)
        {
            _load = load;
            _save = save;
            _pickFolder = pickFolder;
            _refreshCatalog = refreshCatalog;
            _settings = _load() ?? new RecompNiteSettings();
            BrowseCommand = new RelayCommand(Browse);
            RefreshCommand = new RelayCommand(async () => await RefreshAsync(), () => !_refreshing);
        }

        public RecompNiteSettings Settings
        {
            get => _settings;
            set { _settings = value; OnPropertyChanged(); }
        }

        public string Attribution => Constants.Attribution;

        public string RefreshStatus
        {
            get => _refreshStatus;
            private set { _refreshStatus = value; OnPropertyChanged(); }
        }

        public RelayCommand BrowseCommand { get; }
        public RelayCommand RefreshCommand { get; }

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

        public void EndEdit()
        {
            _save(_settings);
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
