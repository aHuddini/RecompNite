using System.IO;

namespace RecompNite.Launch
{
    // what the player may point a port's {game} at; kinds as the manifest names them
    public static class GameInput
    {
        public static bool AllowsFile(string kind) => kind != "folder";

        public static bool AllowsFolder(string kind) => kind != "iso";

        // the path must exist, and be a file or a folder as the kind says; an unnamed kind accepts either
        public static bool Matches(string kind, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return (AllowsFile(kind) && File.Exists(path)) || (AllowsFolder(kind) && Directory.Exists(path));
        }
    }
}
