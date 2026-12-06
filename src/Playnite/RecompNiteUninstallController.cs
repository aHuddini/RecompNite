using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using RecompNite.Install;

namespace RecompNite.Playnite
{
    public class RecompNiteUninstallController : UninstallController
    {
        // Tuning
        // how often to look whether an uninstaller that handed over to a copy of itself has removed the program
        private const int UninstallerPollMs = 500;

        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly PortHost _host;

        public RecompNiteUninstallController(Game game, PortHost host) : base(game)
        {
            Name = "Uninstall with RecompNite";
            _host = host;
        }

        public override void Uninstall(UninstallActionArgs args)
        {
            InstallRecord removed = null;
            bool done;
            try { done = Run(out removed); }
            catch (Exception ex)
            {
                _logger.Error(ex, "Uninstall of " + Game.GameId + " failed.");
                _host.Dialogs.ShowErrorMessage("Could not uninstall " + Game.Name + ". " + ex.Message, Game.Name);
                done = false;
            }

            if (!done)
            {
                _host.UninstallCancelled(Game.Id);
                return;
            }

            var remaining = Remaining(removed);
            if (remaining != null) _host.Installs.SelectProject(Game.GameId, remaining.AppId);
            InvokeOnUninstalled();
            // Playnite has just marked the game not installed; another project of it still is, and the game follows that one now
            if (remaining != null) _host.MarkInstalled(Game.Id, remaining);
        }

        // true when the selected project is no longer installed
        private bool Run(out InstallRecord removed)
        {
            removed = null;
            // a running port locks its program, so the rest of the folder would go and the uninstall would half fail
            if (Game.IsRunning || Game.IsLaunching)
            {
                _host.Dialogs.ShowMessage("Close " + Game.Name + " before uninstalling it.", Game.Name);
                return false;
            }
            var appId = _host.Installs.SelectedProject(Game.GameId);
            var record = appId == null ? null : _host.Installs.Get(appId);
            // nothing recorded means nothing of RecompNite's to remove
            if (record?.Folder == null) return true;
            // the next sync would only bring it back
            if (record.Launcher)
            {
                _host.Dialogs.ShowMessage("RecompLauncher installed " + Game.Name + ". Uninstall it there.", Game.Name);
                return false;
            }

            bool done;
            switch (UninstallPlan.For(record, _host.InstallRoot()))
            {
                case UninstallAction.RunUninstaller:
                    done = RunUninstaller(record);
                    break;
                case UninstallAction.DeleteFolder:
                    done = DeleteFolder(record);
                    break;
                default:
                    var saves = _host.Saves.Of(Game.GameId, record);
                    done = Confirm("Remove " + Game.Name + " from RecompNite? Its folder stays where it is:\n" + record.Folder + SaveNote(saves))
                        && BackedUpOrGoOn(saves);
                    break;
            }

            if (!done) return false;
            _host.Installs.Remove(record.AppId);
            removed = record;
            return true;
        }

        private bool DeleteFolder(InstallRecord record)
        {
            var saves = _host.Saves.Of(Game.GameId, record);
            if (!Confirm("Uninstall " + Game.Name + "? This deletes:\n" + record.Folder + SaveNote(saves))) return false;

            // the backup runs under the same progress; nothing is deleted unless it worked or the player says to go on
            string failure = null;
            var options = new GlobalProgressOptions("Uninstalling " + Game.Name + "…", false);
            var result = _host.Dialogs.ActivateGlobalProgress(a =>
            {
                failure = saves.BackUp();
                if (failure == null) FolderRemover.Delete(record.Folder);
            }, options);
            if (failure != null)
            {
                if (!GoOnWithoutBackup(failure)) return false;
                result = _host.Dialogs.ActivateGlobalProgress(a =>
                {
                    saves.WaitIdle();
                    FolderRemover.Delete(record.Folder);
                }, options);
            }
            if (result.Error == null) return true;

            _logger.Error(result.Error, "Could not delete " + record.Folder + ".");
            _host.Dialogs.ShowErrorMessage("Could not delete everything in " + record.Folder + ". Close anything using it and uninstall again.", Game.Name);
            return false;
        }

        // RecompNite never deletes an installer's folder; the port's own uninstaller does
        private bool RunUninstaller(InstallRecord record)
        {
            var program = record.Program == null ? null : Path.Combine(record.Folder, record.Program);
            // already removed outside RecompNite
            if (program == null || !File.Exists(program)) return true;

            var uninstaller = UninstallerFinder.Find(record.Folder);
            if (uninstaller == null)
            {
                _host.Dialogs.ShowMessage(Game.Name + " was set up by its own installer. Remove it in Windows Settings > Apps, then uninstall it here again.", Game.Name);
                return false;
            }

            var saves = _host.Saves.Of(Game.GameId, record);
            if (!Confirm("Uninstall " + Game.Name + "? Its uninstaller runs from:\n" + record.Folder + SaveNote(saves)) || !BackedUpOrGoOn(saves)) return false;
            // Inno's uninstaller hands over to a copy of itself and exits at once, so the wait ends when the program is gone
            var result = _host.Dialogs.ActivateGlobalProgress(async a =>
            {
                var run = InstallerRunner.RunAsync(uninstaller);
                while (!run.IsCompleted) await Task.Delay(UninstallerPollMs, a.CancelToken).ConfigureAwait(false);
                await run.ConfigureAwait(false);
                while (File.Exists(program)) await Task.Delay(UninstallerPollMs, a.CancelToken).ConfigureAwait(false);
            }, new GlobalProgressOptions("Waiting for the uninstaller…", true));

            if (result.Error != null && !(result.Error is OperationCanceledException))
            {
                _logger.Error(result.Error, "Could not run " + uninstaller + ".");
                _host.Dialogs.ShowErrorMessage("Could not run the uninstaller. " + result.Error.Message, Game.Name);
                return false;
            }
            if (File.Exists(program))
            {
                _host.Dialogs.ShowMessage(Game.Name + " is still installed. Finish its uninstaller, then uninstall it here again.", Game.Name);
                return false;
            }
            return true;
        }

        private InstallRecord Remaining(InstallRecord removed)
        {
            if (removed == null) return null;
            try
            {
                var entry = _host.FindEntry(Game.GameId);
                return entry == null ? null : UninstallPlan.Remaining(entry.Projects.Select(p => p.Id), removed.AppId, _host.Installs.Get);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not look for another installed project of " + Game.GameId + ".");
                return null;
            }
        }

        private static string SaveNote(GameSaves saves) => saves.Known
            ? "\n\nYour saves are backed up first, and the backup is kept."
            : "\n\nRecompNite does not know where this game keeps its saves, so none are backed up.";

        // true when the saves are backed up (or there are none to back up), or the player goes on without
        private bool BackedUpOrGoOn(GameSaves saves)
        {
            string failure = null;
            _host.Dialogs.ActivateGlobalProgress(a => failure = saves.BackUp(), new GlobalProgressOptions("Backing up the saves of " + Game.Name + "…", false));
            return failure == null || GoOnWithoutBackup(failure);
        }

        // the default is to stop
        private bool GoOnWithoutBackup(string failure)
        {
            var anyway = new MessageBoxOption("Uninstall anyway");
            var choice = _host.Dialogs.ShowMessage(failure + "\n\nUninstall anyway?", Game.Name, MessageBoxImage.Warning,
                new List<MessageBoxOption> { anyway, new MessageBoxOption("Cancel", true, true) });
            return choice == anyway;
        }

        private bool Confirm(string text) =>
            _host.Dialogs.ShowMessage(text, Game.Name, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }
}
