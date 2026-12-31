using System;
using Playnite.SDK;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.Playnite
{
    // what the install and uninstall flows need from the plugin, and nothing more
    public class PortHost
    {
        public IDialogsFactory Dialogs { get; set; }
        public InstallStore Installs { get; set; }
        public PortInstaller Installer { get; set; }
        public Func<string> InstallRoot { get; set; }
        // the player chooses the folder of each install
        public Func<bool> AskInstallFolder { get; set; }
        // by Playnite game id; null when the catalog does not list it
        public Func<string, LibraryEntry> FindEntry { get; set; }
        // the project the game follows now
        public Func<LibraryEntry, RlApp> CurrentProject { get; set; }
        // like FindEntry but never loads the catalog, so it is safe off the UI thread and when a menu opens
        public Func<string, LibraryEntry> PeekEntry { get; set; }
        public Action<string> OpenUrl { get; set; }
        public Action<string> Notify { get; set; }
        public Action<string> NotifyError { get; set; }
        // save backups; before an update, `Saves.Of(gameId, record).BackUp()`
        public SaveActions Saves { get; set; }
        // takes the "Update available" notification of a project away once it is updated
        public Action<string> ClearUpdateNotice { get; set; }
        // Playnite has no cancel event for an uninstall; this clears the game's "uninstalling" state instead
        public Action<Guid> UninstallCancelled { get; set; }
        // sets a game installed from a record, after Playnite has handled an uninstall
        public Action<Guid, InstallRecord> MarkInstalled { get; set; }
        // RecompLauncher's program when it plays the game of this record itself, else null
        public Func<InstallRecord, string> LauncherProgram { get; set; }
    }
}
