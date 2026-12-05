using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Playnite.SDK;
using Playnite.SDK.Models;
using RecompNite.Common;
using RecompNite.Install;
using RecompNite.Launch;
using RecompNite.Saves;

namespace RecompNite.Playnite
{
    // what Playnite and the player see of save backups: the game menu, the after-session copy, uninstall and reinstall.
    // Every public method is safe to call from Playnite: it logs and tells the player instead of throwing.
    public class SaveActions
    {
        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly PortHost _host;

        public SaveActions(PortHost host)
        {
            _host = host;
        }

        // Resolves where the project's saves are. Call it on the UI thread: unless peekOnly, it may load the catalog.
        public GameSaves Of(string gameId, InstallRecord record, bool peekOnly = false)
        {
            try
            {
                if (record?.Folder == null) return new GameSaves(null, record?.AppId, new string[0]);
                var entry = peekOnly ? _host.PeekEntry(gameId) : _host.FindEntry(gameId);
                var app = entry?.Projects.FirstOrDefault(p => p.Id == record.AppId);
                var curated = entry != null && entry.IsCurated && app != null && app.Id == entry.DefaultProjectId ? entry.Curated : null;
                var ctx = PlaceholderContext.For(record.Folder, record.GameFilePath ?? "");
                var paths = SaveLocator.Locate(app, curated, record.SaveFolder, ctx, _host.InstallRoot());
                return new GameSaves(Service(ctx), record.AppId, paths);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not work out where " + gameId + " keeps its saves.");
                return new GameSaves(null, record?.AppId, new string[0]);
            }
        }

        // Playnite's game-stopped event: the copy runs off the UI thread, and a failure becomes a notification
        public void AfterSession(Game game)
        {
            try
            {
                var record = Selected(game.GameId);
                if (record == null) return;
                var saves = Of(game.GameId, record, true);
                if (!saves.Known) return;
                Task.Run(() =>
                {
                    var failure = saves.BackUp();
                    if (failure != null) OnUi(() => _host.NotifyError(game.Name + ": " + failure));
                });
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not start the save backup of " + game.GameId + ".");
            }
        }

        public InstallRecord Selected(string gameId)
        {
            var appId = _host.Installs.SelectedProject(gameId);
            return appId == null ? null : _host.Installs.Get(appId);
        }

        public void BackUpNow(Game game) => Guard(game, () =>
        {
            var saves = KnownSaves(game);
            if (saves == null) return;
            var failure = RunWithProgress("Backing up the saves of " + game.Name + "…", saves.BackUp);
            if (failure != null) _host.Dialogs.ShowErrorMessage(failure, game.Name);
            else _host.Notify(game.Name + (saves.Made == null ? ": there are no save files to back up yet." : ": saves backed up."));
        });

        public void RestoreChoice(Game game) => Guard(game, () =>
        {
            if (game.IsRunning || game.IsLaunching)
            {
                _host.Dialogs.ShowMessage("Close " + game.Name + " before restoring its saves.", game.Name);
                return;
            }
            var saves = KnownSaves(game);
            if (saves == null) return;
            var backups = saves.List();
            if (backups.Count == 0)
            {
                _host.Dialogs.ShowMessage("There are no save backups of " + game.Name + " yet.", game.Name);
                return;
            }

            var options = backups.Select(b => new GenericItemOption(Label(b), Size(b.Bytes))).ToList();
            var chosen = _host.Dialogs.ChooseItemWithSearch(options,
                text => options.Where(o => o.Name.IndexOf(text ?? "", StringComparison.OrdinalIgnoreCase) >= 0).ToList(), "", "Restore saves of " + game.Name);
            if (chosen == null) return;
            var backup = backups.First(b => Label(b) == chosen.Name);
            if (!Confirm("Restore the saves of " + game.Name + " from " + chosen.Name + "? The current saves are backed up first.", game.Name)) return;
            Restore(game.Name, saves, backup.Id);
        });

        // "Set save folder…": for a game whose location the catalog does not give
        public void ChooseFolder(Game game) => Guard(game, () =>
        {
            var record = Selected(game.GameId);
            if (record?.Folder == null) return;
            var folder = _host.Dialogs.SelectFolder();
            if (string.IsNullOrEmpty(folder)) return;

            var refusal = SaveLocator.CheckPickedFolder(folder, PlaceholderContext.For(record.Folder, record.GameFilePath ?? ""), _host.InstallRoot());
            if (refusal != null)
            {
                _host.Dialogs.ShowErrorMessage(refusal, game.Name);
                return;
            }
            record.SaveFolder = Path.GetFullPath(folder);
            _host.Installs.Put(record);
            _host.Notify(game.Name + ": saves are now backed up from " + record.SaveFolder + ".");
        });

        // after a fresh install: backups of this project from before are offered back
        public void OfferRestore(string gameId, string gameName, InstallRecord record)
        {
            try
            {
                var saves = Of(gameId, record);
                var latest = saves.List().FirstOrDefault();
                if (latest == null) return;
                if (!Confirm("RecompNite has a save backup of " + gameName + " from " + Label(latest) + ". Restore it?", gameName)) return;
                Restore(gameName, saves, latest.Id);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not offer to restore the saves of " + gameId + ".");
            }
        }

        public static string Label(SaveBackup b) =>
            b.Created.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + (b.Id.Length > 17 ? " (" + b.Id.Substring(18) + ")" : "");

        private void Restore(string gameName, GameSaves saves, string backupId)
        {
            var failure = RunWithProgress("Restoring the saves of " + gameName + "…", () => saves.Restore(backupId));
            if (failure != null) _host.Dialogs.ShowErrorMessage(failure, gameName);
            else _host.Notify(gameName + (saves.Restored == 0 ? ": nothing in that backup belongs to the save location now." : ": saves restored."));
        }

        // null (after telling the player) when there is no installed project or its saves are not known
        private GameSaves KnownSaves(Game game)
        {
            var record = Selected(game.GameId);
            if (record?.Folder == null) return null;
            var saves = Of(game.GameId, record);
            if (saves.Known) return saves;
            _host.Dialogs.ShowMessage("RecompNite does not know where " + game.Name + " keeps its saves. Choose \"Set save folder…\" in the game menu to tell it.", game.Name);
            return null;
        }

        private string RunWithProgress(string text, Func<string> work)
        {
            string failure = null;
            _host.Dialogs.ActivateGlobalProgress(a => failure = work(), new GlobalProgressOptions(text, false));
            return failure;
        }

        private bool Confirm(string text, string caption) =>
            _host.Dialogs.ShowMessage(text, caption, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

        private void Guard(Game game, Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                _logger.Error(ex, "Save action for " + game.GameId + " failed.");
                _host.Dialogs.ShowErrorMessage(ex.Message, game.Name);
            }
        }

        // <install root>\_saves; null while no install folder is set
        private SaveBackupService Service(PlaceholderContext ctx)
        {
            var root = _host.InstallRoot();
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) return null;
            return new SaveBackupService(Path.Combine(root, Constants.SavesFolder), () => DateTime.Now, SaveLocator.Bases(ctx))
            {
                Warn = (text, ex) => _logger.Warn(ex, text)
            };
        }

        private static string Size(long bytes) =>
            bytes < 1024 ? bytes + " B"
            : bytes < 1024 * 1024 ? (bytes / 1024) + " KB"
            : (bytes / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB";

        // notifications are a UI collection; the after-session copy finishes on another thread
        internal static void OnUi(Action action)
        {
            void Safe()
            {
                try { action(); }
                catch (Exception ex) { _logger.Error(ex, "Could not show a save backup notification."); }
            }

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess()) Safe();
            else dispatcher.BeginInvoke((Action)Safe);
        }
    }
}
