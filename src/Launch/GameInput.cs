using System;
using System.IO;
using RecompNite.Catalog;
using RecompNite.Install;

namespace RecompNite.Launch
{
    // what the player may point a port's {game} at; kinds as the manifest names them
    public static class GameInput
    {
        public static bool AllowsFile(string kind) => kind != "folder";

        // the catalog's "needs" says the download brings the game ("Nothing. The game data is included…"): no setup to do
        public static bool BringsItsOwnGame(RlApp app) => (app?.Needs ?? "").TrimStart().StartsWith("Nothing", StringComparison.OrdinalIgnoreCase);

        public static bool AllowsFolder(string kind) => kind != "iso";

        // the path must exist, and be a file or a folder as the kind says; an unnamed kind accepts either
        public static bool Matches(string kind, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return (AllowsFile(kind) && File.Exists(path)) || (AllowsFolder(kind) && Directory.Exists(path));
        }

        // why a path that Matches is still not the right one, as a plain sentence; null when it passes.
        // Only the cheap check: a chosen folder holds the named file, and for kind "file" the file carries that name.
        // A disc image cannot be opened here, so its checks are left to the port.
        public static string Rejection(RlGameInput game, string path)
        {
            var expected = game?.CheckFile;
            if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrWhiteSpace(path)) return null;

            if (Directory.Exists(path))
            {
                var full = Path.Combine(path, expected.Trim().Replace('/', '\\'));
                // a name from the catalog never reaches outside the chosen folder; one that tries is not checked
                if (InstallPaths.RelativeInside(path, full) == null) return null;
                return File.Exists(full) ? null : "That folder does not hold " + expected.Trim() + ". Choose the game's own folder.";
            }

            if (game.Kind == "file" && File.Exists(path))
            {
                var name = Path.GetFileName(expected.Trim().Replace('/', '\\'));
                return string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase) ? null : "Choose the file named " + name + ".";
            }
            return null;
        }
    }
}
