using System;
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
            var appId = _host.Installs.SelectedProject(Game.GameId);
            var record = appId == null ? null : _host.Installs.Get(appId);
            // nothing recorded means nothing of RecompNite's to remove
            if (record?.Folder == null) return true;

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
                    done = Confirm("Remove " + Game.Name + " from RecompNite? Its folder stays where it is:\n" + record.Folder);
                    if (done) _host.BackUpSaves(record);
                    break;
            }

            if (!done) return false;
            _host.Installs.Remove(record.AppId);
            removed = record;
            return true;
        }

        private bool DeleteFolder(InstallRecord record)
        {
            if (!Confirm("Uninstall " + Game.Name + "? This deletes:\n" + record.Folder)) return false;
            _host.BackUpSaves(record);
            var result = _host.Dialogs.ActivateGlobalProgress(a => FolderRemover.Delete(record.Folder),
                new GlobalProgressOptions("Uninstalling " + Game.Name + "…", false));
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

            if (!Confirm("Uninstall " + Game.Name + "? Its uninstaller runs from:\n" + record.Folder)) return false;
            _host.BackUpSaves(record);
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

        private bool Confirm(string text) =>
            _host.Dialogs.ShowMessage(text, Game.Name, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }
}
