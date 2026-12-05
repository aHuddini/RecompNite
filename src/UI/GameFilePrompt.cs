using System.Collections.Generic;
using System.IO;
using System.Windows;
using Playnite.SDK;
using RecompNite.Catalog;
using RecompNite.Launch;

namespace RecompNite.UI
{
    // asks the player for their own game file or folder, as the port's manifest describes it
    public static class GameFilePrompt
    {
        // the chosen path, or null when the player cancels
        public static string Ask(IDialogsFactory dialogs, string gameName, RlGameInput game)
        {
            var kind = game?.Kind;
            var message = string.IsNullOrWhiteSpace(game?.Label) ? "Choose your game file." : game.Label.Trim();

            bool folder;
            if (GameInput.AllowsFile(kind) && GameInput.AllowsFolder(kind))
            {
                var file = new MessageBoxOption("File");
                var directory = new MessageBoxOption("Folder");
                var choice = dialogs.ShowMessage(message, gameName, MessageBoxImage.Question,
                    new List<MessageBoxOption> { file, directory, new MessageBoxOption("Cancel", false, true) });
                if (choice != file && choice != directory) return null;
                folder = choice == directory;
            }
            else
            {
                dialogs.ShowMessage(message, gameName);
                folder = !GameInput.AllowsFile(kind);
            }

            while (true)
            {
                var path = folder ? dialogs.SelectFolder() : dialogs.SelectFile(kind == null || kind == "folder" ? "All files|*.*" : "Disc image|*.iso|All files|*.*");
                if (string.IsNullOrEmpty(path)) return null;
                path = Path.GetFullPath(path);
                if (!GameInput.Matches(kind, path))
                    dialogs.ShowErrorMessage("Choose " + (folder ? "a folder" : "a file") + " that exists.", gameName);
                else
                {
                    var rejection = GameInput.Rejection(game, path);
                    if (rejection == null) return path;
                    dialogs.ShowErrorMessage(rejection, gameName);
                }
            }
        }
    }
}
