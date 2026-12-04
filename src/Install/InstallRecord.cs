using RecompNite.Library;

namespace RecompNite.Install
{
    public class InstallRecord
    {
        public string AppId { get; set; }
        public string Folder { get; set; }
        public string Tag { get; set; }
        public string Program { get; set; }
        public DownloadKind Kind { get; set; }
        public string GameFilePath { get; set; }
        public string PrepareDoneForTag { get; set; }
        public bool FirstRunNoteShown { get; set; }
        // pointed at by the player with "Locate existing install…"; RecompNite never deletes such a folder
        public bool Located { get; set; }
    }
}
