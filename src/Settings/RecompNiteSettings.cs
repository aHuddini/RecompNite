using System;
using System.IO;
using System.Collections.Generic;
using Playnite.SDK;

namespace RecompNite.Settings
{
    // how often the catalog is fetched again while Playnite runs; it is always fetched when Playnite starts
    public enum CatalogRefresh
    {
        OnStart,
        EveryHour,
        Every3Hours,
        Every6Hours,
        Every12Hours
    }

    public class RecompNiteSettings : ObservableObject
    {
        private bool _includeFullList;
        private string _installRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "RecompNite");
        private CatalogRefresh _catalogRefresh = CatalogRefresh.OnStart;
        private bool _askInstallFolder;
        private bool _syncRecompLauncher = true;

        // off: only the games the player added or installed; on: every game RecompLauncher lists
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

        public bool AskInstallFolder
        {
            get => _askInstallFolder;
            set { _askInstallFolder = value; OnPropertyChanged(); }
        }

        // games RecompLauncher installed show as installed and play from its folders
        public bool SyncRecompLauncher
        {
            get => _syncRecompLauncher;
            set { _syncRecompLauncher = value; OnPropertyChanged(); }
        }

        private bool _originBranding = true;
        private bool _regenerateBanners;
        private string _themeExtrasBannerFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Playnite", "ExtensionsData", "d2039edd-78f5-47c5-b190-72afef560fbe", "Banners", "BySourceName");
        private string _anikiBannerFolder;

        // source "Recomp <console>", platforms [console, PC (Recomp)], the Recomp tag and the source banners
        public bool OriginBranding
        {
            get => _originBranding;
            set { _originBranding = value; OnPropertyChanged(); }
        }

        // on: banners are drawn again over the ones already there
        public bool RegenerateBanners
        {
            get => _regenerateBanners;
            set { _regenerateBanners = value; OnPropertyChanged(); }
        }

        // ThemeExtras' BySourceName override folder; empty: not written
        public string ThemeExtrasBannerFolder
        {
            get => _themeExtrasBannerFolder;
            set { _themeExtrasBannerFolder = value; OnPropertyChanged(); }
        }

        // AnikiHelper's CustomBannerAboveCoverFolder; empty: read from AnikiHelper's settings, skipped when it has none
        public string AnikiBannerFolder
        {
            get => _anikiBannerFolder;
            set { _anikiBannerFolder = value; OnPropertyChanged(); }
        }

        public CatalogRefresh CatalogRefresh
        {
            get => _catalogRefresh;
            set { _catalogRefresh = value; OnPropertyChanged(); }
        }

        // null: no refresh between starts
        public static TimeSpan? Interval(CatalogRefresh refresh)
        {
            switch (refresh)
            {
                case CatalogRefresh.EveryHour: return TimeSpan.FromHours(1);
                case CatalogRefresh.Every3Hours: return TimeSpan.FromHours(3);
                case CatalogRefresh.Every6Hours: return TimeSpan.FromHours(6);
                case CatalogRefresh.Every12Hours: return TimeSpan.FromHours(12);
                default: return null;
            }
        }
    }
}
