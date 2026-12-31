using RecompNite.Library;

namespace RecompNite.Install
{
    public class InstallRecord
    {
        public string AppId { get; set; }
        public string Folder { get; set; }
        // the folder the install went into, as <Root>\<AppId>; null for records from before it was kept, which use the setting's
        public string Root { get; set; }
        public string Tag { get; set; }
        public string Program { get; set; }
        public DownloadKind Kind { get; set; }
        // the installed download matched the catalog's checksum; false for older records, located installs and unchecked releases
        public bool Checked { get; set; }
        // the player agreed to a port nobody has scanned; its updates do not ask again
        public bool UnscannedAccepted { get; set; }
        public string GameFilePath { get; set; }
        public string PrepareDoneForTag { get; set; }
        public bool FirstRunNoteShown { get; set; }
        // pointed at by the player with "Locate existing install…", or already holding their files when installed into;
        // RecompNite never deletes such a folder
        public bool Located { get; set; }
        // read from RecompLauncher's library: it installs, updates and uninstalls the game, RecompNite only plays it
        public bool Launcher { get; set; }
        // where the player says the game keeps its saves, used only when the catalog has no usable location
        public string SaveFolder { get; set; }

        public InstallRecord Copy() => (InstallRecord)MemberwiseClone();
    }
}
