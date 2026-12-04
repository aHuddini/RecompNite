using System;
using System.IO;
using System.Collections.Generic;
using Playnite.SDK;

namespace RecompNite.Settings
{
    public class RecompNiteSettings : ObservableObject
    {
        private bool _includeFullList;
        private string _installRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "RecompNite");

        // off: only RecompNite's curated games; on: every game RecompLauncher lists
        public bool IncludeFullList
        {
            get => _includeFullList;
            set { _includeFullList = value; OnPropertyChanged(); }
        }

        public string InstallRoot
        {
            get => _installRoot;
            set { _installRoot = value; OnPropertyChanged(); }
        }
    }
}
